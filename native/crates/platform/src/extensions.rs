//! Invoke only this verified Core image. A document cannot supply an executable, command line or path.
use shijing_application::extensions::Worker;
use shijing_domain::{
    Error, Result,
    extensions::{DEADLINE, MESSAGE},
};
use std::{
    io::{Read, Write},
    os::windows::process::CommandExt,
    process::{Child, Command, Stdio},
    sync::mpsc::{self, RecvTimeoutError},
    thread,
    time::{Duration, Instant},
};

pub struct Local;
fn send(w: &mut impl Write, data: &[u8]) -> Result<()> {
    if data.is_empty() || data.len() > MESSAGE {
        return Err(Error::Blocked);
    }
    w.write_all(&(data.len() as u32).to_le_bytes())
        .and_then(|_| w.write_all(data))
        .and_then(|_| w.flush())
        .map_err(|_| Error::ProviderUnavailable)
}
fn receive(r: &mut impl Read) -> Result<Vec<u8>> {
    let mut size = [0; 4];
    r.read_exact(&mut size)
        .map_err(|_| Error::ProviderUnavailable)?;
    let len = u32::from_le_bytes(size) as usize;
    if !(1..=MESSAGE).contains(&len) {
        return Err(Error::Blocked);
    }
    let mut result = vec![0; len];
    r.read_exact(&mut result).map_err(|_| Error::Blocked)?;
    Ok(result)
}
fn monitor<T>(
    child: &mut Child,
    rx: &mpsc::Receiver<Result<T>>,
    start: Instant,
    deadline: Duration,
    cancel: &dyn Fn() -> bool,
) -> Result<T> {
    let mut result = None;
    loop {
        if cancel() {
            return Err(Error::ListExpired);
        }
        let left = deadline
            .checked_sub(start.elapsed())
            .ok_or(Error::ProviderUnavailable)?;
        let wait = left.min(Duration::from_millis(22));
        if result.is_none() {
            match rx.recv_timeout(wait) {
                Ok(value) => result = Some(value?),
                Err(RecvTimeoutError::Timeout) => continue,
                Err(_) => return Err(Error::ProviderUnavailable),
            }
        }
        match child.try_wait() {
            Ok(Some(code)) if code.success() => return result.ok_or(Error::Blocked),
            Ok(None) => thread::sleep(wait),
            _ => return Err(Error::ProviderUnavailable),
        }
    }
}
fn reap(child: &mut Child) {
    let _ = child.kill();
    let _ = child.wait();
}
impl Worker for Local {
    fn exchange(
        &self,
        hello: &[u8],
        begin: &(dyn Fn(&[u8]) -> Result<Vec<u8>> + Sync),
        cancel: &dyn Fn() -> bool,
    ) -> Result<Vec<u8>> {
        if cancel() {
            return Err(Error::ListExpired);
        }
        let start = Instant::now();
        let image = std::env::current_exe().map_err(|_| Error::Blocked)?;
        let folder = image.parent().ok_or(Error::Blocked)?;
        let _guard = super::pin(folder)?;
        let _file = super::open(&image, false)?;
        let mut command = Command::new(&image);
        command
            .arg("--validation-worker")
            .env_clear()
            .current_dir(folder)
            .creation_flags(0x08000000 | 0x00004000)
            .stdin(Stdio::piped())
            .stdout(Stdio::piped())
            .stderr(Stdio::null());
        if let Some(system) = std::env::var_os("SystemRoot") {
            command.env("SystemRoot", system);
        }
        let mut child = command.spawn().map_err(|_| Error::ProviderUnavailable)?;
        let _job = super::win_process::validation_job(&child).inspect_err(|_| reap(&mut child))?;
        let mut output = child.stdout.take().ok_or(Error::Blocked)?;
        let mut input = child.stdin.take().ok_or(Error::Blocked)?;
        let (tx, rx) = mpsc::sync_channel(1);
        thread::scope(|scope| {
            let pipe = move || -> Result<Vec<u8>> {
                send(&mut input, hello)?;
                let ack = receive(&mut output)?;
                let request = begin(&ack)?;
                send(&mut input, &request)?;
                drop(input);
                let reply = receive(&mut output)?;
                let mut extra = [0; 1];
                if output.read(&mut extra).map_err(|_| Error::Blocked)? != 0 {
                    return Err(Error::Blocked);
                }
                Ok(reply)
            };
            scope.spawn(move || {
                let _ = tx.send(pipe());
            });
            let result = monitor(
                &mut child,
                &rx,
                start,
                Duration::from_millis(DEADLINE),
                cancel,
            );
            if result.is_err() {
                reap(&mut child)
            }
            result
        })
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn no_large_or_incomplete_frames() {
        for mut b in [
            vec![],
            u32::MAX.to_le_bytes().to_vec(),
            [20, 0, 0, 0, 1, 2].to_vec(),
        ] {
            assert!(receive(&mut b.as_slice()).is_err());
            b.clear();
            assert!(send(&mut b, &vec![1; MESSAGE + 1]).is_err());
            assert!(b.is_empty())
        }
    }
    #[test]
    fn idle_stop_and_deadline() {
        for stop in [false, true] {
            let mut child = Command::new(std::env::current_exe().unwrap())
                .args(["--exact", "extensions::tests::idle_fixture"])
                .env("SHIJING_TEST_CHILD", "idle")
                .creation_flags(0x08000000)
                .stdin(Stdio::piped())
                .stdout(Stdio::null())
                .stderr(Stdio::null())
                .spawn()
                .unwrap();
            let _job = crate::win_process::validation_job(&child).unwrap();
            let (_tx, rx) = mpsc::channel::<Result<()>>();
            let r = monitor(
                &mut child,
                &rx,
                Instant::now(),
                Duration::from_millis(250),
                &|| stop,
            );
            reap(&mut child);
            assert_eq!(
                r,
                Err(if stop {
                    Error::ListExpired
                } else {
                    Error::ProviderUnavailable
                })
            );
            assert!(child.try_wait().unwrap().is_some());
        }
    }
    #[test]
    fn idle_fixture() {
        match std::env::var("SHIJING_TEST_CHILD").as_deref() {
            Ok("idle") => {
                let _ = std::io::stdin().read_exact(&mut [0]);
            }
            Ok("memory") => {
                let mut flag = [0];
                std::io::stdin().read_exact(&mut flag).unwrap();
                assert!(
                    Vec::<u8>::new()
                        .try_reserve_exact(128 * 1024 * 1024)
                        .is_err()
                );
            }
            Ok("exit") => {
                std::io::stdin().read_exact(&mut [0]).unwrap();
                std::process::exit(17)
            }
            _ => (),
        }
    }
    #[test]
    fn memory_is_capped_and_crash_is_reaped() {
        for role in ["memory", "exit"] {
            let mut child = Command::new(std::env::current_exe().unwrap())
                .args(["--exact", "extensions::tests::idle_fixture"])
                .env("SHIJING_TEST_CHILD", role)
                .creation_flags(0x08000000)
                .stdin(Stdio::piped())
                .stdout(Stdio::null())
                .stderr(Stdio::null())
                .spawn()
                .unwrap();
            let _guard = crate::win_process::validation_job(&child).unwrap();
            child.stdin.take().unwrap().write_all(&[1]).ok();
            let (tx, rx) = mpsc::channel();
            tx.send(Ok(())).unwrap();
            let result = monitor(
                &mut child,
                &rx,
                Instant::now(),
                Duration::from_millis(2500),
                &|| false,
            );
            reap(&mut child);
            if role == "exit" {
                assert_eq!(result, Err(Error::ProviderUnavailable))
            } else {
                assert_eq!(result, Ok(()))
            }
            assert!(child.try_wait().unwrap().is_some())
        }
    }
}

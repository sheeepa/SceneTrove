use shijing_application::maintenance::{Recovery, Restored, recover};
use shijing_domain::{Error, Result};
use shijing_platform::recover::{Origin, Stage};
use std::{
    io::{self, BufRead},
    path::Path,
};

struct Copy(Stage);
impl Recovery for Copy {
    fn freeze(&mut self) -> Result<()> {
        self.0.freeze()
    }
    fn upgrade(&mut self) -> Result<Restored> {
        let path = self.0.database();
        let _guard = shijing_platform::profile_guard(path.parent().ok_or(Error::Blocked)?, true)?;
        shijing_sqlite::maintenance::upgrade_copy(&path, self.0.profile())
    }
    fn finish(&mut self, report: &Restored) -> Result<()> {
        self.0.complete(
            format!(
                "native-copy-1 {} {} {} {} {} {}",
                self.0.profile(),
                report.from,
                report.current,
                report.wal_frames,
                report.assets,
                report.scenes
            )
            .as_bytes(),
        )
    }
}
pub fn copy(dir: &Path, src: &Path, mode: Origin) -> Result<Restored> {
    let mut task = Copy(Stage::start(dir, src, mode)?);
    recover(&mut task)
}
pub fn restore() -> Result<()> {
    let mut lines = io::stdin().lock().lines();
    let mut field = || {
        lines
            .next()
            .ok_or(Error::InvalidInput)?
            .map_err(|_| Error::InvalidInput)
    };
    let mode = match field()?.as_str() {
        "closed" => Origin::ClosedLibrary,
        "backup" => Origin::Backup,
        _ => return Err(Error::InvalidInput),
    };
    let source = field()?;
    if source.len() > 98_304 || source.chars().any(char::is_control) {
        return Err(Error::InvalidInput);
    }
    let exe = std::env::current_exe().map_err(|_| Error::Blocked)?;
    let dir = exe.parent().ok_or(Error::Blocked)?;
    if std::env::current_dir().map_err(|_| Error::Blocked)? != dir {
        return Err(Error::Blocked);
    }
    let report = copy(dir, Path::new(&source), mode)?;
    println!(
        "OK {} {} {} {} {}",
        report.from, report.current, report.wal_frames, report.assets, report.scenes
    );
    Ok(())
}

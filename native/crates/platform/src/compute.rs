//! Optional CPU component beside the application image. No process is started on startup.
use crate::{digest, open, pin, win, win_process};
use shijing_application::encoding::{Compute, Worker};
use shijing_domain::{Error, Result, binding::Digest};
use std::{
    collections::HashMap,
    fs::{self, File},
    io::{BufRead, BufReader, Read, Write},
    os::windows::{io::OwnedHandle, process::CommandExt},
    path::{Path, PathBuf},
    process::{Child, Command, Stdio},
    sync::{
        Arc, Mutex,
        atomic::{AtomicUsize, Ordering},
        mpsc,
    },
    time::Duration,
};

#[path = "beta_components.rs"]
mod components;
use components::Packages;

const SEAL: &str = "3d64f8f98f88217d0bc6aaf0e69e2f482275266d88457f1335e69d5d914e918b";
const ENCODER: &[u8] = include_bytes!("../../../../tools/native_encoder.py");

fn hex(h: &Digest) -> String {
    use std::fmt::Write;
    let mut s = String::with_capacity(64);
    for b in h {
        let _ = write!(s, "{b:02x}");
    }
    s
}
const GPU_SEAL: &str = "b91d57e95c59f3f781c0e52d3d31604c08d99922f2a1ac2ccdcfab4fb446dfdc";
const CUDA: &[u8] = include_bytes!("../../../../tools/native_gpu.py");
const CAPTION: &[u8] = include_bytes!("../../../../tools/native_caption.py");
pub fn caption_recipe() -> Result<Digest> {
    digest(&[b"qwen:llama-b13171:cpu-v1".as_slice(), CAPTION].concat())
}
pub fn recipe() -> Result<Digest> {
    digest(&[SEAL.as_bytes(), ENCODER].concat())
}

fn small(f: &mut File, limit: u64) -> Result<Vec<u8>> {
    let mut data = Vec::new();
    f.take(limit + 1)
        .read_to_end(&mut data)
        .map_err(|_| Error::Blocked)?;
    if data.len() as u64 > limit {
        return Err(Error::Blocked);
    }
    Ok(data)
}

struct HeldDirectory {
    handle: usize,
    path: PathBuf,
    changed: i64,
}
struct Verified {
    files: Vec<File>,
    directories: Vec<HeldDirectory>,
    members: HashMap<PathBuf, usize>,
}
impl Verified {
    // A filesystem can report the same change time for multiple rapid updates.
    // Check the complete set and the identities of the still-pinned files as well.
    fn check_folders(&self) -> Result<()> {
        let mut seen = std::collections::HashSet::with_capacity(self.members.len());
        for parent in &self.directories {
            let folder = &self.files[parent.handle];
            if win::change_time(folder)? != parent.changed {
                return Err(Error::Blocked);
            }
            for child in fs::read_dir(&parent.path).map_err(|_| Error::Blocked)? {
                let child = child.map_err(|_| Error::Blocked)?;
                let path = child.path();
                let index = *self.members.get(&path).ok_or(Error::Blocked)?;
                let dir = child.file_type().map_err(|_| Error::Blocked)?.is_dir();
                let now = open(&path, dir)?;
                if !seen.insert(index) || win::identity(&now)? != win::identity(&self.files[index])?
                {
                    return Err(Error::Blocked);
                }
            }
            if win::change_time(folder)? != parent.changed {
                return Err(Error::Blocked);
            }
        }
        if seen.len() != self.members.len() {
            return Err(Error::Blocked);
        }
        Ok(())
    }
    fn hold(&mut self, path: &Path, file: File, dir: bool) -> Result<()> {
        let index = self.files.len();
        if !self.directories.is_empty() && self.members.insert(path.to_owned(), index).is_some() {
            return Err(Error::Blocked);
        }
        win::plain_stream(&file, dir)?;
        if dir {
            self.directories.push(HeldDirectory {
                handle: index,
                path: path.to_owned(),
                changed: win::change_time(&file)?,
            });
        }
        self.files.push(file);
        Ok(())
    }
}
fn check_tree(
    root: &Path,
    dir: &Path,
    hashes: &mut HashMap<&str, &str>,
    pins: &mut Verified,
    depth: u8,
    completed: &AtomicUsize,
) -> Result<()> {
    if depth > 24 {
        return Err(Error::Blocked);
    }
    for entry in fs::read_dir(dir).map_err(|_| Error::Blocked)? {
        let entry = entry.map_err(|_| Error::Blocked)?;
        let path = entry.path();
        let kind = entry.file_type().map_err(|_| Error::Blocked)?;
        if kind.is_dir() {
            let before = hashes.len();
            pins.hold(&path, open(&path, true)?, true)?;
            check_tree(root, &path, hashes, pins, depth + 1, completed)?;
            if hashes.len() == before {
                return Err(Error::Blocked);
            }
            continue;
        }
        if !kind.is_file() {
            return Err(Error::Blocked);
        }
        let key = path
            .strip_prefix(root)
            .map_err(|_| Error::Blocked)?
            .to_str()
            .ok_or(Error::Blocked)?
            .replace('\\', "/");
        if key == "SHA256SUMS.txt" {
            continue;
        }
        let expected = hashes.remove(key.as_str()).ok_or(Error::Blocked)?;
        let mut file = open(&path, false)?;
        let len = file.metadata().map_err(|_| Error::Blocked)?.len();
        let hash = if len < 1024 * 1024 {
            digest(&small(&mut file, len)?)?
        } else {
            win::hash_file(&mut file, len)?
        };
        if hex(&hash) != expected {
            return Err(Error::Blocked);
        }
        pins.hold(&path, file, false)?;
        completed.fetch_add(1, Ordering::Relaxed);
    }
    Ok(())
}
fn check_kit(root: &Path, completed: &AtomicUsize, seal: &str) -> Result<Verified> {
    completed.store(0, Ordering::Relaxed);
    let mut files = pin(root)?;
    let dir = files.pop().ok_or(Error::Blocked)?;
    let mut held = Verified {
        files,
        directories: vec![],
        members: HashMap::new(),
    };
    held.hold(root, dir, true)?;
    let mut manifest = open(&root.join("SHA256SUMS.txt"), false)?;
    let data = small(&mut manifest, 8 * 1024 * 1024)?;
    if hex(&digest(&data)?) != seal {
        return Err(Error::Blocked);
    }
    held.hold(&root.join("SHA256SUMS.txt"), manifest, false)?;
    let mut hashes = HashMap::new();
    for row in std::str::from_utf8(&data)
        .map_err(|_| Error::Blocked)?
        .lines()
    {
        let (hash, key) = row.split_once("  ").ok_or(Error::Blocked)?;
        if hashes.insert(key, hash).is_some() {
            return Err(Error::Blocked);
        }
    }
    check_tree(root, root, &mut hashes, &mut held, 0, completed)?;
    if !hashes.is_empty() {
        return Err(Error::Blocked);
    }
    held.check_folders()?;
    Ok(held)
}

struct Pipe {
    child: Child,
    _job: OwnedHandle,
    _kit: Arc<Verified>,
    _extension: Option<Arc<Verified>>,
    _caption: Option<Arc<Verified>>,
    background: bool,
    _home: Vec<File>,
    send: mpsc::Sender<Vec<u8>>,
    recv: mpsc::Receiver<Vec<u8>>,
}
impl Pipe {
    fn start(
        root: &Path,
        tmp: &Path,
        kit: Arc<Verified>,
        script: &'static [u8],
        worker: Worker,
        gpu: Option<(&Path, Arc<Verified>)>,
        caption: Option<(&Path, Arc<Verified>)>,
    ) -> Result<Self> {
        let mut dirs = pin(tmp.parent().ok_or(Error::Blocked)?)?;
        if !tmp.try_exists().map_err(|_| Error::Blocked)? {
            fs::create_dir(tmp).map_err(|_| Error::Blocked)?;
        }
        dirs.push(open(tmp, true)?);
        let win = std::env::var_os("SystemRoot").ok_or(Error::Blocked)?;
        let mut command = Command::new(root.join("python/python.exe"));
        command
            .current_dir(caption.as_ref().map_or(root, |v| v.0))
            .args(["-I", "-B", "-S", "-u", "-X", "utf8", "-c"])
            .arg(format!(
                "import sys;exec(compile(sys.stdin.buffer.read({}),'worker','exec'))",
                script.len()
            ))
            .env_clear()
            .env("SystemRoot", &win)
            .env("WINDIR", &win)
            .env("PATH", Path::new(&win).join("System32"))
            .env("USERPROFILE", tmp)
            .env("LOCALAPPDATA", tmp)
            .env("APPDATA", tmp)
            .env("TEMP", tmp)
            .env("TMP", tmp)
            .env("HF_HOME", tmp.join("hf"))
            .env("HF_HUB_OFFLINE", "1")
            .env("TRANSFORMERS_OFFLINE", "1")
            .env("HF_HUB_DISABLE_TELEMETRY", "1")
            .env("TOKENIZERS_PARALLELISM", "false")
            .env("CUDA_VISIBLE_DEVICES", "-1")
            .env("OMP_NUM_THREADS", "5")
            .env("MKL_NUM_THREADS", "5")
            .env("MKL_DYNAMIC", "FALSE")
            .env("OPENBLAS_NUM_THREADS", "1")
            .env("NUMEXPR_NUM_THREADS", "1")
            .creation_flags(0x0800_4000) // CREATE_NO_WINDOW | BELOW_NORMAL_PRIORITY_CLASS
            .stdout(Stdio::piped())
            .stdin(Stdio::piped())
            .stderr(Stdio::null());
        let extension = if worker.accelerated() {
            let (dir, verified) = gpu.ok_or(Error::ProviderUnavailable)?;
            let available = available_vram()?;
            if available < 6000 || !building_allowed() {
                return Err(Error::Busy);
            }
            command
                .env("SHIJING_ACCELERATOR", dir)
                .env("CUDA_VISIBLE_DEVICES", "0")
                .env(
                    "SHIJING_BUILD_DTYPE",
                    if worker == Worker::Cuda16 {
                        "bf16"
                    } else {
                        "fp32"
                    },
                );
            Some(verified)
        } else {
            None
        };
        kit.check_folders()?;
        if let Some((_, files)) = &caption {
            files.check_folders()?;
        }
        if let Some(extension) = &extension {
            extension.check_folders()?;
            if !building_allowed() {
                return Err(Error::Busy);
            }
        }
        let mut child = command.spawn().map_err(|_| Error::ProviderUnavailable)?;
        let job = win_process::supervise(&child).inspect_err(|_| {
            let _ = child.kill();
            let _ = child.wait();
        })?;
        let mut writer = child.stdin.take().ok_or(Error::Blocked)?;
        let mut reader = BufReader::new(child.stdout.take().ok_or(Error::Blocked)?);
        let (send, rx) = mpsc::channel::<Vec<u8>>();
        let (tx, recv) = mpsc::channel();
        std::thread::spawn(move || {
            if writer.write_all(script).is_err() {
                return;
            }
            for frame in rx {
                if writer
                    .write_all(&frame)
                    .and_then(|_| writer.flush())
                    .is_err()
                {
                    break;
                }
                let mut line = Vec::new();
                if reader
                    .by_ref()
                    .take(524_288)
                    .read_until(b'\n', &mut line)
                    .is_err()
                    || line.last() != Some(&b'\n')
                    || tx.send(line).is_err()
                {
                    break;
                }
            }
        });
        Ok(Self {
            child,
            _job: job,
            _kit: kit,
            _extension: extension,
            _caption: caption.map(|v| v.1),
            background: worker.background(),
            _home: dirs,
            send,
            recv,
        })
    }
    fn call(&mut self, input: Vec<u8>, ms: u64) -> Result<Vec<u8>> {
        self.send
            .send(input)
            .map_err(|_| Error::ProviderUnavailable)?;
        let started = std::time::Instant::now();
        let deadline = Duration::from_millis(ms);
        loop {
            let remaining = deadline
                .checked_sub(started.elapsed())
                .ok_or(Error::ProviderUnavailable)?;
            let wait = if self.background {
                remaining.min(Duration::from_millis(180))
            } else {
                remaining
            };
            match self.recv.recv_timeout(wait) {
                Ok(result) => return Ok(result),
                Err(mpsc::RecvTimeoutError::Timeout) if self.background => {
                    if !building_allowed() {
                        return Err(Error::Busy);
                    }
                }
                Err(_) => return Err(Error::ProviderUnavailable),
            }
        }
    }
}
impl Drop for Pipe {
    fn drop(&mut self) {
        let _ = self.child.kill();
        let _ = self.child.wait();
    }
}

fn extension(exe: &Path) -> Result<PathBuf> {
    let locator = exe.with_file_name("Accelerator.location");
    let path = if locator.try_exists().map_err(|_| Error::Blocked)? {
        let bytes = small(&mut open(&locator, false)?, 2048)?;
        PathBuf::from(String::from_utf8(bytes).map_err(|_| Error::Blocked)?)
    } else {
        exe.parent()
            .and_then(Path::parent)
            .ok_or(Error::Blocked)?
            .join("Accelerator")
    };
    crate::check_path(&path)?;
    if path.file_name().and_then(|s| s.to_str()) != Some("Accelerator") {
        return Err(Error::Blocked);
    }
    win::local_volume(&path)?;
    let _chain = pin(&path)?;
    let data = small(
        &mut open(&path.join("SHA256SUMS.txt"), false)?,
        8 * 1024 * 1024,
    )?;
    if hex(&digest(&data)?) != GPU_SEAL {
        return Err(Error::Blocked);
    }
    Ok(path)
}
fn available_vram() -> Result<u64> {
    let system = std::env::var_os("SystemRoot").ok_or(Error::Blocked)?;
    let out = Command::new(Path::new(&system).join("System32/nvidia-smi.exe"))
        .args(["--query-gpu=memory.free", "--format=csv,noheader,nounits"])
        .creation_flags(0x0800_0000)
        .output()
        .map_err(|_| Error::ProviderUnavailable)?;
    if !out.status.success() {
        return Err(Error::ProviderUnavailable);
    }
    std::str::from_utf8(&out.stdout)
        .ok()
        .and_then(|v| v.trim().parse().ok())
        .ok_or(Error::ProviderUnavailable)
}

type Slot = Arc<Mutex<Option<Pipe>>>;
pub struct Kit {
    root: PathBuf,
    gpu: Option<PathBuf>,
    packages: Option<Packages>,
    caption: Option<PathBuf>,
    tmp: PathBuf,
    verified: Mutex<Option<Arc<Verified>>>,
    accelerated: Mutex<Option<Arc<Verified>>>,
    completed: AtomicUsize,
    sessions: Mutex<HashMap<(Worker, String), Slot>>,
}
impl Kit {
    pub fn beta(tmp: PathBuf, caption: bool, gpu: bool) -> Result<Self> {
        let base = tmp.parent().ok_or(Error::Blocked)?.join("Components");
        let packages = Packages::known()?;
        let mut kit = Self::at(packages.search.location(&base)?, tmp);
        if caption {
            kit.caption = packages.caption.location(&base).ok();
        }
        if gpu {
            kit.gpu = packages.accelerator.location(&base).ok();
        }
        kit.packages = Some(packages);
        Ok(kit)
    }
    pub fn query_recipe(&self) -> Result<Digest> {
        if let Some(p) = &self.packages {
            return digest(&[p.search.seal.as_bytes(), ENCODER].concat());
        }
        recipe()
    }
    pub fn label_recipe(&self) -> Result<Digest> {
        if let Some(p) = &self.packages {
            return digest(&[p.caption.seal.as_bytes(), CAPTION].concat());
        }
        caption_recipe()
    }
    fn caption_files(&self, worker: Worker) -> Result<Option<(&Path, Arc<Verified>)>> {
        let Some(p) = &self.packages else {
            return Ok(None);
        };
        if !matches!(worker, Worker::Caption | Worker::Vulkan) {
            return Ok(None);
        }
        if !building_allowed() {
            return Err(Error::Busy);
        }
        let folder = self.caption.as_deref().ok_or(Error::ProviderUnavailable)?;
        let files = check_kit(folder, &AtomicUsize::new(0), &p.caption.seal)?;
        Ok(Some((folder, Arc::new(files))))
    }
    pub fn installed(tmp: PathBuf) -> Result<Self> {
        let exe = std::env::current_exe().map_err(|_| Error::Blocked)?;
        let root = exe
            .parent()
            .and_then(Path::parent)
            .ok_or(Error::Blocked)?
            .join("Models");
        // A private shared kit may be provisioned by the local installer. Its byte seal is
        // identical to the portable component. No request, environment or working directory can select it.
        let locator = exe.with_file_name("Models.location");
        let root = if locator.try_exists().map_err(|_| Error::Blocked)? {
            let mut file = open(&locator, false)?;
            let path = String::from_utf8(small(&mut file, 2048)?).map_err(|_| Error::Blocked)?;
            let path = PathBuf::from(path);
            crate::check_path(&path)?;
            if path.file_name().and_then(|x| x.to_str()) != Some("Models") {
                return Err(Error::Blocked);
            }
            win::local_volume(&path)?;
            let _chain = pin(&path)?;
            path
        } else {
            root
        };
        let mut value = Self::at(root, tmp);
        value.gpu = extension(&exe).ok();
        Ok(value)
    }
    fn at(root: PathBuf, tmp: PathBuf) -> Self {
        Self {
            root,
            tmp,
            gpu: None,
            packages: None,
            caption: None,
            verified: Mutex::new(None),
            accelerated: Mutex::new(None),
            completed: AtomicUsize::new(0),
            sessions: Mutex::new(HashMap::new()),
        }
    }
    // Keep only the read handles of a successfully sealed extension for this Kit lifetime.
    // The device and its children always leave with the worker, including on an editor pause.
    fn accelerator_files(&self, worker: Worker) -> Result<Option<(&Path, Arc<Verified>)>> {
        if !worker.accelerated() {
            return Ok(None);
        }
        let path = self.gpu.as_deref().ok_or(Error::ProviderUnavailable)?;
        if !building_allowed() {
            return Err(Error::Busy);
        }
        let mut pins = self.accelerated.lock().map_err(|_| Error::Blocked)?;
        if let Some(files) = pins.as_ref() {
            return Ok(Some((path, files.clone())));
        }
        let seal = self
            .packages
            .as_ref()
            .map_or(GPU_SEAL, |p| p.accelerator.seal.as_str());
        let files = Arc::new(check_kit(path, &AtomicUsize::new(0), seal)?);
        *pins = Some(files.clone());
        Ok(Some((path, files)))
    }
    fn checked(&self) -> Result<Arc<Verified>> {
        let mut state = self.verified.lock().map_err(|_| Error::Blocked)?;
        if let Some(files) = state.as_ref() {
            return Ok(files.clone());
        }
        let seal = self
            .packages
            .as_ref()
            .map_or(SEAL, |p| p.search.seal.as_str());
        let result = Arc::new(check_kit(&self.root, &self.completed, seal)?);
        *state = Some(result.clone());
        Ok(result)
    }
}
impl Compute for Kit {
    fn can_caption(&self) -> bool {
        self.packages.is_none() || self.caption.is_some()
    }
    fn accelerator(&self) -> bool {
        self.gpu.is_some()
    }
    fn gpu_recipe(&self) -> Result<Digest> {
        let seal = self
            .packages
            .as_ref()
            .map_or(GPU_SEAL, |p| p.accelerator.seal.as_str());
        digest(&[seal.as_bytes(), CUDA].concat())
    }
    fn available(&self) -> bool {
        self.root.join("SHA256SUMS.txt").is_file()
    }
    fn verified_count(&self) -> usize {
        self.completed.load(Ordering::Relaxed)
    }
    fn reserve(&self, bytes: u64) -> Result<()> {
        let budget = 80u64 << 30;
        if bytes > 30u64 << 30
            || win_process::free_bytes(&self.root)? < budget
            || win_process::free_bytes(self.tmp.parent().ok_or(Error::Blocked)?)?
                < budget.saturating_add(bytes)
            || win_process::memory_available()? < 6u64 << 30
        {
            return Err(Error::Busy);
        }
        Ok(())
    }
    fn verify(&self) -> Result<()> {
        self.checked().map(|_| ())
    }
    fn exchange(
        &self,
        kind: Worker,
        model: &str,
        frame: Vec<u8>,
        timeout_ms: u64,
    ) -> Result<Vec<u8>> {
        if self.packages.is_some() && !matches!(model, "gem" | "caption") {
            return Err(Error::ProviderUnavailable);
        }
        let script = match (kind, model) {
            (Worker::Vulkan | Worker::Caption, "caption") => CAPTION,
            (Worker::Cuda32 | Worker::Cuda16, "gem") => CUDA,
            (
                Worker::Text | Worker::Vision | Worker::IndexText | Worker::IndexVision,
                "gem" | "bge" | "dino" | "siglip",
            ) => ENCODER,
            _ => return Err(Error::InvalidInput),
        };
        if frame.is_empty()
            || frame.len() > 34 * 1024 * 1024
            || !(1..=180_000).contains(&timeout_ms)
        {
            return Err(Error::InvalidInput);
        }
        let session = self
            .sessions
            .lock()
            .map_err(|_| Error::Blocked)?
            .entry((kind, model.to_owned()))
            .or_default()
            .clone();
        let mut slot = session.lock().map_err(|_| Error::Blocked)?;
        if kind.background() && !building_allowed() {
            *slot = None;
            return Err(Error::Busy);
        }
        if slot.is_none() {
            *slot = Some(Pipe::start(
                &self.root,
                &self.tmp,
                self.checked()?,
                script,
                kind,
                self.accelerator_files(kind)?,
                self.caption_files(kind)?,
            )?);
        }
        if kind.background()
            && (!building_allowed()
                || (kind == Worker::Vulkan && available_vram().unwrap_or(0) < 1536))
        {
            *slot = None;
            return Err(Error::Busy);
        }
        let result = slot.as_mut().ok_or(Error::Blocked)?.call(frame, timeout_ms);
        if result.is_err() {
            *slot = None;
        }
        result
    }
    fn keep_text(&self, active: &[&str]) {
        if let Ok(mut sessions) = self.sessions.lock() {
            sessions
                .retain(|(kind, name), _| *kind != Worker::Text || active.contains(&name.as_str()));
        }
    }
    fn unload(&self, kind: Worker) {
        if let Ok(mut sessions) = self.sessions.lock() {
            sessions.retain(|(worker, _), _| *worker != kind);
            if kind == Worker::Text
                && sessions.is_empty()
                && let Ok(mut state) = self.verified.lock()
            {
                *state = None;
                if let Ok(mut gpu) = self.accelerated.lock() {
                    *gpu = None;
                }
            }
        }
    }
}
pub fn building_allowed() -> bool {
    win_process::editor_present() == Ok(false)
}

pub fn derived_path(profile: &Path) -> Result<(PathBuf, crate::TrialGuard)> {
    let _parent = pin(profile)?;
    let home = profile.join("SearchDerived");
    if !home.try_exists().map_err(|_| Error::Blocked)? {
        fs::create_dir(&home).map_err(|_| Error::Blocked)?;
    }
    let lease = crate::profile_guard(&home, true)?;
    Ok((home.join("library.sqlite"), lease))
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn verified_folder_addition_invalidates_worker_admission() {
        let dir = std::env::temp_dir().join(format!("sj-sealed-{}", std::process::id()));
        fs::create_dir(&dir).unwrap();
        let file = dir.join("unit");
        fs::write(&file, b"test").unwrap();
        let manifest = dir.join("SHA256SUMS.txt");
        let entry = format!("{}  unit\n", hex(&digest(b"test").unwrap()));
        fs::write(&manifest, &entry).unwrap();
        let mut verified = check_kit(
            &dir,
            &AtomicUsize::new(0),
            &hex(&digest(entry.as_bytes()).unwrap()),
        )
        .unwrap();
        verified.check_folders().unwrap();
        assert!(fs::write(&file, b"other").is_err());
        let unexpected = dir.join("unexpected");
        fs::write(&unexpected, b"new").unwrap();
        assert!(verified.check_folders().is_err());
        // Deterministically exercise the coarse-clock case without changing any system clock.
        let parent = &mut verified.directories[0];
        parent.changed = win::change_time(&verified.files[parent.handle]).unwrap();
        assert!(verified.check_folders().is_err());
        drop(verified);
        fs::remove_file(unexpected).unwrap();
        fs::remove_file(manifest).unwrap();
        fs::remove_file(file).unwrap();
        fs::remove_dir(dir).unwrap();
    }

    #[test]
    fn reject_unregistered_worker_and_manifest() {
        let tmp = std::env::temp_dir().join(format!("component-check-{}", std::process::id()));
        fs::create_dir(&tmp).unwrap();
        let kit = Kit::at(tmp.clone(), tmp.join("tmp"));
        assert!(!kit.available());
        fs::write(tmp.join("SHA256SUMS.txt"), "replaced").unwrap();
        assert!(kit.verify().is_err());
        assert!(kit.exchange(Worker::Text, "unknown", vec![], 500).is_err());
        assert!(!kit.tmp.exists());
    }

    #[test]
    #[ignore = "requires the verified private CPU component"]
    fn private_component() {
        use std::time::Instant;
        let job = PathBuf::from(std::env::var_os("SHIJING_NATIVE_JOB").unwrap());
        let kit = Kit::at(
            PathBuf::from(std::env::var_os("SHIJING_KIT").unwrap()),
            job.join("Worker"),
        );
        assert!(building_allowed());
        let start = Instant::now();
        kit.verify().unwrap();
        println!("verified {:?}", start.elapsed());
        for i in 1..=3 {
            let req = serde_json::json!({"api":"semantic-v1/encode-1","key":"gem","vision":false,"role":"query",
            "texts":["工坊中的陶器"],"seq":i.to_string(),"sizes":[]});
            let tick = Instant::now();
            let row = kit
                .exchange(Worker::Text, "gem", format!("{req}\n").into_bytes(), 60000)
                .unwrap();
            let value: serde_json::Value = serde_json::from_slice(&row).unwrap();
            assert_eq!(value["values"][0].as_array().unwrap().len(), 768);
            assert_eq!(value["device"], "cpu");
            assert_eq!(value["seq"], i.to_string());
            println!("request {i} {:?}", tick.elapsed());
            if i == 1 {
                let slot = kit
                    .sessions
                    .lock()
                    .unwrap()
                    .get(&(Worker::Text, "gem".into()))
                    .unwrap()
                    .clone();
                {
                    let mut held = slot.lock().unwrap();
                    let worker = held.as_mut().unwrap();
                    worker.child.kill().unwrap();
                    assert!(!worker.child.wait().unwrap().success());
                }
                assert!(matches!(
                    kit.exchange(Worker::Text, "gem", format!("{req}\n").into_bytes(), 5000),
                    Err(Error::ProviderUnavailable)
                ));
                assert!(slot.lock().unwrap().is_none());
                println!("PASS controlled child exit and discarded pipe");
            }
        }
        kit.unload(Worker::Text);
        assert!(kit.sessions.lock().unwrap().is_empty());
        assert!(kit.verified.lock().unwrap().is_none());
    }
}

//! A version folder and its signed file identities never confer ownership over adjacent user files.
use crate::{check_path, digest, open, pin, win, win_receipt};
use shijing_application::distribution::Retirement;
use shijing_domain::{
    Error, Result,
    distribution::{Entry, Hash, check_edition, manifest, program_bytes},
};
use std::{
    fs::{self, File, OpenOptions},
    io::{Read, Write},
    os::windows::fs::OpenOptionsExt,
    path::{Path, PathBuf},
};
use windows::Win32::Storage::FileSystem::{
    DELETE, FILE_FLAG_BACKUP_SEMANTICS, FILE_FLAG_OPEN_REPARSE_POINT, FILE_GENERIC_READ,
    FILE_SHARE_READ,
};
const LIST: &str = "SHA256SUMS.txt";
const RECEIPT: &str = "Shijing.install";
const START: &str = "Shijing.retiring";
const END: &str = "Shijing.retired";
fn bad<T>(_: T) -> Error {
    Error::Blocked
}
fn require(ok: bool) -> Result<()> {
    ok.then_some(()).ok_or(Error::Blocked)
}
fn absent(path: &Path) -> Result<()> {
    match fs::symlink_metadata(path) {
        Err(e) if e.kind() == std::io::ErrorKind::NotFound => Ok(()),
        _ => Err(Error::Blocked),
    }
}
fn read_small(path: &Path) -> Result<Vec<u8>> {
    let mut f = open(path, false)?;
    win::plain_stream(&f, false)?;
    let size = f.metadata().map_err(bad)?.len();
    require((1..=1024 * 1024).contains(&size))?;
    let mut value = vec![0; size as usize];
    f.read_exact(&mut value).map_err(bad)?;
    Ok(value)
}
fn fresh(path: &Path) -> Result<File> {
    check_path(path)?;
    OpenOptions::new()
        .write(true)
        .create_new(true)
        .share_mode(0)
        .open(path)
        .map_err(bad)
}
fn write_new(path: &Path, data: &[u8]) -> Result<()> {
    let mut f = fresh(path)?;
    f.write_all(data)
        .and_then(|_| f.sync_all())
        .map_err(|_| Error::Storage)
}
fn nonce() -> Result<String> {
    Ok(win_receipt::random()?[..12]
        .iter()
        .map(|v| format!("{v:02x}"))
        .collect())
}
fn directory(base: &Path, path: &Path) -> Result<Vec<File>> {
    let mut at = base.to_path_buf();
    let mut dirs = vec![open(base, true)?];
    for part in path.strip_prefix(base).map_err(bad)?.components() {
        let std::path::Component::Normal(key) = part else {
            return Err(Error::Blocked);
        };
        at.push(key);
        match fs::create_dir(&at) {
            Ok(()) => (),
            Err(e) if e.kind() == std::io::ErrorKind::AlreadyExists => (),
            _ => return Err(Error::Storage),
        }
        dirs.push(open(&at, true)?);
    }
    Ok(dirs)
}
fn owned(path: &Path, dir: bool) -> Result<File> {
    check_path(path)?;
    let flags = FILE_FLAG_OPEN_REPARSE_POINT.0 | if dir { FILE_FLAG_BACKUP_SEMANTICS.0 } else { 0 };
    let h = OpenOptions::new()
        .access_mode(FILE_GENERIC_READ.0 | DELETE.0)
        .share_mode(FILE_SHARE_READ.0)
        .custom_flags(flags)
        .open(path)
        .map_err(|_| Error::Busy)?;
    require(h.metadata().map_err(bad)?.is_dir() == dir)?;
    win::identity(&h)?;
    win::plain_stream(&h, dir)?;
    Ok(h)
}

pub struct Image {
    base: PathBuf,
    manifest: Hash,
    entries: Vec<Entry>,
    version: String,
    _pins: Vec<File>,
}
impl Image {
    pub fn version(&self) -> &str {
        &self.version
    }
    pub fn read(base: &Path, expected: Hash, version: &str) -> Result<Self> {
        check_path(base)?;
        win::local_volume(base)?;
        let locks = pin(base)?;
        let bytes = read_small(&base.join(LIST))?;
        require(digest(&bytes)? == expected)?;
        let mut entries = manifest(std::str::from_utf8(&bytes).map_err(bad)?)?;
        entries.push(Entry {
            path: LIST.to_owned(),
            digest: expected,
        });
        let raw = read_small(&base.join("VERSION"))?;
        let text = std::str::from_utf8(&raw).map_err(bad)?.trim_end();
        let (major, tag) = text.split_once('-').ok_or(Error::InvalidInput)?;
        require(
            major == version
                && tag.len() <= 32
                && tag.chars().all(|s| s.is_ascii_alphanumeric() || s == '.')
                && !tag.ends_with('.'),
        )?;
        check_edition(text, &entries)?;
        Ok(Self {
            base: base.into(),
            manifest: expected,
            version: text.to_owned(),
            entries,
            _pins: locks,
        })
    }
    pub fn begin(self, parent: &Path, migration: Option<&Path>) -> Result<Draft> {
        check_path(parent)?;
        win::local_volume(parent)?;
        let mut guards = pin(parent)?;
        // Reject a nested destination before writing even the temporary program directory.
        let parent_id = crate::library::chain_id(&guards)?;
        if let Some(origin) = migration {
            check_path(origin)?;
            win::local_volume(origin)?;
            let held = pin(origin)?;
            require(!parent_id.starts_with(&crate::library::chain_id(&held)?))?;
            guards.extend(held);
        }
        let target = parent.join(format!("拾景-{}", self.version));
        absent(&target)?;
        let base = crate::library::chain_id(&self._pins)?;
        require(!parent_id.starts_with(&base))?;
        let path = parent.join(format!("ShijingPending-{}", nonce()?));
        fs::create_dir(&path).map_err(bad)?;
        let lock = open(&path, true)?;
        let initial = win::identity(&lock)?;
        write_new(
            &path.join("Shijing.preparing"),
            &win_receipt::record(self.manifest.to_vec(), true)?,
        )?;
        Ok(Draft {
            image: self,
            path,
            target,
            initial,
            lock: Some(lock),
            _parents: guards,
        })
    }
    pub fn maintenance(self, target: &Path) -> Result<Removal> {
        require(
            target.file_name() == Some(std::ffi::OsStr::new(&format!("拾景-{}", self.version))),
        )?;
        check_path(target)?;
        win::local_volume(target)?;
        let held = pin(target)?;
        require(crate::library::chain_id(&held)? != crate::library::chain_id(&self._pins)?)?;
        absent(&target.join(START))?;
        absent(&target.join(END))?;
        Ok(Removal {
            image: self,
            root: target.into(),
            _pins: held,
            files: vec![],
            out: None,
        })
    }
}
pub struct Draft {
    image: Image,
    path: PathBuf,
    target: PathBuf,
    initial: Vec<u8>,
    lock: Option<File>,
    _parents: Vec<File>,
}
fn identity(
    base: &Path,
    image: &Image,
    handles: &mut Vec<(File, Vec<File>)>,
    remove: bool,
) -> Result<Vec<u8>> {
    let mut value = b"shijing-native/setup/1".to_vec();
    value.extend(win::identity(&open(base, true)?)?);
    value.extend_from_slice(&image.manifest);
    for member in &image.entries {
        let path = base.join(&member.path);
        let parents = pin(path.parent().ok_or(Error::Blocked)?)?;
        let mut file = if remove {
            owned(&path, false)?
        } else {
            open(&path, false)?
        };
        win::plain_stream(&file, false)?;
        let len = file.metadata().map_err(bad)?.len();
        program_bytes(&image.version, member, len)?;
        require(win::hash_file(&mut file, len)? == member.digest)?;
        value.extend(win::identity(&file)?);
        for p in parents.iter().rev().take(member.path.matches('/').count()) {
            value.extend(win::identity(p)?);
        }
        if remove {
            handles.push((file, parents))
        }
    }
    Ok(digest(&value)?.to_vec())
}
impl Draft {
    pub fn copy_all(&self) -> Result<usize> {
        let mut total = 0u64;
        for member in &self.image.entries {
            let src = self.image.base.join(&member.path);
            let dst = self.path.join(&member.path);
            let _held = pin(src.parent().ok_or(Error::Blocked)?)?;
            let mut file = open(&src, false)?;
            win::plain_stream(&file, false)?;
            let len = file.metadata().map_err(bad)?.len();
            let normal = program_bytes(&self.image.version, member, len)?;
            total = total.checked_add(normal).ok_or(Error::Blocked)?;
            require(total <= 2 * 1024 * 1024 * 1024)?;
            let _new = directory(&self.path, dst.parent().ok_or(Error::Blocked)?)?;
            let mut out = fresh(&dst)?;
            require(std::io::copy(&mut file, &mut out).map_err(bad)? == len)?;
            out.sync_all().map_err(bad)?;
        }
        self.check(self.image.entries.len())?;
        Ok(self.image.entries.len())
    }
    pub fn app(&self) -> PathBuf {
        self.path.join("Try")
    }
    pub fn check(&self, count: usize) -> Result<()> {
        require(
            count == self.image.entries.len()
                && self.initial == win::identity(&open(&self.path, true)?)?,
        )?;
        identity(&self.path, &self.image, &mut vec![], false)?;
        absent(&self.target)
    }
    pub fn commit(&mut self) -> Result<()> {
        let proof = identity(&self.path, &self.image, &mut vec![], false)?;
        write_new(&self.path.join(RECEIPT), &win_receipt::record(proof, true)?)?;
        self.lock.take();
        let held = owned(&self.path, true)?;
        require(self.initial == win::identity(&held)?)?;
        absent(&self.target)?;
        win_receipt::rename(&held, &self.target)
    }
}
pub struct Removal {
    image: Image,
    root: PathBuf,
    _pins: Vec<File>,
    files: Vec<(File, Vec<File>)>,
    out: Option<PathBuf>,
}
impl Retirement for Removal {
    fn inspect(&mut self) -> Result<usize> {
        require(self.files.is_empty())?;
        for relative in [
            "Try/LibraryData/NativeLibrary/library.lock",
            "Try/TrialData/NativeTrial/trial.lock",
        ] {
            let lock = self.root.join(relative);
            if fs::symlink_metadata(&lock).is_ok() {
                self._pins
                    .extend(pin(lock.parent().ok_or(Error::Blocked)?)?);
                let guard = OpenOptions::new()
                    .read(true)
                    .share_mode(0)
                    .custom_flags(FILE_FLAG_OPEN_REPARSE_POINT.0)
                    .open(&lock)
                    .map_err(|_| Error::Busy)?;
                win::identity(&guard)?;
                self._pins.push(guard);
            }
        }
        let receipt = win_receipt::record(read_small(&self.root.join(RECEIPT))?, false)?;
        let actual = identity(&self.root, &self.image, &mut self.files, true)?;
        require(actual == receipt)?;
        Ok(self.files.len())
    }
    fn start(&mut self) -> Result<()> {
        require(self.files.len() == self.image.entries.len())?;
        let name = format!("Retained-{}", nonce()?);
        write_new(&self.root.join(START), name.as_bytes())?;
        let dest = self.root.join(name);
        fs::create_dir(&dest).map_err(bad)?;
        self._pins.push(open(&dest, true)?);
        self.out = Some(dest);
        Ok(())
    }
    fn keep(&mut self, index: usize) -> Result<()> {
        let item = self.image.entries.get(index).ok_or(Error::Blocked)?;
        let base = self.out.as_ref().ok_or(Error::Blocked)?;
        let dest = base.join(&item.path);
        let _d = directory(base, dest.parent().ok_or(Error::Blocked)?)?;
        absent(&dest)?;
        win_receipt::rename(&self.files[index].0, &dest)
    }
    fn finish(&mut self) -> Result<()> {
        self.files.clear();
        let base = self.out.as_ref().ok_or(Error::Blocked)?;
        for item in &self.image.entries {
            absent(&self.root.join(&item.path))?;
            let mut f = open(&base.join(&item.path), false)?;
            let len = f.metadata().map_err(bad)?.len();
            require(win::hash_file(&mut f, len)? == item.digest)?;
        }
        write_new(
            &self.root.join(END),
            &win_receipt::record(self.image.manifest.to_vec(), true)?,
        )
    }
}

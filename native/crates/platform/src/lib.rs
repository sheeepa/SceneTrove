#![deny(unsafe_code)]
pub mod compute;
pub mod extensions;
#[allow(unsafe_code)]
mod win;
#[allow(unsafe_code)]
mod win_process;
#[allow(unsafe_code)]
mod win_watch;
pub mod workshop;
use shijing_application::scan::{FileFact, Inspection, SourceReader};
use shijing_domain::{Error, Result};
use std::{
    fs::{self, File, OpenOptions},
    io::Read,
    os::windows::{
        ffi::OsStrExt,
        fs::{MetadataExt, OpenOptionsExt},
    },
    path::{Component, Path, PathBuf, Prefix},
};
use windows::Win32::Storage::FileSystem::{
    FILE_ATTRIBUTE_REPARSE_POINT, FILE_FLAG_BACKUP_SEMANTICS, FILE_FLAG_OPEN_REPARSE_POINT,
    FILE_SHARE_READ, FILE_SHARE_WRITE,
};

pub fn digest(input: &[u8]) -> Result<[u8; 32]> {
    win::sha256(input)
}
fn wide(path: &Path) -> Vec<u8> {
    path.as_os_str()
        .encode_wide()
        .flat_map(u16::to_le_bytes)
        .collect()
}

fn open(path: &Path, dir: bool) -> Result<File> {
    let f = OpenOptions::new()
        .read(true)
        .share_mode(FILE_SHARE_READ.0 | if dir { FILE_SHARE_WRITE.0 } else { 0 })
        .custom_flags(FILE_FLAG_BACKUP_SEMANTICS.0 | FILE_FLAG_OPEN_REPARSE_POINT.0)
        .open(path)
        .map_err(|_| Error::Blocked)?;
    let m = f.metadata().map_err(|_| Error::Blocked)?;
    if m.file_attributes() & FILE_ATTRIBUTE_REPARSE_POINT.0 != 0 || dir != m.is_dir() {
        return Err(Error::Blocked);
    }
    win::identity(&f)?;
    Ok(f)
}

fn check_path(path: &Path) -> Result<()> {
    let mut parts = path.components();
    if !matches!(parts.next(),Some(Component::Prefix(p)) if matches!(p.kind(),Prefix::Disk(_)|Prefix::VerbatimDisk(_)))
        || !matches!(parts.next(), Some(Component::RootDir))
        || path.parent().is_none()
    {
        return Err(Error::Blocked);
    }
    for part in parts {
        let Component::Normal(v) = part else {
            return Err(Error::Blocked);
        };
        let s = v.to_str().ok_or(Error::Blocked)?;
        if s.contains(':') || s.ends_with([' ', '.']) {
            return Err(Error::Blocked);
        }
    }
    Ok(())
}

// Holding the ancestor handles without delete sharing prevents directory substitution.
fn pin(path: &Path) -> Result<Vec<File>> {
    check_path(path)?;
    let mut chain = path.ancestors().collect::<Vec<_>>();
    chain.reverse();
    chain.into_iter().map(|p| open(p, true)).collect()
}

pub struct Tree {
    boundary: PathBuf,
    root: PathBuf,
}
impl Tree {
    pub fn within(boundary: &Path, root: &Path) -> Result<Self> {
        check_path(boundary)?;
        check_path(root)?;
        if root == boundary || !root.starts_with(boundary) {
            return Err(Error::Blocked);
        }
        Ok(Self {
            boundary: boundary.into(),
            root: root.into(),
        })
    }

    fn walk(
        &self,
        path: &Path,
        files: &mut Vec<FileFact>,
        budget: &mut usize,
        depth: usize,
    ) -> Result<()> {
        if depth > 64 {
            return Err(Error::Blocked);
        }
        let _parent = open(path, true)?;
        for entry in fs::read_dir(path).map_err(|_| Error::Blocked)? {
            let entry = entry.map_err(|_| Error::Blocked)?;
            let p = entry.path();
            check_path(&p)?;
            if files.len() >= 20_000 {
                return Err(Error::Blocked);
            }
            if entry.file_type().map_err(|_| Error::Blocked)?.is_dir() {
                self.walk(&p, files, budget, depth + 1)?;
            } else {
                let f = open(&p, false)?;
                let identity = win::identity(&f)?;
                let size = f.metadata().map_err(|_| Error::Blocked)?.len();
                if size > 8 * 1024 * 1024 || size > *budget as u64 {
                    return Err(Error::Blocked);
                }
                *budget -= size as usize;
                let mut bytes = Vec::new();
                f.take(size + 1)
                    .read_to_end(&mut bytes)
                    .map_err(|_| Error::Blocked)?;
                if bytes.len() as u64 != size {
                    return Err(Error::Blocked);
                }
                let key = p
                    .strip_prefix(&self.root)
                    .map_err(|_| Error::Blocked)?
                    .to_str()
                    .ok_or(Error::Blocked)?
                    .replace('\\', "/");
                files.push(FileFact {
                    key,
                    identity,
                    size,
                    digest: digest(&bytes)?,
                    header: bytes[..bytes.len().min(65536)].to_vec(),
                });
            }
        }
        Ok(())
    }
}

impl SourceReader for Tree {
    fn inspect(&self) -> Result<Inspection> {
        let chain = pin(&self.root)?;
        let mut identity = vec![];
        for f in &chain {
            identity.extend(win::identity(f)?);
        }
        let root = self.root.canonicalize().map_err(|_| Error::Blocked)?;
        let boundary = self.boundary.canonicalize().map_err(|_| Error::Blocked)?;
        if !root.starts_with(&boundary) || root == boundary {
            return Err(Error::Blocked);
        }
        let mut files = vec![];
        self.walk(&self.root, &mut files, &mut (128 * 1024 * 1024), 0)?;
        files.sort_by_cached_key(|f| f.key.to_lowercase());
        if files
            .windows(2)
            .any(|pair| pair[0].key.to_lowercase() == pair[1].key.to_lowercase())
        {
            return Err(Error::Blocked);
        }
        Ok(Inspection {
            boundary: wide(&root),
            identity,
            files,
        })
    }
}

#[cfg(feature = "file-lab")]
pub mod lab;

#[cfg(feature = "file-lab")]
mod cleanup;
#[cfg(feature = "controlled-review")]
pub mod controlled;
#[cfg(feature = "file-lab")]
mod project;
pub mod recover;
#[cfg(feature = "file-lab")]
#[allow(unsafe_code)]
mod win_lab;
#[allow(unsafe_code)]
mod win_receipt;

/// Pin the private profile and reject redirection before letting SQLite open any sidecars.
pub struct TrialGuard {
    _chain: Vec<File>,
    _lock: File,
}
pub fn profile_guard(home: &Path, local: bool) -> Result<TrialGuard> {
    let chain = pin(home)?;
    let (db, guard) = if local {
        ("library.sqlite", "library.lock")
    } else {
        ("trial.sqlite", "trial.lock")
    };
    if local {
        for entry in fs::read_dir(home).map_err(|_| Error::Blocked)? {
            let name = entry.map_err(|_| Error::Blocked)?.file_name();
            if !matches!(
                name.to_str(),
                Some(
                    "library.lock"
                        | "library.sqlite"
                        | "library.sqlite-shm"
                        | "library.sqlite-wal"
                        | "library.sqlite-journal"
                )
            ) {
                return Err(Error::Blocked);
            }
        }
    }
    let lock = OpenOptions::new()
        .read(true)
        .write(true)
        .create(true)
        .truncate(false)
        .custom_flags(FILE_FLAG_OPEN_REPARSE_POINT.0)
        .share_mode(0)
        .open(home.join(guard))
        .map_err(|_| Error::Busy)?;
    win::identity(&lock)?;
    lock.try_lock().map_err(|_| Error::Busy)?;
    let exists = home.join(db).try_exists().map_err(|_| Error::Blocked)?;
    for suffix in ["", "-shm", "-wal", "-journal"] {
        let path = home.join(format!("{db}{suffix}"));
        if fs::symlink_metadata(&path).is_ok() {
            if !exists {
                return Err(Error::Blocked);
            }
            open(&path, false)?;
        }
    }
    if !exists
        && fs::read_dir(home)
            .map_err(|_| Error::Blocked)?
            .any(|e| !e.is_ok_and(|x| x.file_name() == guard))
    {
        return Err(Error::Blocked);
    }
    Ok(TrialGuard {
        _chain: chain,
        _lock: lock,
    })
}

pub mod distribution;
pub mod inspection;
pub mod library;
pub mod snapshot;

pub mod discovery;
#[allow(unsafe_code)]
pub mod imaging;
mod reader;

pub mod inbox;
pub mod targets;

pub mod engine;
#[allow(unsafe_code)]
mod win_engine;

mod materials;
mod shipment;

/// A fresh opaque grant for an authenticated session. It is never a file name.
pub fn reference_id() -> shijing_domain::Result<[u8; 32]> {
    win_receipt::random()
}

pub fn normalize(value: &str) -> Result<String> {
    win::fold_filename(value)
}

//! Offline migration. Never hand the original database to SQLite.
use crate::{check_path, open, pin, win, win_receipt};
use shijing_domain::{Error, Result};
use std::{
    fs::{self, File, OpenOptions},
    io::{self, Read, Write},
    os::windows::fs::OpenOptionsExt,
    path::{Path, PathBuf},
};
use windows::Win32::Storage::FileSystem::{
    DELETE, FILE_FLAG_BACKUP_SEMANTICS, FILE_FLAG_OPEN_REPARSE_POINT, FILE_GENERIC_READ,
    FILE_SHARE_READ,
};

fn bad<T>(_: T) -> Error {
    Error::Blocked
}
fn require(ok: bool) -> Result<()> {
    ok.then_some(()).ok_or(Error::Blocked)
}
fn exists(path: &Path) -> Result<bool> {
    match fs::symlink_metadata(path) {
        Ok(_) => Ok(true),
        Err(e) if e.kind() == io::ErrorKind::NotFound => Ok(false),
        _ => Err(Error::Blocked),
    }
}
fn write_new(path: &Path, data: &[u8]) -> Result<()> {
    let mut file = OpenOptions::new()
        .write(true)
        .share_mode(0)
        .create_new(true)
        .open(path)
        .map_err(bad)?;
    file.write_all(data)
        .and_then(|_| file.sync_all())
        .map_err(|_| Error::Storage)
}
fn small(path: &Path) -> Result<Vec<u8>> {
    let mut file = open(path, false)?;
    win::plain_stream(&file, false)?;
    let len = file.metadata().map_err(bad)?.len();
    require((1..=4096).contains(&len))?;
    let mut data = vec![0; len as usize];
    file.read_exact(&mut data).map_err(bad)?;
    Ok(data)
}
fn attestation(profile: &str, size: u64, hash: [u8; 32]) -> Vec<u8> {
    [
        b"shijing-native-backup-1\0".as_slice(),
        profile.as_bytes(),
        &size.to_be_bytes(),
        &hash,
    ]
    .concat()
}
pub(super) fn seal_backup(folder: &Path, profile: &str, size: u64) -> Result<()> {
    let db = folder.join("NativeLibrary/library.sqlite");
    let mut file = open(&db, false)?;
    win::plain_stream(&file, false)?;
    require(
        file.metadata().map_err(bad)?.len() == size
            && !exists(&db.with_file_name("library.sqlite-wal"))?,
    )?;
    let payload = attestation(profile, size, win::hash_file(&mut file, size)?);
    let protected = win_receipt::record(payload.clone(), true)?;
    let path = folder.join("NativeBackup.proof");
    write_new(&path, &protected)?;
    require(win_receipt::record(small(&path)?, false)? == payload)
}

/// Recovery metadata is never sufficient to bypass the SQLite profile check.
pub fn check_activation(root: &Path, profile: &str) -> Result<()> {
    let id = root.join("NativeLibrary.id");
    if exists(&id)? {
        require(small(&id)? == profile.as_bytes())?;
    }
    require(!exists(&root.join("NativeBackup.proof"))?)?;
    let started = root.join("Recovery.started");
    let receipt = root.join("Recovery.checked");
    if !exists(&started)? && !exists(&receipt)? {
        return Ok(());
    }
    require(small(&started)? == b"shijing/local/1" && exists(&id)?)?;
    let label = String::from_utf8(win_receipt::record(small(&receipt)?, false)?).map_err(bad)?;
    let fields: Vec<_> = label.split_ascii_whitespace().collect();
    require(
        fields.len() == 7
            && fields[0] == "native-copy-1"
            && fields[1] == profile
            && fields[2..].iter().all(|n| n.parse::<u64>().is_ok()),
    )
}

#[derive(PartialEq, Eq, Clone, Copy)]
pub enum Origin {
    Backup,
    ClosedLibrary,
}
pub struct Stage {
    from: PathBuf,
    owner: PathBuf,
    pending: PathBuf,
    kind: Origin,
    profile: String,
    initial: Vec<u8>,
    _handles: Vec<File>,
    _exclusive: Option<File>,
    staging: Vec<File>,
}
impl Stage {
    pub fn start(try_dir: &Path, from: &Path, kind: Origin) -> Result<Self> {
        check_path(try_dir)?;
        check_path(from)?;
        win::local_volume(from)?;
        win::local_volume(try_dir)?;
        require(
            try_dir.file_name().is_some_and(|v| v == "Try")
                && !exists(&try_dir.join("LibraryData"))?
                && !exists(&from.join("NativeTrial.id"))?,
        )?;
        let mut handles = pin(try_dir)?;
        let source = pin(from)?;
        let to_id = crate::library::chain_id(&handles)?;
        let from_id = crate::library::chain_id(&source)?;
        require(!from_id.starts_with(&to_id) && !to_id.starts_with(&from_id))?;
        handles.extend(source);
        let home = from.join("NativeLibrary");
        handles.push(open(&home, true)?);
        let profile = String::from_utf8(small(&from.join("NativeLibrary.id"))?).map_err(bad)?;
        require(profile.len() == 32 && profile.bytes().all(|b| b.is_ascii_hexdigit()))?;
        let exclusive = if kind == Origin::ClosedLibrary {
            require(
                from.file_name().is_some_and(|v| v == "LibraryData")
                    && !exists(&from.join("NativeBackup.proof"))?,
            )?;
            check_activation(from, &profile)?;
            let lock = OpenOptions::new()
                .read(true)
                .share_mode(0)
                .custom_flags(FILE_FLAG_OPEN_REPARSE_POINT.0)
                .open(home.join("library.lock"))
                .map_err(|_| Error::Busy)?;
            win::identity(&lock)?;
            win::plain_stream(&lock, false)?;
            require(lock.metadata().map_err(bad)?.len() == 0)?;
            Some(lock)
        } else {
            require(exists(&from.join("NativeBackup.proof"))?)?;
            None
        };
        for file in fs::read_dir(&home).map_err(bad)? {
            let name = file.map_err(bad)?.file_name().into_string().map_err(bad)?;
            require(
                name == "library.sqlite"
                    || (kind == Origin::ClosedLibrary
                        && matches!(
                            name.as_str(),
                            "library.lock" | "library.sqlite-wal" | "library.sqlite-shm"
                        )),
            )?;
        }
        let id: String = win_receipt::random()?
            .iter()
            .map(|n| format!("{n:02x}"))
            .collect();
        let pending = try_dir.join(format!("RecoveryPending-{id}"));
        fs::create_dir(&pending).map_err(bad)?;
        let initial = win::identity(&open(&pending, true)?)?;
        write_new(&pending.join("Recovery.started"), b"shijing/local/1")?;
        fs::create_dir(pending.join("NativeLibrary")).map_err(bad)?;
        Ok(Self {
            from: from.to_owned(),
            owner: try_dir.to_owned(),
            pending,
            kind,
            profile,
            initial,
            _handles: handles,
            _exclusive: exclusive,
            staging: vec![],
        })
    }
    pub fn profile(&self) -> &str {
        &self.profile
    }
    pub fn database(&self) -> PathBuf {
        self.pending.join("NativeLibrary/library.sqlite")
    }
    fn checked(&self) -> Result<()> {
        require(
            win::identity(&open(&self.pending, true)?)? == self.initial
                && small(&self.from.join("NativeLibrary.id"))? == self.profile.as_bytes()
                && !exists(&self.owner.join("LibraryData"))?,
        )
    }
    pub fn freeze(&mut self) -> Result<()> {
        self.checked()?;
        self.staging = pin(&self.pending.join("NativeLibrary"))?;
        let src = self.from.join("NativeLibrary");
        let mut handles = vec![];
        for name in ["library.sqlite", "library.sqlite-wal"] {
            let p = src.join(name);
            if name.ends_with("-wal") && !exists(&p)? {
                continue;
            }
            let file = open(&p, false)?;
            win::plain_stream(&file, false)?;
            let len = file.metadata().map_err(bad)?.len();
            require(name.ends_with("-wal") || len > 0)?;
            handles.push((name, file, len));
        }
        for (name, file, size) in &mut handles {
            let target = self.database().with_file_name(*name);
            let mut dest = OpenOptions::new()
                .write(true)
                .create_new(true)
                .share_mode(0)
                .open(&target)
                .map_err(bad)?;
            let written = io::copy(file, &mut dest).map_err(|_| Error::Storage)?;
            dest.sync_all().map_err(|_| Error::Storage)?;
            require(written == *size && file.metadata().map_err(bad)?.len() == *size)?;
            drop(dest);
            if self.kind == Origin::Backup {
                let mut copy = open(&target, false)?;
                let claim = attestation(&self.profile, *size, win::hash_file(&mut copy, *size)?);
                require(
                    win_receipt::record(small(&self.from.join("NativeBackup.proof"))?, false)?
                        == claim,
                )?;
            }
        }
        require(
            !exists(&src.join("library.sqlite-journal"))?
                && exists(&src.join("library.sqlite-wal"))? == (handles.len() == 2),
        )?;
        self.checked()
    }
    pub fn complete(&mut self, info: &[u8]) -> Result<()> {
        self.checked()?;
        let home = self.pending.join("NativeLibrary");
        let _held = open(&home, true)?;
        let db = open(&self.database(), false)?;
        require(db.metadata().map_err(bad)?.len() > 0)?;
        win::plain_stream(&db, false)?;
        write_new(
            &self.pending.join("Recovery.checked"),
            &win_receipt::record(info.to_vec(), true)?,
        )?;
        write_new(
            &self.pending.join("NativeLibrary.id"),
            self.profile.as_bytes(),
        )?;
        drop(db);
        drop(_held);
        self.staging.clear();
        self.checked()?;
        let dir = OpenOptions::new()
            .access_mode(FILE_GENERIC_READ.0 | DELETE.0)
            .custom_flags(FILE_FLAG_BACKUP_SEMANTICS.0 | FILE_FLAG_OPEN_REPARSE_POINT.0)
            .share_mode(FILE_SHARE_READ.0)
            .open(&self.pending)
            .map_err(bad)?;
        require(win::identity(&dir)? == self.initial)?;
        win_receipt::rename(&dir, &self.owner.join("LibraryData"))
    }
}

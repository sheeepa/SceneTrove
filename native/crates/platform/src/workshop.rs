//! Only new, flat copy directories beneath the current private library.
//! Publication, withdrawal and return are same-volume no-replace directory renames.
use super::{digest, library::chain_id, normalize, open, pin, win, win_process, win_receipt};
use shijing_application::{
    library::Link,
    workshop::{Destination, FileRecord, Location, Run},
};
use shijing_domain::{
    Error, Result,
    outputs::Output,
    production::{MAX_BYTES, safe_filename, safe_stem},
};
use std::{
    fs::{self, File, OpenOptions},
    io::Write,
    os::windows::fs::{MetadataExt, OpenOptionsExt},
    path::{Path, PathBuf},
};
use windows::Win32::Storage::FileSystem::{
    FILE_FLAG_BACKUP_SEMANTICS, FILE_FLAG_OPEN_REPARSE_POINT, FILE_SHARE_READ,
};
pub struct Sandbox(pub PathBuf);
fn fail<T>(_: T) -> Error {
    Error::Blocked
}
fn exists(p: &Path) -> Result<bool> {
    match fs::symlink_metadata(p) {
        Ok(_) => Ok(true),
        Err(e) if e.kind() == std::io::ErrorKind::NotFound => Ok(false),
        _ => Err(Error::Blocked),
    }
}
fn ensure_free(p: &Path, total: u64) -> Result<()> {
    if total > MAX_BYTES || win_process::free_bytes(p)? < (80u64 << 30) + total + (8 << 20) {
        return Err(Error::Busy);
    }
    Ok(())
}
fn expected(file: &File, row: &FileRecord) -> Result<Vec<u8>> {
    win::plain_stream(file, false)?;
    let mut id = win::identity(file)?;
    let m = file.metadata().map_err(fail)?;
    if m.len() != row.item.bytes
        || m.len() > 48 << 20
        || win::hash_file(&mut file.try_clone().map_err(fail)?, m.len())? != row.item.digest
    {
        return Err(Error::RevisionConflict);
    }
    id.extend(m.last_write_time().to_le_bytes());
    id.extend(win::change_time(file)?.to_le_bytes());
    if row.evidence.as_ref().is_some_and(|v| *v != id) {
        return Err(Error::RevisionConflict);
    }
    Ok(id)
}
fn location(root: &Path, r: &Run, side: Location) -> Result<PathBuf> {
    if r.id.len() != 32
        || !r.id.bytes().all(|c| c.is_ascii_hexdigit())
        || !safe_stem(&r.label)
        || !safe_stem(&normalize(&r.label)?)
    {
        return Err(Error::Blocked);
    }
    Ok(root.join(match side {
        Location::Preparing => format!(".staging-{}", r.id),
        Location::Released => r.label.clone(),
        Location::Held => format!(".retained-{}", r.id),
    }))
}
fn exact_names(folder: &Path, rows: &[FileRecord]) -> Result<()> {
    let mut names = rows
        .iter()
        .map(|v| v.item.name.as_str())
        .collect::<std::collections::HashSet<_>>();
    if names.len() != rows.len() || names.iter().any(|name| !safe_filename(name)) {
        return Err(Error::Blocked);
    }
    for found in fs::read_dir(folder).map_err(fail)? {
        let e = found.map_err(fail)?;
        if !e.file_type().map_err(fail)?.is_file()
            || !names.remove(e.file_name().to_str().ok_or(Error::Blocked)?)
        {
            return Err(Error::Blocked);
        }
    }
    if !names.is_empty() {
        return Err(Error::RevisionConflict);
    }
    Ok(())
}
fn absent(root: &Path, label: &str) -> Result<()> {
    let name = normalize(label)?;
    if exists(&root.join(label))? {
        return Err(Error::RevisionConflict);
    }
    for e in fs::read_dir(root).map_err(fail)? {
        let entry = e.map_err(fail)?;
        let other = entry.file_name().into_string().map_err(fail)?;
        if normalize(&other)? == name {
            return Err(Error::RevisionConflict);
        }
    }
    Ok(())
}
fn check_binding(parent: &[File], folder: &File, r: &Run) -> Result<()> {
    if win_receipt::record(r.stage.clone(), false)? != anchor(parent, folder, r)? {
        return Err(Error::RevisionConflict);
    }
    Ok(())
}
fn anchor(parent: &[File], folder: &File, r: &Run) -> Result<Vec<u8>> {
    let mut raw = chain_id(parent)?;
    raw.extend(win::identity(folder)?);
    raw.extend(r.plan);
    raw.extend(r.id.as_bytes());
    raw.extend(r.label.as_bytes());
    Ok(digest(&raw)?.to_vec())
}
fn verify_seal(r: &Run) -> Result<()> {
    if win_receipt::record(r.seal.clone(), false)?
        != digest(&[r.proof()?, r.stage.clone()].concat())?
    {
        return Err(Error::RevisionConflict);
    }
    Ok(())
}
fn verify_rows(folder: &Path, rows: &[FileRecord]) -> Result<()> {
    exact_names(folder, rows)?;
    for r in rows {
        if r.evidence.is_none() {
            return Err(Error::Blocked);
        }
        let file = open(&folder.join(&r.item.name), false)?;
        expected(&file, r)?;
    }
    exact_names(folder, rows)
}
impl Sandbox {
    fn root(&self) -> PathBuf {
        self.0.join("WorkshopCopies")
    }
    fn base(&self, sources: &[Link]) -> Result<Vec<File>> {
        let guards = pin(&self.0)?;
        let chain = chain_id(&guards)?;
        win::local_volume(&self.0)?;
        let path = self.root().to_string_lossy().to_uppercase();
        if self.0.ancestors().any(|p| {
            p.file_name()
                .is_some_and(|name| name.eq_ignore_ascii_case("Content"))
        }) {
            return Err(Error::Blocked);
        }
        for l in sources {
            let other = l
                .root
                .trim_end_matches(['\\', '/'])
                .replace('/', "\\")
                .to_uppercase();
            if path == other
                || chain.starts_with(&l.origin.chain)
                || path.starts_with(&format!("{other}\\"))
                || other.starts_with(&format!("{path}\\"))
            {
                return Err(Error::Blocked);
            }
        }
        Ok(guards)
    }
    fn owned(&self, sources: &[Link]) -> Result<Vec<File>> {
        let _guard = self.base(sources)?;
        let parent = pin(&self.root())?;
        let folder = parent.last().ok_or(Error::Blocked)?;
        win::plain_stream(folder, true)?;
        let id = chain_id(&parent)?;
        let marker = super::targets::read_one(&self.root().join(".shijing-copy-root"), 4096)
            .and_then(|v| win_receipt::record(v, false))
            .map_err(|_| Error::RevisionConflict)?;
        if marker != digest(&[b"Shijing workshop 1".as_slice(), &id].concat())? {
            return Err(Error::RevisionConflict);
        }
        if sources
            .iter()
            .any(|s| s.origin.chain.starts_with(&id) || id.starts_with(&s.origin.chain))
        {
            return Err(Error::Blocked);
        }
        Ok(parent)
    }
    fn open_stage(&self, r: &Run, sources: &[Link]) -> Result<(PathBuf, Vec<File>, File)> {
        let parent = self.owned(sources)?;
        let folder = location(&self.root(), r, Location::Preparing)?;
        let guard = open(&folder, true)?;
        win::plain_stream(&guard, true)?;
        check_binding(&parent, &guard, r)?;
        Ok((folder, parent, guard))
    }
}
impl Destination for Sandbox {
    fn inspect(&self, label: &str, bytes: u64, sources: &[Link]) -> Result<Vec<u8>> {
        if !safe_stem(label) || !safe_stem(&normalize(label)?) {
            return Err(Error::InvalidInput);
        }
        let guard = self.base(sources)?;
        ensure_free(&self.0, bytes)?;
        let mut record = chain_id(&guard)?;
        if exists(&self.root())? {
            let owner = self.owned(sources)?;
            record.extend(chain_id(&owner)?);
            absent(&self.root(), label)?;
        }
        Ok(digest(&record)?.to_vec())
    }
    fn create(&self, r: &Run, sources: &[Link], target: &[u8]) -> Result<Vec<u8>> {
        let _held = self.base(sources)?;
        if target != self.inspect(&r.label, r.rows.iter().map(|v| v.item.bytes).sum(), sources)? {
            return Err(Error::RevisionConflict);
        }
        let root = self.root();
        if !exists(&root)? {
            fs::create_dir(&root).map_err(fail)?;
            let created = pin(&root)?;
            let id = chain_id(&created)?;
            exact_names(&root, &[])?;
            let marker = win_receipt::record(
                digest(&[b"Shijing workshop 1".as_slice(), &id].concat())?.to_vec(),
                true,
            )?;
            super::targets::write_new(&root.join(".shijing-copy-root"), &marker)?;
        }
        let parent = self.owned(sources)?;
        absent(&root, &r.label)?;
        let folder = location(&root, r, Location::Preparing)?;
        fs::create_dir(&folder).map_err(fail)?;
        let guard = open(&folder, true)?;
        win::plain_stream(&guard, true)?;
        exact_names(&folder, &[])?;
        win_receipt::record(anchor(&parent, &guard, r)?, true)
    }
    fn resume(&self, r: &Run, sources: &[Link]) -> Result<()> {
        let (folder, _parent, _guard) = self.open_stage(r, sources)?;
        absent(&self.root(), &r.label)?;
        ensure_free(
            &folder,
            r.rows.iter().skip(r.done()).map(|v| v.item.bytes).sum(),
        )?;
        verify_rows(&folder, &r.rows[..r.done()])
    }
    fn write(&self, r: &Run, out: &Output, sources: &[Link]) -> Result<Vec<u8>> {
        let (folder, _parent, _guard) = self.open_stage(r, sources)?;
        let row = r.rows.get(r.done()).ok_or(Error::Blocked)?;
        if row.item != out.item
            || !safe_filename(&out.item.name)
            || out.item.bytes != out.data.len() as u64
            || out.item.digest != digest(&out.data)?
        {
            return Err(Error::RevisionConflict);
        }
        ensure_free(&folder, out.item.bytes)?;
        exact_names(&folder, &r.rows[..r.done()])?;
        absent(&folder, &out.item.name)?;
        let path = folder.join(&out.item.name);
        let mut file = OpenOptions::new()
            .write(true)
            .create_new(true)
            .share_mode(0)
            .custom_flags(FILE_FLAG_OPEN_REPARSE_POINT.0)
            .open(&path)
            .map_err(fail)?;
        let id = win::identity(&file)?;
        file.write_all(&out.data)
            .and_then(|_| file.sync_all())
            .map_err(fail)?;
        drop(file);
        let written = open(&path, false)?;
        if win::identity(&written)? != id {
            return Err(Error::RevisionConflict);
        }
        expected(&written, row)
    }
    fn seal(&self, r: &Run, sources: &[Link]) -> Result<Vec<u8>> {
        let (folder, _parent, _guard) = self.open_stage(r, sources)?;
        verify_rows(&folder, &r.rows)?;
        win_receipt::record(
            digest(&[r.proof()?, r.stage.clone()].concat())?.to_vec(),
            true,
        )
    }
    fn locate(&self, r: &Run, sources: &[Link]) -> Result<Location> {
        let parent = self.owned(sources)?;
        verify_seal(r)?;
        let mut site = None;
        for side in [Location::Preparing, Location::Released, Location::Held] {
            let folder = location(&self.root(), r, side)?;
            if !exists(&folder)? {
                continue;
            }
            if site.replace(side).is_some() {
                return Err(Error::RevisionConflict);
            }
            let guard = open(&folder, true)?;
            win::plain_stream(&guard, true)?;
            check_binding(&parent, &guard, r)?;
            verify_rows(&folder, &r.rows)?;
        }
        site.ok_or(Error::NotVisible)
    }
    fn relocate(&self, r: &Run, sources: &[Link], from: Location, to: Location) -> Result<()> {
        if !matches!(
            (from, to),
            (Location::Preparing | Location::Held, Location::Released)
                | (Location::Released, Location::Held)
        ) || self.locate(r, sources)? != from
        {
            return Err(Error::Blocked);
        }
        let root = self.root();
        let parent = self.owned(sources)?;
        let origin = location(&root, r, from)?;
        let target = location(&root, r, to)?;
        let file = OpenOptions::new()
            .access_mode(0x10000 | 0x80 | 0x1)
            .share_mode(FILE_SHARE_READ.0)
            .custom_flags(FILE_FLAG_BACKUP_SEMANTICS.0 | FILE_FLAG_OPEN_REPARSE_POINT.0)
            .open(&origin)
            .map_err(fail)?;
        check_binding(&parent, &file, r)?;
        verify_rows(&origin, &r.rows)?;
        absent(
            &root,
            target
                .file_name()
                .and_then(|n| n.to_str())
                .ok_or(Error::Blocked)?,
        )?;
        win_receipt::rename(&file, &target)?;
        drop(file);
        if self.locate(r, sources)? != to {
            return Err(Error::RevisionConflict);
        }
        Ok(())
    }
}

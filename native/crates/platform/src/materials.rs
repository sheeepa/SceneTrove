//! Bounded source reads and exclusive writes shared by rehearsal and same-volume staging.
use crate::{
    digest,
    discovery::{guard_root, stamp},
    open, pin,
    targets::{Registry, write_new},
    win, win_process,
};
use shijing_application::{
    targets::{Project, ProjectStore},
    verification::{FileSpec, Materials, Rehearsal},
};
use shijing_domain::{Error, Result, binding::Digest};
use std::{
    fs::{self, File, OpenOptions},
    io::{self, Write},
    os::windows::fs::{MetadataExt, OpenOptionsExt},
    path::{Path, PathBuf},
};
use windows::Win32::Storage::FileSystem::FILE_FLAG_OPEN_REPARSE_POINT;

fn blocked<T>(_: T) -> Error {
    Error::Blocked
}
pub(crate) fn source(f: &FileSpec) -> Result<(File, Vec<File>)> {
    if f.key.contains(['\\', ':', '\0'])
        || f.key.split('/').any(|s| matches!(s, "" | "." | ".."))
        || !f.key.to_ascii_lowercase().ends_with(".uasset")
    {
        return Err(Error::Blocked);
    }
    let mut chain = guard_root(&f.source)?;
    let path = Path::new(&f.source.root)
        .join(&f.key)
        .with_extension(&f.extension);
    let folder = path.parent().ok_or(Error::Blocked)?;
    chain.extend(pin(folder)?);
    let file = open(&path, false)?;
    win::plain_stream(&file, false)?;
    if file.metadata().map_err(blocked)?.len() != f.part.bytes
        || (f.extension == "uasset" && stamp(&file)? != f.evidence)
    {
        return Err(Error::RevisionConflict);
    }
    Ok((file, chain))
}

pub(crate) fn prepare_parent(root: &Path, relative: &str) -> Result<Vec<File>> {
    let mut p = root.to_owned();
    let mut guards = pin(root)?;
    let mut pieces = relative.split('/').peekable();
    while let Some(name) = pieces.next() {
        if pieces.peek().is_none() {
            break;
        }
        if !shijing_domain::inspection::safe_component(name) {
            return Err(Error::Blocked);
        }
        let expected = p.join(name);
        for item in fs::read_dir(&p).map_err(blocked)? {
            let key = item
                .map_err(blocked)?
                .file_name()
                .into_string()
                .map_err(blocked)?;
            if key.to_lowercase() == name.to_lowercase() && key != name {
                return Err(Error::Blocked);
            }
        }
        if !expected.try_exists().map_err(blocked)? {
            fs::create_dir(&expected).map_err(blocked)?
        }
        let h = open(&expected, true)?;
        win::plain_stream(&h, true)?;
        guards.push(h);
        p = expected;
    }
    Ok(guards)
}
pub(crate) fn confirm(path: &Path, spec: &FileSpec) -> Result<Vec<u8>> {
    let _chain = pin(path.parent().ok_or(Error::Blocked)?)?;
    let mut f = open(path, false)?;
    win::plain_stream(&f, false)?;
    let before = f.metadata().map_err(blocked)?;
    let mut id = win::identity(&f)?;
    if before.len() != spec.part.bytes || win::hash_file(&mut f, before.len())? != spec.part.digest
    {
        return Err(Error::RevisionConflict);
    }
    id.extend(before.last_write_time().to_le_bytes());
    Ok(id)
}
pub(crate) fn copy(spec: &FileSpec, path: &Path) -> Result<Vec<u8>> {
    let (mut input, _guards) = source(spec)?;
    let before = stamp(&input)?;
    let _parent = pin(path.parent().ok_or(Error::Blocked)?)?;
    let mut output = OpenOptions::new()
        .write(true)
        .create_new(true)
        .share_mode(0)
        .custom_flags(FILE_FLAG_OPEN_REPARSE_POINT.0)
        .open(path)
        .map_err(blocked)?;
    let identity = win::identity(&output)?;
    if io::copy(&mut input, &mut output).map_err(blocked)? != spec.part.bytes
        || before != stamp(&input)?
    {
        return Err(Error::RevisionConflict);
    }
    output
        .flush()
        .and_then(|_| output.sync_all())
        .map_err(blocked)?;
    drop(output);
    let final_id = confirm(path, spec)?;
    if !final_id.starts_with(&identity) {
        return Err(Error::RevisionConflict);
    }
    Ok(final_id)
}
fn count(dir: &Path, depth: u8, left: &mut usize) -> Result<()> {
    if depth > 64 {
        return Err(Error::Blocked);
    }
    let _held = open(dir, true)?;
    for row in fs::read_dir(dir).map_err(blocked)? {
        let path = row.map_err(blocked)?.path();
        let info = path.symlink_metadata().map_err(blocked)?;
        if info.file_attributes() & 0x441400 != 0 {
            return Err(Error::Blocked);
        }
        if info.is_dir() {
            count(&path, depth + 1, left)?
        } else {
            *left = left.checked_sub(1).ok_or(Error::Blocked)?;
        }
    }
    Ok(())
}
fn target(r: &Registry, p: &Project) -> Result<PathBuf> {
    if !p.rehearsal || r.inspect(&p.id)?.identity != p.identity {
        return Err(Error::CapabilityDenied);
    }
    Ok(r.project_root(&p.id)?.join("Content"))
}
impl Rehearsal for Registry {
    fn bind(&self, host: &Project, m: &Materials) -> Result<Digest> {
        let content = self.project_root(&host.id)?.join("Content");
        let _held = pin(&content)?;
        let mut proof = Vec::new();
        for f in &m.files {
            let (input, guards) = source(f)?;
            proof.extend(digest(&crate::library::chain_id(&guards)?)?);
            proof.extend(stamp(&input)?);
            let dest = content.join(f.relative()?);
            if f.reuse {
                let dirs = pin(dest.parent().ok_or(Error::Blocked)?)?;
                proof.extend(digest(&crate::library::chain_id(&dirs)?)?);
                proof.extend(stamp(&open(&dest, false)?)?);
            } else if dest.try_exists().map_err(blocked)? {
                return Err(Error::RevisionConflict);
            }
        }
        digest(&proof)
    }
    fn supported(&self) -> bool {
        crate::inbox::image(self.base()).is_ok()
    }
    fn stage(&self, project: &Project, m: &Materials) -> Result<Digest> {
        let content = target(self, project)?;
        let _pin = pin(&content)?;
        let size = m
            .files
            .iter()
            .try_fold(0u64, |a, f| a.checked_add(f.part.bytes))
            .ok_or(Error::Blocked)?;
        if size > 2 << 30
            || win_process::free_bytes(&content)? < (80u64 << 30) + size
            || fs::read_dir(&content).map_err(blocked)?.next().is_some()
            || self.editor_present()?
        {
            return Err(Error::Blocked);
        }
        write_new(
            &self.journal(&project.id)?.join("loading"),
            b"isolated-measurement/1",
        )?;
        for file in &m.files {
            if self.editor_present()? {
                return Err(Error::Busy);
            }
            let key = file.relative()?;
            let _parents = prepare_parent(&content, &key)?;
            copy(file, &content.join(key))?;
        }
        let measured = self.measure(project, m)?;
        write_new(&self.journal(&project.id)?.join("prepared"), &measured)?;
        Ok(measured)
    }
    fn measure(&self, project: &Project, m: &Materials) -> Result<Digest> {
        let content = target(self, project)?;
        let _pin = pin(&content)?;
        let mut left = m.files.len();
        count(&content, 0, &mut left)?;
        if left != 0 {
            return Err(Error::RevisionConflict);
        }
        let mut seen = Vec::new();
        for file in &m.files {
            let key = file.relative()?;
            seen.extend(digest(key.as_bytes())?);
            seen.extend(confirm(&content.join(key), file)?);
            seen.extend(file.part.digest);
        }
        digest(&seen)
    }
}

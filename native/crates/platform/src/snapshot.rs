//! Backup destination is a newly created directory inside this profile. No caller-provided paths.
use super::*;
use std::io::Write;
pub struct Snapshot {
    folder: PathBuf,
    _parents: Vec<File>,
}
impl Snapshot {
    pub fn create(home: &Path, op: &str) -> Result<Self> {
        if op.len() != 32 || !op.bytes().all(|b| b.is_ascii_hexdigit()) {
            return Err(Error::InvalidInput);
        }
        let parent = home.parent().ok_or(Error::Blocked)?.join("Backups");
        let _guard = pin(home)?;
        if !parent.try_exists().map_err(|_| Error::Blocked)? {
            fs::create_dir(&parent).map_err(|_| Error::Storage)?;
        }
        let mut parents = pin(&parent)?;
        let folder = parent.join(op);
        fs::create_dir(&folder).map_err(|_| Error::Blocked)?;
        parents.push(open(&folder, true)?);
        let sub = folder.join("NativeLibrary");
        fs::create_dir(&sub).map_err(|_| Error::Storage)?;
        parents.push(open(&sub, true)?);
        Ok(Self {
            folder,
            _parents: parents,
        })
    }
    pub fn file(&self) -> PathBuf {
        self.folder.join("NativeLibrary/library.sqlite")
    }
    pub fn complete(&self, profile: &str) -> Result<u64> {
        let file = open(&self.file(), false)?;
        let size = file.metadata().map_err(|_| Error::Storage)?.len();
        if size == 0 || profile.len() != 32 {
            return Err(Error::Blocked);
        }
        crate::recover::seal_backup(&self.folder, profile, size)?;
        let mut marker =
            File::create_new(self.folder.join("NativeLibrary.id")).map_err(|_| Error::Storage)?;
        marker
            .write_all(profile.as_bytes())
            .and_then(|_| marker.sync_all())
            .map_err(|_| Error::Storage)?;
        Ok(size)
    }
}

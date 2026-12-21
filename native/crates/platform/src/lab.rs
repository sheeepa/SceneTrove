//! Available only in file-lab builds. Every operation is anchored in a new fixture.
use super::*;
use crate::win_lab as os;
use serde::{Deserialize, Serialize, de::DeserializeOwned};
use shijing_application::{
    intake::IntakeCatalog,
    intake::{IntakeFiles, Recovery},
    scan,
};
use shijing_domain::SourceId;
use std::{collections::BTreeMap, io::Write};
use windows::Win32::Storage::FileSystem::{DELETE, FILE_GENERIC_READ};

#[derive(Debug, Serialize, Deserialize, Eq, PartialEq, Clone)]
pub(crate) struct Stamp {
    pub(crate) id: Vec<u8>,
    pub(crate) dir: bool,
    pub(crate) len: u64,
    time: u64,
    pub(crate) hash: [u8; 32],
}
#[derive(Debug, Serialize, Deserialize, Eq, PartialEq, Clone)]
pub struct Proof(pub(crate) BTreeMap<String, Stamp>);

pub struct Lab {
    root: PathBuf,
    key: Vec<u8>,
    _pins: Vec<File>,
    _lock: File,
    pub(crate) fresh: bool,
    pub(crate) indexed: std::cell::Cell<bool>,
}

pub(crate) fn stamp(f: &File) -> Result<Stamp> {
    let meta = f.metadata().map_err(|_| Error::Blocked)?;
    let dir = meta.is_dir();
    if meta.permissions().readonly() || meta.len() > 8 * 1024 * 1024 {
        return Err(Error::Blocked);
    }
    os::plain_stream(f, dir)?;
    let mut bytes = vec![];
    if !dir {
        let mut cursor = f;
        std::io::Seek::rewind(&mut cursor).map_err(|_| Error::Blocked)?;
        cursor
            .take(meta.len() + 1)
            .read_to_end(&mut bytes)
            .map_err(|_| Error::Blocked)?;
        if bytes.len() as u64 != meta.len() {
            return Err(Error::RevisionConflict);
        }
    }
    Ok(Stamp {
        id: win::identity(f)?,
        dir,
        len: bytes.len() as u64,
        time: if dir { 0 } else { meta.last_write_time() },
        hash: digest(&bytes)?,
    })
}
pub(crate) fn modify(path: &Path, expected: &Stamp) -> Result<File> {
    check_path(path)?;
    let file = OpenOptions::new()
        .access_mode(FILE_GENERIC_READ.0 | DELETE.0)
        .share_mode(FILE_SHARE_READ.0)
        .custom_flags(FILE_FLAG_OPEN_REPARSE_POINT.0 | FILE_FLAG_BACKUP_SEMANTICS.0)
        .open(path)
        .map_err(|_| Error::Blocked)?;
    if stamp(&file)? != *expected {
        return Err(Error::RevisionConflict);
    }
    Ok(file)
}
pub(crate) fn stamp_at(p: &Path, dir: bool) -> Result<Stamp> {
    stamp(&open(p, dir)?)
}
pub(crate) fn write_new(path: &Path, bytes: &[u8]) -> Result<()> {
    let _chain = pin(path.parent().ok_or(Error::Blocked)?)?;
    check_path(path)?;
    let mut f = OpenOptions::new()
        .write(true)
        .create_new(true)
        .share_mode(0)
        .open(path)
        .map_err(|_| Error::Blocked)?;
    f.write_all(bytes)
        .and_then(|_| f.sync_all())
        .map_err(|_| Error::Storage)
}
fn read_file(path: &Path) -> Result<Vec<u8>> {
    let file = open(path, false)?;
    os::plain_stream(&file, false)?;
    let mut data = vec![];
    file.take(4 * 1024 * 1024 + 1)
        .read_to_end(&mut data)
        .map_err(|_| Error::Blocked)?;
    if data.len() > 4 * 1024 * 1024 {
        return Err(Error::Blocked);
    }
    Ok(data)
}
pub(crate) fn inspect_tree(path: &Path) -> Result<Proof> {
    fn walk(root: &Path, p: &Path, out: &mut BTreeMap<String, Stamp>) -> Result<()> {
        let file = open(p, true)?;
        for item in fs::read_dir(p).map_err(|_| Error::Blocked)? {
            let sub = item.map_err(|_| Error::Blocked)?.path();
            check_path(&sub)?;
            let key = sub
                .strip_prefix(root)
                .map_err(|_| Error::Blocked)?
                .to_str()
                .ok_or(Error::Blocked)?
                .replace('\\', "/");
            if key
                .split('/')
                .any(|v| matches!(v.to_ascii_lowercase().as_str(), ".git" | ".svn" | ".hg"))
                || out.len() > 128
                || key.len() > 1024
            {
                return Err(Error::Blocked);
            }
            let meta = fs::symlink_metadata(&sub).map_err(|_| Error::Blocked)?;
            if meta.file_attributes() & FILE_ATTRIBUTE_REPARSE_POINT.0 != 0 {
                return Err(Error::Blocked);
            }
            if meta.is_dir() {
                walk(root, &sub, out)?;
            } else {
                out.insert(key, stamp_at(&sub, false)?);
            }
        }
        let key = p
            .strip_prefix(root)
            .map_err(|_| Error::Blocked)?
            .to_str()
            .ok_or(Error::Blocked)?
            .replace('\\', "/");
        out.insert(key, stamp(&file)?);
        Ok(())
    }
    let _pins = pin(path)?;
    let mut result = BTreeMap::new();
    walk(path, path, &mut result)?;
    Ok(Proof(result))
}
pub(crate) fn same_bytes(left: &Proof, right: &Proof) -> bool {
    left.0.len() == right.0.len()
        && left.0.iter().all(|(key, s)| {
            right
                .0
                .get(key)
                .is_some_and(|p| s.hash == p.hash && s.dir == p.dir && s.len == p.len)
        })
}
pub(crate) fn copy_one(src: &Path, dst: &Path, expected: &Stamp) -> Result<()> {
    let _from = pin(src.parent().ok_or(Error::Blocked)?)?;
    let _to = pin(dst.parent().ok_or(Error::Blocked)?)?;
    let mut file = open(src, false)?;
    if stamp(&file)? != *expected {
        return Err(Error::RevisionConflict);
    }
    std::io::Seek::rewind(&mut file).map_err(|_| Error::Storage)?;
    let mut data = vec![];
    file.read_to_end(&mut data).map_err(|_| Error::Storage)?;
    if digest(&data)? != expected.hash {
        return Err(Error::RevisionConflict);
    }
    write_new(dst, &data)?;
    if stamp_at(dst, false)?.hash != expected.hash {
        return Err(Error::Blocked);
    }
    Ok(())
}
pub(crate) fn move_one(from: &Path, to: &Path, expected: &Stamp) -> Result<()> {
    let _a = pin(from.parent().ok_or(Error::Blocked)?)?;
    let _b = pin(to.parent().ok_or(Error::Blocked)?)?;
    check_path(to)?;
    if to.try_exists().map_err(|_| Error::Blocked)? {
        return Err(Error::Blocked);
    }
    let item = modify(from, expected)?;
    os::rename(&item, to)?;
    drop(item);
    if stamp_at(to, expected.dir)? != *expected {
        return Err(Error::Blocked);
    }
    Ok(())
}
impl Lab {
    pub fn root(&self) -> &Path {
        &self.root
    }
    pub fn create() -> Result<Self> {
        let root = std::env::temp_dir().join(format!(
            "shijing-lab-{:x}",
            u128::from_le_bytes(os::random()?[..16].try_into().unwrap())
        ));
        fs::create_dir(&root).map_err(|_| Error::Blocked)?;
        let guards = pin(&root)?;
        let key = os::random()?.to_vec();
        write_new(&root.join("local.key"), &os::protect(key.clone(), true)?)?;
        write_new(&root.join("run.lock"), &[])?;
        let mut lab = Self::locked(root, guards, key)?;
        lab.fresh = true;
        let ids = lab
            ._pins
            .iter()
            .map(win::identity)
            .collect::<Result<Vec<_>>>()?;
        lab.seal("owner", &ids)?;
        Ok(lab)
    }
    fn locked(root: PathBuf, guards: Vec<File>, key: Vec<u8>) -> Result<Self> {
        let f = open(&root.join("run.lock"), false)?;
        f.try_lock().map_err(|_| Error::Busy)?;
        Ok(Self {
            root,
            key,
            _pins: guards,
            _lock: f,
            fresh: false,
            indexed: std::cell::Cell::new(false),
        })
    }
    pub fn reopen(root: &Path) -> Result<Self> {
        if root.parent() != Some(std::env::temp_dir().as_path())
            || !root
                .file_name()
                .and_then(|s| s.to_str())
                .is_some_and(|s| s.starts_with("shijing-lab-"))
        {
            return Err(Error::Blocked);
        }
        let guards = pin(root)?;
        let key = os::protect(read_file(&root.join("local.key"))?, false)?;
        let lab = Self::locked(root.into(), guards, key)?;
        let expected: Vec<Vec<u8>> = lab.load("owner")?;
        if expected
            != lab
                ._pins
                .iter()
                .map(win::identity)
                .collect::<Result<Vec<_>>>()?
        {
            return Err(Error::Blocked);
        }
        Ok(lab)
    }
    pub(crate) fn path(&self, name: &str) -> PathBuf {
        self.root.join(name)
    }
    pub(crate) fn has(&self, name: &str) -> Result<bool> {
        self.path(&format!("{name}.json"))
            .try_exists()
            .map_err(|_| Error::Blocked)
    }
    pub(crate) fn seal<T: Serialize>(&self, name: &str, value: &T) -> Result<()> {
        let body = serde_json::to_vec(&(name, value)).map_err(|_| Error::InvalidInput)?;
        let mac = os::mac(&self.key, &body)?;
        let record = serde_json::to_vec(&(
            mac,
            serde_json::from_slice::<serde_json::Value>(&body).map_err(|_| Error::Blocked)?,
        ))
        .map_err(|_| Error::Storage)?;
        let temp = self.path(&format!("{name}.pending"));
        write_new(&temp, &record)?;
        move_one(
            &temp,
            &self.path(&format!("{name}.json")),
            &stamp_at(&temp, false)?,
        )
    }
    pub(crate) fn load<T: DeserializeOwned + Serialize>(&self, name: &str) -> Result<T> {
        let raw = read_file(&self.path(&format!("{name}.json")))?;
        let (mac, (label, value)): ([u8; 32], (String, T)) =
            serde_json::from_slice(&raw).map_err(|_| Error::Blocked)?;
        let body = serde_json::to_vec(&(name, &value)).map_err(|_| Error::Blocked)?;
        if label != name || mac != os::mac(&self.key, &body)? {
            return Err(Error::Blocked);
        }
        Ok(value)
    }
}

impl Lab {
    pub fn seed_intake(&self) -> Result<()> {
        let root = self.path("Source");
        fs::create_dir(&root).map_err(|_| Error::Blocked)?;
        for dir in ["Content", "Content/灯", "Empty"] {
            fs::create_dir(root.join(dir)).map_err(|_| Error::Blocked)?;
        }
        for (key, body) in [
            ("Content/灯/Mesh.uasset", "model"),
            ("Content/灯/Mesh.uexp", "sidecar"),
            ("Content/Shared.uasset", "shared"),
        ] {
            write_new(&root.join(key), body.as_bytes())?;
        }
        self.seal("seed", &self.inspect()?)
    }
    fn verified_source(&self, proof: &Proof) -> Result<()> {
        if self.load::<Proof>("seed")? != *proof || self.inspect()? != *proof {
            return Err(Error::RevisionConflict);
        }
        Ok(())
    }
    pub fn reconnect(&self, db: &dyn IntakeCatalog) -> Result<()> {
        if self.reconcile()? != Recovery::NeedsIndex {
            return Err(Error::Blocked);
        }
        self.register(db)?;
        self.complete()
    }
}
impl IntakeFiles for Lab {
    type Proof = Proof;
    fn inspect(&self) -> Result<Proof> {
        inspect_tree(&self.path("Source"))
    }
    fn begin(&self, proof: &Proof) -> Result<usize> {
        self.verified_source(proof)?;
        if self
            .path("Library")
            .try_exists()
            .map_err(|_| Error::Blocked)?
        {
            return Err(Error::Blocked);
        }
        self.seal("job", proof)?;
        fs::create_dir(self.path("stage")).map_err(|_| Error::Blocked)?;
        self.seal("stage-id", &stamp_at(&self.path("stage"), true)?)?;
        Ok(proof.0.len() - 1)
    }
    fn copy(&self, source: &Proof, index: usize) -> Result<()> {
        let _guard = pin(&self.path("stage"))?;
        if self.load::<Stamp>("stage-id")? != stamp_at(&self.path("stage"), true)? {
            return Err(Error::Blocked);
        }
        let (key, s) = source.0.iter().nth(index + 1).ok_or(Error::InvalidInput)?;
        let output = self.path("stage").join(key);
        if s.dir {
            let _chain = pin(output.parent().ok_or(Error::Blocked)?)?;
            fs::create_dir(output).map_err(|_| Error::Blocked)
        } else {
            copy_one(&self.path("Source").join(key), &output, s)
        }
    }
    fn prepare(&self, source: &Proof) -> Result<()> {
        self.verified_source(source)?;
        let staged = inspect_tree(&self.path("stage"))?;
        if !same_bytes(source, &staged) || self.load::<Stamp>("stage-id")? != staged.0[""] {
            return Err(Error::RevisionConflict);
        }
        self.seal("prepared", &staged)
    }
    fn publish(&self, source: &Proof) -> Result<()> {
        self.verified_source(source)?;
        let proof = self.load::<Proof>("prepared")?;
        if inspect_tree(&self.path("stage"))? != proof || !same_bytes(&proof, source) {
            return Err(Error::RevisionConflict);
        }
        move_one(&self.path("stage"), &self.path("Library"), &proof.0[""])?;
        if inspect_tree(&self.path("Library"))? != proof {
            return Err(Error::RevisionConflict);
        }
        Ok(())
    }
    fn register(&self, db: &dyn IntakeCatalog) -> Result<()> {
        if self.reconcile()? != Recovery::NeedsIndex {
            return Err(Error::Blocked);
        }
        let copy = Tree::within(&self.root, &self.path("Library"))?;
        let facts = copy.inspect()?;
        let id = SourceId("lab-copy".into());
        let visible = db.snapshot(&shijing_domain::catalog::ScopeSpec {
            sources: vec![id.clone()],
            ..Default::default()
        })?;
        if visible.items.is_empty() {
            scan::link(&copy, db, Some(&facts), id)?;
            self.indexed.set(self.fresh);
        } else {
            let expected = facts
                .files
                .iter()
                .filter(|f| f.key.ends_with(".uasset"))
                .collect::<Vec<_>>();
            if visible.items.len() != expected.len()
                || !expected.iter().all(|f| {
                    visible.items.iter().any(|a| {
                        a.key == f.key && a.evidence == [f.identity.as_slice(), &f.digest].concat()
                    })
                })
            {
                return Err(Error::RevisionConflict);
            }
        }
        if !self.has("index")? {
            self.seal("index", &self.load::<Proof>("prepared")?)?;
        }
        Ok(())
    }
    fn complete(&self) -> Result<()> {
        let proof = self.load::<Proof>("prepared")?;
        if self.load::<Proof>("index")? != proof || self.reconcile()? != Recovery::NeedsIndex {
            return Err(Error::Blocked);
        }
        self.seal("receipt", &proof)
    }
    fn reconcile(&self) -> Result<Recovery> {
        let original = self.load::<Proof>("job")?;
        if self.verified_source(&original).is_err() {
            return Ok(Recovery::NeedsReview);
        }
        let target = self.path("Library");
        let stage = self.path("stage");
        let exists = target.try_exists().map_err(|_| Error::Blocked)?;
        if !self.has("prepared")? {
            return Ok(if exists || self.has("receipt")? {
                Recovery::NeedsReview
            } else {
                Recovery::Incomplete
            });
        }
        let expected = self.load::<Proof>("prepared")?;
        if !same_bytes(&expected, &original) {
            return Ok(Recovery::NeedsReview);
        }
        if stage.try_exists().map_err(|_| Error::Blocked)? {
            return Ok(
                if !exists && !self.has("receipt")? && inspect_tree(&stage)? == expected {
                    Recovery::Prepared
                } else {
                    Recovery::NeedsReview
                },
            );
        }
        if !exists || inspect_tree(&target)? != expected {
            return Ok(Recovery::NeedsReview);
        }
        if !self.has("receipt")? {
            return Ok(Recovery::NeedsIndex);
        }
        if self.load::<Proof>("receipt")? != expected || self.load::<Proof>("index")? != expected {
            return Ok(Recovery::NeedsReview);
        }
        Ok(Recovery::Completed)
    }
}

//! Only Core-created Host projects under this profile's Scratch directory may receive files.
use crate::{
    digest,
    discovery::stamp,
    library::{WindowsSources, chain_id},
    open, pin, win, win_process, win_receipt,
};
use serde::{Deserialize, Serialize};
use shijing_application::{
    inspection::TargetReader,
    targets::{Project, ProjectStore},
};
use shijing_domain::{Error, Result, library::Origin, target::check_key};
use std::{
    fs::{self, File, OpenOptions},
    io::{Read, Write},
    os::windows::fs::OpenOptionsExt,
    path::{Path, PathBuf},
};
use windows::Win32::Storage::FileSystem::FILE_FLAG_OPEN_REPARSE_POINT;

const DESCRIPTOR:&[u8]=br#"{"FileVersion":3,"EngineAssociation":"5.9","Plugins":[{"Name":"ShijingBridge","Enabled":true,"Optional":true}]}"#;
const CONFIG: &[u8] = b"[HTTP]\nbEnableHttp=False\nbUseNullHttp=True\n";
fn blocked<T>(_: T) -> Error {
    Error::Blocked
}
fn hex(bytes: &[u8]) -> String {
    use std::fmt::Write;
    let mut out = String::new();
    for b in bytes {
        let _ = write!(out, "{b:02x}");
    }
    out
}
pub(crate) fn write_new(path: &Path, data: &[u8]) -> Result<()> {
    let _chain = pin(path.parent().ok_or(Error::Blocked)?)?;
    let mut f = OpenOptions::new()
        .write(true)
        .create_new(true)
        .share_mode(0)
        .custom_flags(FILE_FLAG_OPEN_REPARSE_POINT.0)
        .open(path)
        .map_err(blocked)?;
    win::identity(&f)?;
    f.write_all(data)
        .and_then(|_| f.sync_all())
        .map_err(blocked)
}
pub(crate) fn read_one(path: &Path, limit: usize) -> Result<Vec<u8>> {
    let _chain = pin(path.parent().ok_or(Error::Blocked)?)?;
    let file = open(path, false)?;
    win::plain_stream(&file, false)?;
    let mut data = Vec::new();
    file.take(limit as u64 + 1)
        .read_to_end(&mut data)
        .map_err(blocked)?;
    if data.is_empty() || data.len() > limit {
        return Err(Error::Blocked);
    }
    Ok(data)
}
pub(crate) fn directory(root: &Path) -> Result<File> {
    let _chain = pin(root.parent().ok_or(Error::Blocked)?)?;
    if !root.try_exists().map_err(blocked)? {
        fs::create_dir(root).map_err(blocked)?;
    }
    let f = open(root, true)?;
    win::plain_stream(&f, true)?;
    Ok(f)
}

#[derive(Serialize, Deserialize, Eq, PartialEq)]
#[serde(deny_unknown_fields)]
struct Registration {
    owner: String,
    operation: String,
    key: String,
    chain: Vec<u8>,
    content: String,
    file: Vec<u8>,
    config: Vec<u8>,
}

#[derive(Clone)]
pub struct Registry {
    base: PathBuf,
    profile: String,
}
impl Registry {
    pub(crate) fn base(&self) -> &Path {
        &self.base
    }
    pub fn new(base: PathBuf, profile: String) -> Self {
        Self { base, profile }
    }
    pub(crate) fn project_root(&self, id: &str) -> Result<PathBuf> {
        check_key(id)?;
        Ok(self.base.join("Scratch").join(id).join("Host"))
    }
    pub(crate) fn journal(&self, id: &str) -> Result<PathBuf> {
        check_key(id)?;
        Ok(self.base.join("ProjectRecords").join(id))
    }
    pub(crate) fn editor_epoch(&self, id: &str) -> Result<[u8; 32]> {
        let inbox = self.project_root(id)?.join("BridgeInbox");
        let _chain = pin(inbox.parent().ok_or(Error::Blocked)?)?;
        let folder = open(&inbox, true)?;
        win::plain_stream(&folder, true)?;
        stamp(&folder)?.try_into().map_err(blocked)
    }
    fn measure(&self, id: &str, operation: &str) -> Result<(Registration, Project)> {
        let root = self.project_root(id)?;
        let path = root.join("Host.uproject");
        let descriptor = path.to_str().ok_or(Error::Blocked)?;
        let target = WindowsSources.open(descriptor)?;
        let info = target.info().clone();
        let config = root.join("Config/DefaultEngine.ini");
        let _config = pin(config.parent().ok_or(Error::Blocked)?)?;
        let conf = open(&config, false)?;
        if info.digest != digest(DESCRIPTOR)? || read_one(&config, 4096)? != CONFIG {
            return Err(Error::Blocked);
        }
        let proof = Registration {
            owner: self.profile.clone(),
            operation: operation.into(),
            key: id.into(),
            chain: info.origin.chain.clone(),
            content: info.content.clone(),
            file: stamp(&open(&path, false)?)?,
            config: stamp(&conf)?,
        };
        let identity = hex(&digest(&serde_json::to_vec(&proof).map_err(blocked)?)?);
        target.unchanged()?;
        Ok((
            proof,
            Project {
                id: id.into(),
                descriptor: descriptor.into(),
                rehearsal: operation.starts_with("verify-"),
                facts: info,
                activity: self.editor_epoch(id)?,
                identity,
            },
        ))
    }
    fn registration(&self, id: &str) -> Result<Registration> {
        let bytes = read_one(&self.journal(id)?.join("registration"), 64 * 1024)?;
        serde_json::from_slice(&win_receipt::record(bytes, false)?).map_err(blocked)
    }
    fn key(&self, operation: &str) -> Result<String> {
        let hash = digest(
            format!("shijing/isolated-project/1/{}/{}", self.profile, operation).as_bytes(),
        )?;
        Ok(hex(&hash[..5]))
    }
}
impl ProjectStore for Registry {
    fn origin(&self) -> Result<Origin> {
        win::local_volume(&self.base)?;
        let chain = pin(&self.base)?;
        Ok(Origin {
            chain: chain_id(&chain)?,
            name: "Isolated".into(),
        })
    }
    fn create(&self, operation: &str) -> Result<String> {
        let _base = pin(&self.base)?;
        let id = self.key(operation)?;
        let record = self.journal(&id)?;
        let _parent = directory(record.parent().ok_or(Error::Blocked)?)?;
        if record.try_exists().map_err(blocked)? {
            if self.registration(&id)?.operation != operation {
                return Err(Error::OperationMismatch);
            }
            self.inspect(&id)?;
            return Ok(id);
        }
        let root = self.project_root(&id)?;
        let _scratch = directory(&self.base.join("Scratch"))?;
        if self.registered()?.len() >= 128 {
            return Err(Error::Blocked);
        }
        // A prior directory, even if empty, can never be claimed by this operation.
        fs::create_dir(&record).map_err(blocked)?;
        let _record = open(&record, true)?;
        let work = root.parent().ok_or(Error::Blocked)?;
        fs::create_dir(work).map_err(blocked)?;
        let _work = open(work, true)?;
        fs::create_dir(&root).map_err(blocked)?;
        let _root = open(&root, true)?;
        fs::create_dir(root.join("Content")).map_err(blocked)?;
        let _content = open(&root.join("Content"), true)?;
        fs::create_dir(root.join("Config")).map_err(blocked)?;
        fs::create_dir(root.join("BridgeInbox")).map_err(blocked)?;
        write_new(&root.join("Config/DefaultEngine.ini"), CONFIG)?;
        write_new(&root.join("Host.uproject"), DESCRIPTOR)?;
        let (proof, _) = self.measure(&id, operation)?;
        if fs::read_dir(root.join("Content"))
            .map_err(blocked)?
            .next()
            .is_some()
        {
            return Err(Error::Blocked);
        }
        write_new(
            &record.join("registration"),
            &win_receipt::record(serde_json::to_vec(&proof).map_err(blocked)?, true)?,
        )?;
        self.inspect(&id)?;
        Ok(id)
    }
    fn inspect(&self, id: &str) -> Result<Project> {
        let previous = self.registration(id)?;
        if self.key(&previous.operation)? != id {
            return Err(Error::Blocked);
        }
        let (now, project) = self.measure(id, &previous.operation)?;
        if now != previous {
            return Err(Error::RevisionConflict);
        }
        Ok(project)
    }
    fn registered(&self) -> Result<Vec<String>> {
        let root = self.base.join("ProjectRecords");
        let _base = pin(&self.base)?;
        if !root.try_exists().map_err(blocked)? {
            return Ok(vec![]);
        }
        let _root = open(&root, true)?;
        let mut list = Vec::new();
        for row in fs::read_dir(root).map_err(blocked)? {
            let name = row
                .map_err(blocked)?
                .file_name()
                .into_string()
                .map_err(blocked)?;
            check_key(&name)?;
            if list.len() >= 128 {
                return Err(Error::Blocked);
            }
            list.push(name);
        }
        list.sort();
        Ok(list)
    }
    fn editor_present(&self) -> Result<bool> {
        win_process::editor_present()
    }
}

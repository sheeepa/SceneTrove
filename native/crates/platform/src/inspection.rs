//! Descriptor and package inspection. No launcher, editor session, registry or write handle.
use crate::{
    check_path, digest,
    discovery::{guard_root, stamp},
    library::{WindowsSources, chain_id},
    open, pin, win,
};
use serde::Deserialize;
use shijing_application::{
    inspection::{PackageReader, TargetGuard, TargetReader},
    library::Link,
};
use shijing_domain::{
    Error, Result,
    catalog::Asset,
    inspection::{Descriptor, engine_version, game_path},
    library::Origin,
    transfer::{Part, Parts},
};
use std::{
    collections::{BTreeMap, BTreeSet},
    fs::{self, File},
    io::Read,
    os::windows::fs::MetadataExt,
    path::{Path, PathBuf},
};
#[derive(Deserialize)]
#[serde(rename_all = "PascalCase")]
struct Plugin {
    name: String,
    enabled: bool,
}
#[derive(Deserialize)]
struct Module {
    #[serde(rename = "Name")]
    name: String,
}
#[derive(Deserialize)]
#[serde(rename_all = "PascalCase")]
struct Project {
    file_version: u32,
    engine_association: String,
    #[serde(default)]
    plugins: Vec<Plugin>,
    #[serde(default)]
    modules: Vec<Module>,
}
fn label(name: &str) -> bool {
    !name.trim().is_empty()
        && name.len() <= 160
        && !name
            .chars()
            .any(|c| c.is_control() || matches!(c, '/' | '\\' | ':' | '<' | '>' | '|' | '*' | '?'))
}
fn parse(data: &[u8]) -> Result<Project> {
    let p: Project = serde_json::from_slice(data.strip_prefix(&[0xef, 0xbb, 0xbf]).unwrap_or(data))
        .map_err(|_| Error::InvalidInput)?;
    if p.file_version != 3
        || p.plugins.len() > 512
        || p.modules.len() > 128
        || p.engine_association.split('.').count() != 2
    {
        return Err(Error::Blocked);
    }
    engine_version(&p.engine_association)?;
    let mut unique = BTreeSet::new();
    if p.plugins
        .iter()
        .any(|v| !label(&v.name) || !unique.insert(v.name.to_lowercase()))
    {
        return Err(Error::Blocked);
    }
    unique.clear();
    if p.modules
        .iter()
        .any(|v| !label(&v.name) || !unique.insert(v.name.to_lowercase()))
    {
        return Err(Error::Blocked);
    }
    Ok(p)
}
fn hex(v: &[u8]) -> String {
    v.iter().map(|b| format!("{b:02x}")).collect()
}
fn safe(p: &Path) -> Result<()> {
    check_path(p)?;
    let info = fs::symlink_metadata(p).map_err(|_| Error::Blocked)?;
    if (info.file_attributes() & 0x441400) != 0 {
        return Err(Error::Blocked);
    }
    Ok(())
}
struct Selected {
    info: Descriptor,
    root: PathBuf,
    _parents: Vec<File>,
    project: File,
    initial: Vec<u8>,
}
impl TargetReader for WindowsSources {
    fn open(&self, descriptor: &str) -> Result<Box<dyn TargetGuard>> {
        let path = Path::new(descriptor);
        if descriptor.encode_utf16().count() > 32760
            || descriptor.chars().any(char::is_control)
            || !path
                .extension()
                .is_some_and(|v| v.eq_ignore_ascii_case("uproject"))
        {
            return Err(Error::InvalidInput);
        }
        check_path(path)?;
        win::local_volume(path)?;
        let folder = path.parent().ok_or(Error::InvalidInput)?;
        let parents = pin(folder)?;
        safe(path)?;
        let name = path
            .file_name()
            .and_then(|s| s.to_str())
            .filter(|n| label(n))
            .ok_or(Error::InvalidInput)?;
        let mut project = open(path, false)?;
        win::plain_stream(&project, false)?;
        let initial = stamp(&project)?;
        let size = project.metadata().map_err(|_| Error::Blocked)?.len();
        if !(2..=1024 * 1024).contains(&size) {
            return Err(Error::Blocked);
        }
        let mut data = vec![0; size as usize];
        project.read_exact(&mut data).map_err(|_| Error::Blocked)?;
        let p = parse(&data)?;
        let mut projects = 0;
        for (n, e) in fs::read_dir(folder)
            .map_err(|_| Error::Blocked)?
            .enumerate()
        {
            if n >= 16384 {
                return Err(Error::Blocked);
            }
            let child = e.map_err(|_| Error::Blocked)?.path();
            if child
                .extension()
                .is_some_and(|x| x.eq_ignore_ascii_case("uproject"))
            {
                projects += 1;
                if child.file_name() != path.file_name() {
                    return Err(Error::Blocked);
                }
            }
        }
        if projects != 1 {
            return Err(Error::Blocked);
        }
        let root = folder.join("Content");
        safe(&root)?;
        let content = open(&root, true)?;
        win::plain_stream(&content, true)?;
        let origin = Origin {
            chain: chain_id(&parents)?,
            name: name.into(),
        };
        let info = Descriptor {
            name: name.into(),
            origin,
            digest: digest(&data)?,
            engine: engine_version(&p.engine_association)?,
            plugins: p
                .plugins
                .into_iter()
                .map(|v| (v.name, v.enabled))
                .collect::<BTreeMap<_, _>>(),
            modules: p.modules.into_iter().map(|v| v.name).collect(),
            content: hex(&win::identity(&content)?),
        };
        let mut held = parents;
        held.push(content);
        Ok(Box::new(Selected {
            info,
            root,
            project,
            _parents: held,
            initial,
        }))
    }
}

/// Pin the file before hashing, and recheck the scan evidence before and after every main file.
fn bundle(folder: &Path, stem: &str, owner: Option<&Asset>, remaining: &mut u64) -> Result<Parts> {
    let mut output = Parts::new();
    let prefix = format!("{}.", stem.to_lowercase());
    let mut primary = false;
    for (i, e) in fs::read_dir(folder)
        .map_err(|_| Error::Blocked)?
        .enumerate()
    {
        if i >= 100_000 {
            return Err(Error::Blocked);
        }
        let child = e.map_err(|_| Error::Blocked)?.path();
        let name = child
            .file_name()
            .and_then(|v| v.to_str())
            .ok_or(Error::Blocked)?;
        let lower = name.to_lowercase();
        let Some(extension) = lower.strip_prefix(&prefix) else {
            continue;
        };
        if !matches!(
            extension,
            "uasset" | "uexp" | "ubulk" | "uptnl" | "upayload" | "umap" | "m.ubulk" | "o.ubulk"
        ) {
            continue;
        }
        if name.rsplit_once('.').is_none() || !name.starts_with(&format!("{stem}.")) {
            return Err(Error::RevisionConflict);
        }
        safe(&child)?;
        let mut file = open(&child, false)?;
        win::plain_stream(&file, false)?;
        let main = owner.is_some_and(|a| a.key.rsplit('/').next() == Some(name));
        let before = stamp(&file)?;
        if main && owner.is_some_and(|a| a.evidence != before) {
            return Err(Error::RevisionConflict);
        }
        let bytes = file.metadata().map_err(|_| Error::Blocked)?.len();
        if bytes == 0 {
            return Err(Error::Blocked);
        }
        *remaining = remaining.checked_sub(bytes).ok_or(Error::Blocked)?;
        let sha = win::hash_file(&mut file, bytes)?;
        if before != stamp(&file)? {
            return Err(Error::RevisionConflict);
        }
        if output
            .insert(extension.to_owned(), Part { bytes, digest: sha })
            .is_some()
        {
            return Err(Error::Blocked);
        }
        primary |= main;
    }
    if owner.is_some() && !primary {
        return Err(Error::RevisionConflict);
    }
    Ok(output)
}
impl PackageReader for WindowsSources {
    fn parts(&self, link: &Link, asset: &Asset, remaining: &mut u64) -> Result<Parts> {
        if asset.source != link.id
            || asset.key.contains(['\\', ':', '\0'])
            || asset.key.split('/').any(|s| matches!(s, "" | "." | ".."))
        {
            return Err(Error::Blocked);
        }
        let _root = guard_root(link)?;
        let main = Path::new(&link.root).join(&asset.key);
        let folder = main.parent().ok_or(Error::Blocked)?;
        let _held = pin(folder)?;
        let stem = main
            .file_stem()
            .and_then(|s| s.to_str())
            .ok_or(Error::Blocked)?;
        bundle(folder, stem, Some(asset), remaining)
    }
}
impl TargetGuard for Selected {
    fn info(&self) -> &Descriptor {
        &self.info
    }
    fn unchanged(&self) -> Result<()> {
        if self.initial != stamp(&self.project)? {
            return Err(Error::RevisionConflict);
        }
        Ok(())
    }
    fn existing(&self, path: &str, remaining: &mut u64) -> Result<Parts> {
        if !game_path(path) {
            return Err(Error::Blocked);
        }
        let mut folder = self.root.clone();
        let mut pins = vec![];
        let mut parts = path[6..].split('/').peekable();
        while let Some(step) = parts.next() {
            if parts.peek().is_none() {
                return bundle(&folder, step, None, remaining);
            }
            let mut count = 0;
            for (i, entry) in fs::read_dir(&folder)
                .map_err(|_| Error::Blocked)?
                .enumerate()
            {
                if i >= 100_000 {
                    return Err(Error::Blocked);
                }
                let entry = entry.map_err(|_| Error::Blocked)?;
                let name = entry
                    .file_name()
                    .into_string()
                    .map_err(|_| Error::Blocked)?;
                if name.to_lowercase() == step.to_lowercase() {
                    if name != step {
                        return Err(Error::RevisionConflict);
                    }
                    count += 1;
                }
            }
            if count == 0 {
                return Ok(Parts::new());
            }
            if count != 1 {
                return Err(Error::Blocked);
            }
            folder.push(step);
            safe(&folder)?;
            let sub = open(&folder, true)?;
            win::plain_stream(&sub, true)?;
            pins.push(sub);
        }
        Err(Error::Blocked)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn no_unversioned_or_ambiguous_inputs() {
        assert!(parse(br#"{"FileVersion":3,"EngineAssociation":"5.0","Category":"game"}"#).is_ok());
        for text in [
            r#"{"FileVersion":3,"EngineAssociation":"5.8","EngineAssociation":"5.9"}"#,
            r#"{"FileVersion":3,"EngineAssociation":"{custom}"}"#,
            r#"{"FileVersion":3,"EngineAssociation":"6.0"}"#,
            r#"{"FileVersion":3,"EngineAssociation":"5.9","Plugins":[{"Name":"P","Enabled":true},{"Name":"p","Enabled":false}]}"#,
            r#"{"FileVersion":3,"EngineAssociation":"5.9","Modules":[{"Name":"../Other"}]}"#,
            r#"{"FileVersion":3,"EngineAssociation":"5.9","Plugins":[{"Name":"a"}]}"#,
            r#"{"FileVersion":3,"EngineAssociation":"5.9"}extra"#,
        ] {
            assert!(parse(text.as_bytes()).is_err());
        }
    }
}

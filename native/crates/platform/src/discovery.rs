use super::{
    library::{WindowsSources, chain_id, skip_folder},
    *,
};
use shijing_application::{discovery::*, library::Link};
use shijing_domain::{AssetId, representation::Format};
use std::{collections::VecDeque, fs::ReadDir};

pub(super) fn guard_root(source: &Link) -> Result<Vec<File>> {
    let handles = pin(Path::new(&source.root))?;
    if chain_id(&handles)? != source.origin.chain {
        return Err(Error::RevisionConflict);
    }
    Ok(handles)
}
pub(super) fn stamp(file: &File) -> Result<Vec<u8>> {
    let m = file.metadata().map_err(|_| Error::Blocked)?;
    let mut data = win::identity(file)?;
    data.extend(m.file_size().to_le_bytes());
    data.extend(m.last_write_time().to_le_bytes());
    data.extend(win::change_time(file)?.to_le_bytes());
    Ok(digest(&data)?.to_vec())
}
impl shijing_application::care::Presence for WindowsSources {
    fn present(&self, source: &Link) -> Result<()> {
        guard_root(source).map(|_| ())
    }
}
struct Cursor {
    link: Link,
    pending: VecDeque<PathBuf>,
    current: Option<(PathBuf, ReadDir)>,
    counter: usize,
    limits: shijing_application::pack_edits::Limits,
}
impl Discovery for WindowsSources {
    fn subscribe(
        &self,
        source: &Link,
    ) -> Result<Box<dyn shijing_application::monitoring::Listener>> {
        super::win_watch::Watch::subscribe(source)
    }
    fn sample(&self, source: &Link, paths: &std::collections::BTreeSet<String>) -> Result<Vec<u8>> {
        let _guard = guard_root(source)?;
        let mut bytes = Vec::new();
        for key in paths {
            if key.contains([':', '\\']) || key.split('/').any(|s| matches!(s, "" | "." | "..")) {
                return Err(Error::InvalidInput);
            }
            let path = Path::new(&source.root).join(key);
            check_path(&path)?;
            let Ok(_parent) = pin(path.parent().ok_or(Error::Blocked)?) else {
                bytes.push(0);
                continue;
            };
            let Ok(m) = fs::symlink_metadata(&path) else {
                bytes.push(0);
                continue;
            };
            if m.file_attributes() & 0x441400 != 0 || m.is_dir() {
                bytes.push(1);
                continue;
            }
            if !matches!(
                path.extension()
                    .and_then(|v| v.to_str())
                    .unwrap_or_default()
                    .to_ascii_lowercase()
                    .as_str(),
                "uasset"
                    | "umap"
                    | "uproject"
                    | "uplugin"
                    | "jpg"
                    | "jpeg"
                    | "png"
                    | "gltf"
                    | "glb"
                    | "bin"
                    | "obj"
                    | "mtl"
                    | "fbx"
                    | "tga"
                    | "hdr"
                    | "exr"
            ) {
                bytes.push(2);
                continue;
            }
            // The read handle excludes an active writer. A subsequent quiet sample
            // must see the same file identity, size and write/change timestamps.
            let file = open(&path, false)?;
            bytes.extend(stamp(&file)?);
        }
        Ok(bytes)
    }
    fn walk(
        &self,
        source: &Link,
        limits: shijing_application::pack_edits::Limits,
    ) -> Result<Box<dyn Walker>> {
        guard_root(source)?;
        Ok(Box::new(Cursor {
            link: source.clone(),
            pending: VecDeque::from([PathBuf::from(&source.root)]),
            current: None,
            counter: 0,
            limits,
        }))
    }
}

fn bad(key: String, why: &'static str) -> Entry {
    Entry {
        key,
        id: None,
        size: 0,
        stamp: vec![],
        problem: Some(why),
    }
}
fn relative(root: &str, p: &Path) -> Result<String> {
    Ok(p.strip_prefix(root)
        .map_err(|_| Error::Blocked)?
        .to_str()
        .ok_or(Error::Blocked)?
        .replace('\\', "/"))
}

// A hard link is still ineligible for content access. Only count identical file IDs.
fn alias_key(path: &Path) -> Option<Vec<u8>> {
    check_path(path).ok()?;
    let file = OpenOptions::new()
        .access_mode(windows::Win32::Storage::FileSystem::FILE_READ_ATTRIBUTES.0)
        .share_mode(FILE_SHARE_READ.0)
        .custom_flags(FILE_FLAG_OPEN_REPARSE_POINT.0)
        .open(path)
        .ok()?;
    let id = win::alias_key(&file).ok()?;
    Some(digest(&id).ok()?.to_vec())
}

fn primary(path: &Path, key: &str, source: &Link) -> Result<Entry> {
    check_path(path)?;
    let mut file = open(path, false)?;
    let before = stamp(&file)?;
    let size = file.metadata().map_err(|_| Error::Blocked)?.len();
    let mut header = [0u8; 16];
    if Format::candidate(key) == Some(Format::Unreal)
        && (size < 32
            || file.read_exact(&mut header).is_err()
            || header[..4] != [0xc1, 0x83, 0x2a, 0x9e])
    {
        return Ok(bad(key.into(), "badHeader"));
    }
    let identity = win::identity(&file)?;
    let bytes = [source.id.0.as_bytes(), &identity, key.as_bytes()].concat();
    let id = AssetId(digest(&bytes)?.iter().map(|b| format!("{b:02x}")).collect());
    if stamp(&file)? != before {
        return Err(Error::RevisionConflict);
    }
    Ok(Entry {
        key: key.into(),
        id: Some(id),
        size,
        stamp: before,
        problem: None,
    })
}

// Descriptors are data. Never load plugins or follow paths named by a descriptor.
fn marker(path: &Path, key: String, plugin: bool) -> Marker {
    let examine = || -> Result<(Vec<u8>, bool)> {
        let mut file = open(path, false)?;
        let id = stamp(&file)?;
        let mut bytes = Vec::new();
        if file.metadata().map_err(|_| Error::Blocked)?.len() > 1024 * 1024 {
            return Ok((id, false));
        }
        file.read_to_end(&mut bytes).map_err(|_| Error::Blocked)?;
        let json = serde_json::from_slice::<serde_json::Value>(
            bytes.strip_prefix(&[239, 187, 191]).unwrap_or(&bytes),
        );
        let valid = json
            .ok()
            .and_then(|v| v.get("FileVersion")?.as_u64())
            .is_some_and(|n| n > 0);
        Ok((id, valid))
    };
    let (identity, valid) = examine().unwrap_or_default();
    Marker {
        path: key,
        identity,
        kind: if !valid {
            "ambiguous"
        } else if plugin {
            "plugin"
        } else {
            "project"
        },
    }
}

impl Walker for Cursor {
    fn next(&mut self) -> Result<Batch> {
        let _root = guard_root(&self.link)?;
        let mut batch = Batch {
            markers: vec![],
            artwork: vec![],
            folders: vec![],
            entries: vec![],
            last: false,
        };
        let mut budget = BATCH * 4;
        while budget > 0 && batch.entries.len() < BATCH {
            budget -= 1;
            if self.current.is_none() {
                let Some(path) = self.pending.pop_front() else {
                    batch.last = true;
                    break;
                };
                let key = relative(&self.link.root, &path)?;
                let Ok(_pins) = pin(&path) else {
                    batch.entries.push(bad(key, "unsafeFolder"));
                    continue;
                };
                let identity = win::identity(_pins.last().ok_or(Error::Blocked)?)?;
                batch.markers.push(Marker {
                    path: if key.is_empty() {
                        key.clone()
                    } else {
                        format!("{key}/")
                    },
                    kind: "dir",
                    identity,
                });
                match fs::read_dir(&path) {
                    Ok(entries) => self.current = Some((path, entries)),
                    Err(_) => {
                        batch.entries.push(bad(key, "unreadableFolder"));
                        continue;
                    }
                }
            }
            let (folder, iter) = self.current.as_mut().ok_or(Error::Blocked)?;
            let Ok(_pins) = pin(folder) else {
                batch
                    .entries
                    .push(bad(relative(&self.link.root, folder)?, "unsafeFolder"));
                self.current = None;
                continue;
            };
            let Some(row) = iter.next() else {
                self.current = None;
                continue;
            };
            self.counter += 1;
            let Ok(entry) = row else {
                batch
                    .entries
                    .push(bad(format!("<entry-{}>", self.counter), "enumeration"));
                continue;
            };
            let p = entry.path();
            let Ok(key) = relative(&self.link.root, &p) else {
                batch
                    .entries
                    .push(bad(format!("<name-{}>", self.counter), "unsupportedName"));
                continue;
            };
            if (entry.file_type().is_ok_and(|t| t.is_dir())
                && self.limits.skips(&format!("{key}/")))
                || self.limits.skips(&key)
            {
                continue;
            }
            let Ok(info) = entry.metadata() else {
                batch.entries.push(bad(key, "metadata"));
                continue;
            };
            if info.file_attributes() & 0x441400 != 0 {
                batch.entries.push(bad(key, "redirectOrOffline"));
                continue;
            }
            if info.is_dir() {
                if skip_folder(entry.file_name().to_str().unwrap_or_default()) {
                    batch.entries.push(bad(key, "excludedFolder"));
                } else if key.split('/').count() > 128 || self.pending.len() >= 100_000 {
                    batch.entries.push(bad(key, "folderLimit"));
                } else {
                    batch.folders.push(format!("{key}/"));
                    self.pending.push_back(p);
                }
                continue;
            }
            let ext = p
                .extension()
                .and_then(|s| s.to_str())
                .unwrap_or("")
                .to_ascii_lowercase();
            if matches!(ext.as_str(), "uproject" | "uplugin") {
                batch.markers.push(marker(&p, key, ext == "uplugin"));
                continue;
            }
            if p.extension().and_then(|s| s.to_str()).is_some_and(|ext| {
                matches!(ext.to_ascii_lowercase().as_str(), "png" | "jpg" | "jpeg")
            }) && info.file_size() <= 8 * 1024 * 1024
                && shijing_domain::media::pack_art(&key)
            {
                if let Ok(identity) = open(&p, false).and_then(|f| stamp(&f)) {
                    batch.markers.push(Marker {
                        path: key.clone(),
                        kind: "image",
                        identity,
                    });
                    batch.artwork.push(key.clone());
                }
                if shijing_domain::media::explicit_art(&key) {
                    continue;
                }
            } else if matches!(
                ext.as_str(),
                "bin" | "png" | "jpeg" | "jpg" | "mtl" | "tga" | "hdr" | "exr"
            ) && let Ok(identity) = open(&p, false).and_then(|f| stamp(&f))
            {
                batch.markers.push(Marker {
                    path: key.clone(),
                    kind: "sidecar",
                    identity,
                });
            }
            if !Format::candidate(&key).is_some_and(Format::enabled) {
                continue;
            }
            let item = primary(&p, &key, &self.link).unwrap_or_else(|_| {
                if let Some(identity) = alias_key(&p) {
                    batch.markers.push(Marker {
                        path: key.clone(),
                        kind: "alias",
                        identity,
                    });
                }
                bad(key, "blockedFile")
            });
            batch.entries.push(item);
        }
        Ok(batch)
    }
}

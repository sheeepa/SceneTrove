use super::{
    library::{WindowsSources, chain_id, skip_folder},
    *,
};
use shijing_application::{discovery::*, library::Link};
use shijing_domain::AssetId;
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
}
impl Discovery for WindowsSources {
    fn walk(&self, source: &Link) -> Result<Box<dyn Walker>> {
        guard_root(source)?;
        Ok(Box::new(Cursor {
            link: source.clone(),
            pending: VecDeque::from([PathBuf::from(&source.root)]),
            current: None,
            counter: 0,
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

fn primary(path: &Path, key: &str, source: &Link) -> Result<Entry> {
    check_path(path)?;
    let mut file = open(path, false)?;
    let before = stamp(&file)?;
    let size = file.metadata().map_err(|_| Error::Blocked)?.len();
    let mut header = [0u8; 16];
    if size < 32 || file.read_exact(&mut header).is_err() || header[..4] != [0xc1, 0x83, 0x2a, 0x9e]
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

impl Walker for Cursor {
    fn next(&mut self) -> Result<Batch> {
        let _root = guard_root(&self.link)?;
        let mut batch = Batch {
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
            if p.extension().and_then(|s| s.to_str()).is_some_and(|ext| {
                matches!(ext.to_ascii_lowercase().as_str(), "png" | "jpg" | "jpeg")
            }) && info.file_size() <= 8 * 1024 * 1024
                && shijing_domain::media::pack_art(&key)
            {
                batch.artwork.push(key);
                continue;
            }
            if !matches!(
                p.extension()
                    .and_then(|s| s.to_str())
                    .map(str::to_ascii_lowercase)
                    .as_deref(),
                Some("uasset" | "umap")
            ) {
                continue;
            }
            batch
                .entries
                .push(primary(&p, &key, &self.link).unwrap_or_else(|_| bad(key, "blockedFile")));
        }
        Ok(batch)
    }
}

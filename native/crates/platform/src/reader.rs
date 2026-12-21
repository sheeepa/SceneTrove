use super::{
    discovery::{guard_root, stamp},
    library::WindowsSources,
    *,
};
use shijing_application::{
    library::Link,
    media::{Access, Package},
};
use shijing_domain::catalog::Asset;
use std::io::{Seek, SeekFrom};
struct Pinned {
    file: File,
    _handles: Vec<File>,
    size: u64,
    remaining: usize,
}
impl Package for Pinned {
    fn size(&self) -> u64 {
        self.size
    }
    fn read(&mut self, offset: u64, length: usize) -> Result<Vec<u8>> {
        if length > 8 * 1024 * 1024
            || offset
                .checked_add(length as u64)
                .is_none_or(|e| e > self.size)
        {
            return Err(Error::Blocked);
        }
        self.remaining = self.remaining.checked_sub(length).ok_or(Error::Blocked)?;
        self.file
            .seek(SeekFrom::Start(offset))
            .map_err(|_| Error::Blocked)?;
        let mut bytes = vec![0; length];
        self.file
            .read_exact(&mut bytes)
            .map_err(|_| Error::Blocked)?;
        Ok(bytes)
    }
}
impl Access for WindowsSources {
    fn open(&self, root: &Link, asset: &Asset) -> Result<Box<dyn Package>> {
        if root.id != asset.source
            || asset.key.contains(['\\', ':', '\0'])
            || asset.key.split('/').any(|p| matches!(p, "" | "." | ".."))
        {
            return Err(Error::Blocked);
        }
        let _guard = guard_root(root)?;
        let path = Path::new(&root.root).join(&asset.key);
        check_path(&path)?;
        let handles = pin(path.parent().ok_or(Error::Blocked)?)?;
        let file = open(&path, false)?;
        if stamp(&file)? != asset.evidence {
            return Err(Error::RevisionConflict);
        }
        let size = file.metadata().map_err(|_| Error::Blocked)?.len();
        Ok(Box::new(Pinned {
            file,
            _handles: handles,
            size,
            remaining: 16 * 1024 * 1024,
        }))
    }
    fn digest(&self, bytes: &[u8]) -> Result<[u8; 32]> {
        digest(bytes)
    }
}

impl shijing_application::packs::Artwork for WindowsSources {
    fn original(&self, link: &Link, key: &str) -> Result<Vec<u8>> {
        if key.contains(['\\', ':', '\0'])
            || key.split('/').any(|part| matches!(part, "" | "." | ".."))
        {
            return Err(Error::Blocked);
        }
        let _root = guard_root(link)?;
        let path = Path::new(&link.root).join(key);
        check_path(&path)?;
        let _pins = pin(path.parent().ok_or(Error::Blocked)?)?;
        let file = open(&path, false)?;
        let size = file.metadata().map_err(|_| Error::Blocked)?.len();
        if !(16..=8 * 1024 * 1024).contains(&size) {
            return Err(Error::Blocked);
        }
        let mut bytes = Vec::new();
        file.take(size + 1)
            .read_to_end(&mut bytes)
            .map_err(|_| Error::Blocked)?;
        if bytes.len() as u64 != size {
            return Err(Error::Blocked);
        }
        Ok(bytes)
    }
}

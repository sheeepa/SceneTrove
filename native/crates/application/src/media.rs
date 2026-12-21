//! Evidence-bound media. No filename matching or fallback to an unrelated cache entry.
use crate::{
    catalog::CatalogRead,
    library::{Link, LinkStore},
};
use shijing_domain::{AssetId, Error, Result, SourceId, catalog::Asset};
use std::sync::{Arc, Mutex};

pub const GENERATOR: u32 = 2;
pub const LIMIT: usize = 24;
pub trait Package {
    fn check_streams(&self) -> Result<()> {
        Err(Error::CapabilityDenied)
    }
    fn size(&self) -> u64;
    fn read(&mut self, offset: u64, length: usize) -> Result<Vec<u8>>;
}
pub trait Access: Send + Sync {
    fn relative(&self, _root: &Link, _key: &str, _stamp: &[u8]) -> Result<Box<dyn Package>> {
        Err(Error::CapabilityDenied)
    }
    fn open(&self, root: &Link, asset: &Asset) -> Result<Box<dyn Package>>;
    fn digest(&self, bytes: &[u8]) -> Result<[u8; 32]>;
}
#[derive(PartialEq, Eq)]
pub struct Pixels {
    pub width: u32,
    pub height: u32,
    pub rgb: Vec<[u8; 3]>,
}
pub trait ImageDecoder: Send + Sync {
    fn picture(&self, bytes: &[u8]) -> Option<Pixels> {
        self.pixels(bytes, false)
    }
    fn pixels(&self, bytes: &[u8], embedded: bool) -> Option<Pixels>;
}
pub struct Analysis {
    pub reason: &'static str,
    pub image: Option<Vec<u8>>,
}
impl Analysis {
    pub fn missing(reason: &'static str) -> Self {
        Self {
            reason,
            image: None,
        }
    }
}
pub trait Inspector: Send + Sync {
    fn contract(&self) -> shijing_domain::representation::Contract {
        shijing_domain::representation::Contract::BUILTIN
    }
    fn analyze(
        &self,
        asset: &Asset,
        file: &mut dyn Package,
        decoder: &dyn ImageDecoder,
    ) -> Analysis;
    fn valid(&self, bytes: &[u8]) -> bool;
}
pub struct Proof {
    pub target: Asset,
    pub result: Analysis,
    pub digest: Option<[u8; 32]>,
}
pub trait EvidenceStore: CatalogRead + LinkStore + crate::formats::Store {
    fn pending(&self, id: &SourceId) -> Result<Vec<Asset>>;
    fn store(&self, link: &Link, proofs: &[Proof]) -> Result<()>;
    fn status(&self, asset: &Asset) -> Result<(String, Option<Vec<u8>>)>;
}
pub struct BatchSummary {
    pub completed: usize,
    pub images: usize,
}
pub struct Media {
    pub index: Arc<dyn EvidenceStore>,
    disk: Arc<dyn Access>,
    decoder: Arc<dyn ImageDecoder>,
    reader: Arc<dyn Inspector>,
    slot: Mutex<()>,
}
impl Media {
    pub fn new(
        index: Arc<dyn EvidenceStore>,
        disk: Arc<dyn Access>,
        reader: Arc<dyn Inspector>,
        decoder: Arc<dyn ImageDecoder>,
    ) -> Self {
        Self {
            index,
            disk,
            reader,
            decoder,
            slot: Mutex::new(()),
        }
    }
    fn source(&self, id: &SourceId) -> Result<Link> {
        self.index
            .list()?
            .1
            .into_iter()
            .find(|s| s.state == "active" && &s.id == id)
            .ok_or(Error::NotVisible)
    }
    pub fn next(&self, id: &SourceId, revision: u64) -> Result<BatchSummary> {
        let _slot = self.slot.lock().map_err(|_| Error::Busy)?;
        let link = self.source(id)?;
        if link.revision != revision {
            return Err(Error::RevisionConflict);
        }
        let targets = self.index.pending(id)?;
        let mut rows = vec![];
        let mut size = 0;
        let mut images = 0;
        for target in targets {
            use shijing_domain::representation::{Contract, Format, PREVIEW};
            if Format::candidate(&target.key).is_some_and(|f| f != Format::Unreal) {
                continue;
            }
            Contract::BUILTIN.negotiate(self.reader.contract(), PREVIEW)?;
            let result = match self.disk.open(&link, &target) {
                Ok(mut file) => self
                    .reader
                    .analyze(&target, file.as_mut(), self.decoder.as_ref()),
                Err(_) => Analysis::missing("sourceChanged"),
            };
            let digest = if let Some(bytes) = &result.image {
                if !self.reader.valid(bytes) {
                    return Err(Error::Blocked);
                }
                images += 1;
                size += bytes.len();
                Some(self.disk.digest(bytes)?)
            } else {
                None
            };
            rows.push(Proof {
                target,
                result,
                digest,
            });
            if size >= 4 * 1024 * 1024 {
                break;
            }
        }
        if !rows.is_empty() {
            self.index.store(&link, &rows)?;
        }
        Ok(BatchSummary {
            completed: rows.len(),
            images,
        })
    }
    fn hold(&self, asset: &Asset) -> Result<Vec<Box<dyn Package>>> {
        let link = self.source(&asset.source)?;
        let mut pins = vec![
            self.disk
                .open(&link, asset)
                .map_err(|_| Error::NotVisible)?,
        ];
        if let Some((_, refs)) = self.index.exchange(asset)? {
            for entry in refs {
                if let Some(stamp) = entry.stamp {
                    pins.push(
                        self.disk
                            .relative(&link, &entry.path, &stamp)
                            .map_err(|_| Error::NotVisible)?,
                    );
                }
            }
        }
        Ok(pins)
    }
    pub fn check_reference(&self, id: &AssetId, rev: u64, expected: &[u8; 32]) -> Result<()> {
        let asset = self.index.detail(id)?;
        if asset.rev.0 != rev
            || self.index.status(&asset)?.1.as_deref() != Some(expected.as_slice())
        {
            return Err(Error::NotVisible);
        }
        let _guard = self.hold(&asset)?;
        Ok(())
    }
    pub fn decode_external(&self, bytes: &[u8]) -> Result<Pixels> {
        if bytes.is_empty() || bytes.len() > 8 * 1024 * 1024 {
            return Err(Error::InvalidInput);
        }
        self.decoder.pixels(bytes, false).ok_or(Error::InvalidInput)
    }
    pub fn thumbnail(&self, id: &AssetId, rev: u64) -> Result<Vec<u8>> {
        let asset = self.index.detail(id)?;
        if asset.rev.0 != rev {
            return Err(Error::NotVisible);
        }
        let (_, hash) = self.index.status(&asset)?;
        let digest = hash.ok_or(Error::NotVisible)?;
        let _guard = self.hold(&asset)?;
        let bytes = self.index.thumbnail(id, rev)?;
        if !self.reader.valid(&bytes) || self.disk.digest(&bytes)?.as_slice() != digest {
            return Err(Error::Blocked);
        }
        Ok(bytes)
    }
}

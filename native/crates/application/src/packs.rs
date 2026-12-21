//! Cover selection only operates on currently scoped references.
use crate::{
    catalog::CatalogRead,
    library::{Link, LinkStore},
    media::{ImageDecoder, Media, Pixels},
};
use shijing_domain::{AssetId, Error, Result, SourceId, catalog::Asset, media::Origin};
use std::sync::{Arc, Mutex};

pub struct Pack {
    pub id: String,
    pub path: String,
    pub name: String,
    pub boundary: String,
    pub review: bool,
    pub generation: u64,
    pub counts: std::collections::BTreeMap<String, usize>,
    pub total: usize,
    pub category: String,
    pub hidden: bool,
    pub paused: bool,
    pub source: SourceId,
    pub meshes: usize,
    pub blueprints: usize,
    pub images: usize,
    pub revision: u64,
    pub pinned: bool,
}
pub struct Options {
    pub source: SourceId,
    pub stale: bool,
    pub pinned: Option<(AssetId, Vec<u8>)>,
    pub maps: Vec<Asset>,
    pub models: Vec<Asset>,
    pub originals: Vec<String>,
}
pub trait Artwork: Send + Sync {
    fn original(&self, link: &Link, key: &str) -> Result<Vec<u8>>;
}
pub trait Composer: Send + Sync {
    fn input(&self, data: &[u8]) -> Option<Vec<u8>>;
    fn compose(&self, pictures: &[Pixels]) -> Option<Vec<u8>>;
}
pub trait CoverStore: CatalogRead + LinkStore {
    fn packs(&self) -> Result<(u64, u64, Vec<Pack>)>;
    fn containing(&self, asset: &AssetId) -> Result<String>;
    fn choices(&self, id: &str) -> Result<Options>;
    fn pin(&self, id: &str, a: Option<&Asset>, expected: u64, op: &str) -> Result<()>;
}
pub struct CoverImage {
    pub origin: Option<Origin>,
    pub stale: bool,
    pub bytes: Vec<u8>,
}
pub struct Covers {
    pub catalog: Arc<dyn CoverStore>,
    disk: Arc<dyn Artwork>,
    composer: Arc<dyn Composer>,
    decoder: Arc<dyn ImageDecoder>,
    gate: Mutex<()>,
}
impl Covers {
    pub fn new(
        catalog: Arc<dyn CoverStore>,
        disk: Arc<dyn Artwork>,
        composer: Arc<dyn Composer>,
        decoder: Arc<dyn ImageDecoder>,
    ) -> Self {
        Self {
            catalog,
            disk,
            composer,
            decoder,
            gate: Mutex::new(()),
        }
    }
    pub fn change(
        &self,
        id: &str,
        choice: Option<(AssetId, u64)>,
        expected: u64,
        op: &str,
        media: &Media,
    ) -> Result<()> {
        let asset = if let Some((target, rev)) = choice {
            let a = self.catalog.detail(&target)?;
            if a.rev.0 != rev || self.catalog.containing(&target)? != id && a.source.0 != id {
                return Err(Error::RevisionConflict);
            }
            media.thumbnail(&a.id, rev)?;
            Some(a)
        } else {
            None
        };
        self.catalog.pin(id, asset.as_ref(), expected, op)
    }
    pub fn render(&self, id: &str, scope: u64, version: u64, media: &Media) -> Result<CoverImage> {
        let _gate = self.gate.lock().map_err(|_| Error::Busy)?;
        let valid = || -> Result<()> {
            let current = self.catalog.state()?.version;
            if current.scope != scope || current.catalog != version {
                return Err(Error::ScopeChanged);
            }
            Ok(())
        };
        valid()?;
        let opts = self.catalog.choices(id)?;
        let link = self
            .catalog
            .list()?
            .1
            .into_iter()
            .find(|s| s.id == opts.source && s.state == "active")
            .ok_or(Error::NotVisible)?;
        let result = self.choose(&link, opts, media);
        valid()?;
        Ok(result)
    }
    fn choose(&self, link: &Link, opts: Options, media: &Media) -> CoverImage {
        let pick = |a: &Asset| {
            let data = media.thumbnail(&a.id, a.rev.0).ok()?;
            self.decoder.pixels(&data, false)
        };
        let mut stale = opts.stale;
        if let Some((id, expected)) = opts.pinned {
            if let Ok(asset) = self.catalog.detail(&id)
                && asset.source == link.id
                && asset.evidence == expected
                && let Ok(bytes) = media.thumbnail(&id, asset.rev.0)
            {
                return CoverImage {
                    origin: Some(Origin::Pinned),
                    stale,
                    bytes,
                };
            }
            stale = true;
        }
        let from = |origin, pictures: &[Pixels]| {
            self.composer.compose(pictures).map(|bytes| CoverImage {
                origin: Some(origin),
                stale,
                bytes,
            })
        };
        for origin in Origin::AUTOMATIC {
            if origin == Origin::Original {
                for key in opts.originals.iter().take(12) {
                    if shijing_domain::media::pack_art(key)
                        && let Ok(bytes) = self.disk.original(link, key)
                        && let Some(valid) = self.composer.input(&bytes)
                        && let Some(pic) = self.decoder.pixels(&valid, false)
                        && let Some(result) = from(origin, &[pic])
                    {
                        return result;
                    }
                }
            } else {
                for a in opts.maps.iter().filter(|m| {
                    shijing_domain::media::showcase(&m.name) == (origin == Origin::Showcase)
                }) {
                    if let Some(pic) = pick(a)
                        && let Some(result) = from(origin, &[pic])
                    {
                        return result;
                    }
                }
            }
        }
        let mut pics: Vec<Pixels> = vec![];
        let mut folders = std::collections::BTreeSet::new();
        let mut secondary = Vec::new();
        for asset in &opts.models {
            let folder = asset.key.rsplit_once('/').map_or("", |v| v.0);
            if !folders.insert(folder) {
                secondary.push(asset);
                continue;
            }
            if let Some(p) = pick(asset)
                && !pics.iter().any(|old| old == &p)
            {
                pics.push(p)
            }
            if pics.len() == 3 {
                break;
            }
        }
        for asset in secondary {
            if pics.len() == 3 {
                break;
            }
            if let Some(p) = pick(asset)
                && !pics.iter().any(|old| old == &p)
            {
                pics.push(p)
            }
        }
        from(Origin::Montage, &pics).unwrap_or(CoverImage {
            origin: None,
            stale,
            bytes: vec![],
        })
    }
}

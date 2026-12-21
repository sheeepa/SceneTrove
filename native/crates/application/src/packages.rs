use super::{
    catalog::CatalogRead,
    library::{Link, LinkStore},
    media::{Access, Package},
};
use shijing_domain::{Error, Result, SourceId, catalog::Asset, packages::Metadata};
use std::sync::{Arc, Mutex};

pub const PARSER: u32 = 4;
pub trait Parser: Send + Sync {
    fn contract(&self) -> shijing_domain::representation::Contract {
        shijing_domain::representation::Contract::BUILTIN
    }
    fn parse(&self, asset: &Asset, file: &mut dyn Package) -> Metadata;
}
pub trait PackageStore: CatalogRead + LinkStore + crate::formats::Store {
    fn unparsed(&self, id: &SourceId) -> Result<Vec<Asset>>;
    fn write_metadata(&self, link: &Link, rows: &[(Asset, Metadata)]) -> Result<()>;
    fn metadata(&self, asset: &Asset) -> Result<Option<Metadata>>;
}
pub struct Packages {
    pub store: Arc<dyn PackageStore>,
    disk: Arc<dyn Access>,
    parser: Arc<dyn Parser>,
    host: Option<crate::formats::Host>,
    slot: Mutex<()>,
}
impl Packages {
    pub fn new(
        store: Arc<dyn PackageStore>,
        disk: Arc<dyn Access>,
        parser: Arc<dyn Parser>,
    ) -> Self {
        Self {
            store,
            disk,
            parser,
            host: None,
            slot: Mutex::new(()),
        }
    }
    pub fn with_reader(mut self, host: crate::formats::Host) -> Self {
        self.host = Some(host);
        self
    }
    pub fn next(&self, id: &SourceId, rev: u64) -> Result<usize> {
        Ok(self.batch(id, rev)?.0)
    }
    pub fn batch(&self, id: &SourceId, rev: u64) -> Result<(usize, usize, usize)> {
        let _guard = self.slot.lock().map_err(|_| Error::Busy)?;
        let link = self
            .store
            .list()?
            .1
            .into_iter()
            .find(|s| &s.id == id && s.state == "active")
            .ok_or(Error::NotVisible)?;
        if link.revision != rev {
            return Err(Error::RevisionConflict);
        }
        let mut rows = Vec::new();
        for a in self.store.unparsed(id)? {
            use shijing_domain::representation::{Contract, Format, INSPECT};
            if let Some(format) = Format::candidate(&a.key)
                && format != Format::Unreal
            {
                if !rows.is_empty() {
                    break;
                }
                let host = self.host.as_ref().ok_or(Error::CapabilityDenied)?;
                let has_image =
                    host.run(self.store.as_ref(), self.disk.as_ref(), &link, &a, format)?;
                return Ok((1, 1, usize::from(has_image)));
            }
            Contract::BUILTIN.negotiate(self.parser.contract(), INSPECT)?;
            let mut m = match self.disk.open(&link, &a) {
                Err(_) => Metadata {
                    status: "sourceChanged".into(),
                    ..Default::default()
                },
                Ok(mut file) => self.parser.parse(&a, file.as_mut()),
            };
            m.resolve(&a.key, &link.origin.name, &link.layout);
            rows.push((a, m));
        }
        if !rows.is_empty() {
            self.store.write_metadata(&link, &rows)?;
        }
        Ok((rows.len(), 0, 0))
    }
}

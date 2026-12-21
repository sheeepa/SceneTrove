use shijing_domain::{
    AssetId, Result, SourceId,
    catalog::{Asset, ScopeSpec, SourceState},
};

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Version {
    pub scope: u64,
    pub catalog: u64,
    pub sequence: u64,
}
#[derive(Clone, Debug)]
pub struct State {
    pub version: Version,
    pub source_count: usize,
    pub visible_count: usize,
}
#[derive(Clone, Debug)]
pub struct Snapshot {
    pub version: Version,
    pub items: Vec<Asset>,
    pub unknown: usize,
    pub too_tall: usize,
    pub projection_us: u64,
    pub filter_us: u64,
}
pub struct Records {
    pub rows: Vec<Asset>,
    pub bytes: usize,
    by_id: std::sync::OnceLock<Box<[u32]>>,
    pub scope: u64,
    pub catalog: u64,
}
impl Records {
    pub fn new(rows: Vec<Asset>, v: &Version) -> Self {
        let mut rows = rows;
        rows.shrink_to_fit();
        let heap = rows
            .iter()
            .map(|a| {
                a.id.0.capacity()
                    + a.source.0.capacity()
                    + a.name.capacity()
                    + a.key.capacity()
                    + a.kind.capacity()
                    + a.form.capacity()
                    + a.evidence.capacity()
            })
            .sum::<usize>();
        // Reserve for the lazy ID projection in the existing memory limit, even before first search.
        let bytes = rows.capacity() * size_of::<Asset>()
            + heap
            + size_of::<Self>()
            + rows.len() * size_of::<u32>();
        Self {
            rows,
            by_id: std::sync::OnceLock::new(),
            bytes,
            scope: v.scope,
            catalog: v.catalog,
        }
    }
    /// Only resolves an already-authorized hit. It never grants visibility.
    pub(crate) fn position(&self, id: &AssetId, revision: shijing_domain::Revision) -> Result<u32> {
        if self.rows.len() > u32::MAX as usize {
            return Err(shijing_domain::Error::Blocked);
        }
        let index = self.by_id.get_or_init(|| {
            let mut positions = (0..self.rows.len() as u32).collect::<Vec<_>>();
            positions.sort_unstable_by(|a, b| {
                self.rows[*a as usize]
                    .id
                    .0
                    .cmp(&self.rows[*b as usize].id.0)
            });
            positions.into_boxed_slice()
        });
        let found = index
            .binary_search_by(|p| self.rows[*p as usize].id.0.cmp(&id.0))
            .map_err(|_| shijing_domain::Error::NotVisible)?;
        let pos = index[found];
        if self.rows[pos as usize].rev != revision {
            return Err(shijing_domain::Error::RevisionConflict);
        }
        Ok(pos)
    }
}
pub struct View {
    pub version: Version,
    pub records: std::sync::Arc<Records>,
    pub positions: Vec<u32>,
    pub unknown: usize,
    pub too_tall: usize,
    pub projection_us: u64,
    pub filter_us: u64,
}
impl View {
    pub fn materialize(self) -> Snapshot {
        let items = self
            .positions
            .iter()
            .map(|&i| self.records.rows[i as usize].clone())
            .collect();
        Snapshot {
            version: self.version,
            items,
            unknown: self.unknown,
            too_tall: self.too_tall,
            projection_us: self.projection_us,
            filter_us: self.filter_us,
        }
    }
    pub fn ranked(data: Snapshot) -> Self {
        let positions = (0..data.items.len() as u32).collect();
        Self {
            records: std::sync::Arc::new(Records::new(data.items, &data.version)),
            positions,
            version: data.version,
            unknown: data.unknown,
            too_tall: data.too_tall,
            projection_us: data.projection_us,
            filter_us: data.filter_us,
        }
    }
}
pub struct Change {
    pub seq: u64,
    pub topic: String,
    pub revision: u64,
}
pub struct Events {
    pub through: u64,
    pub reset: bool,
    pub changes: Vec<Change>,
}

pub trait CatalogRead: Send + Sync {
    fn folders(
        &self,
        source: Option<&SourceId>,
        parent: &str,
        objects: bool,
    ) -> Result<crate::folders::Level>;
    fn state(&self) -> Result<State>;
    fn current_version(&self) -> Result<Version>;
    fn view(&self, spec: &ScopeSpec) -> Result<View>;
    fn snapshot(&self, spec: &ScopeSpec) -> Result<Snapshot> {
        Ok(self.view(spec)?.materialize())
    }
    fn detail(&self, id: &AssetId) -> Result<Asset>;
    fn thumbnail(&self, id: &AssetId, rev: u64) -> Result<Vec<u8>>;
    fn changes(&self, after: u64) -> Result<Events>;
}

pub struct Source {
    pub id: SourceId,
    pub identity: Vec<u8>,
    pub boundary: Vec<u8>,
}
pub trait CatalogCommit {
    fn enroll(&self, source: &Source, assets: &[Asset]) -> Result<()>;
    fn add(&self, assets: &[Asset]) -> Result<()>;
    fn hide(&self, id: &AssetId) -> Result<()>;
    fn set_state(&self, id: &SourceId, state: SourceState) -> Result<()>;
}

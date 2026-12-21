use crate::catalog::{CatalogRead, Version, View};
use crate::rank::{self, Coverage, RankProvider};
use shijing_domain::{
    Error, Result,
    catalog::{Asset, ScopeSpec},
};
use std::{
    collections::VecDeque,
    sync::{Arc, Mutex},
};

pub struct Page {
    pub list: String,
    pub offset: usize,
    pub total: usize,
    pub version: Version,
    pub unknown: usize,
    pub too_tall: usize,
    pub projection_us: u64,
    pub filter_us: u64,
    pub items: Vec<Asset>,
    pub next: Option<String>,
    pub coverage: Coverage,
    pub index: Option<u64>,
    pub trace: Option<Arc<crate::screen::Trace>>,
    reference: Option<shijing_domain::binding::Digest>,
    pack_scoped: bool,
}
pub enum Position {
    Cursor(String),
    Start(usize),
}

struct List {
    id: String,
    data: View,
    limit: usize,
    touched: u64,
    coverage: Coverage,
    index: Option<u64>,
    trace: Option<Arc<crate::screen::Trace>>,
    reference: Option<shijing_domain::binding::Digest>,
    pack_scoped: bool,
}
impl List {
    fn page(&self, start: usize) -> Page {
        let total = self.data.positions.len();
        let end = start.saturating_add(self.limit).min(total);
        Page {
            list: self.id.clone(),
            offset: start,
            total,
            version: self.data.version.clone(),
            unknown: self.data.unknown,
            too_tall: self.data.too_tall,
            projection_us: self.data.projection_us,
            filter_us: self.data.filter_us,
            items: self.data.positions[start.min(total)..end]
                .iter()
                .map(|&n| self.data.records.rows[n as usize].clone())
                .collect(),
            coverage: self.coverage,
            index: self.index,
            trace: self.trace.clone(),
            reference: self.reference,
            pack_scoped: self.pack_scoped,
            next: (end < total).then(|| format!("{}-{end}", self.id)),
        }
    }
}
#[derive(Default)]
struct Pool {
    serial: u64,
    lists: VecDeque<List>,
}

impl Pool {
    fn bytes_with(&self, extra: &View) -> usize {
        let mut counted = std::collections::HashSet::new();
        self.lists
            .iter()
            .map(|l| &l.data)
            .chain(std::iter::once(extra))
            .map(|v| {
                let storage = if counted.insert(Arc::as_ptr(&v.records)) {
                    v.records.bytes
                } else {
                    0
                };
                storage + v.positions.capacity() * size_of::<u32>() + size_of::<List>()
            })
            .sum()
    }
}

pub struct Browse {
    pub active: Option<Arc<dyn RankProvider>>,
    catalog: Arc<dyn CatalogRead>,
    instance: String,
    pool: Mutex<Pool>,
}
const MAX_BYTES: usize = 64 * 1024 * 1024;
impl Browse {
    pub fn new(catalog: Arc<dyn CatalogRead>, instance: String) -> Self {
        Self {
            catalog,
            instance,
            active: None,
            pool: Mutex::new(Pool::default()),
        }
    }
    pub fn open(&self, spec: &ScopeSpec, limit: usize, now: u64) -> Result<Page> {
        if !(1..=120).contains(&limit) {
            return Err(Error::InvalidInput);
        }
        let data = self.catalog.view(spec)?;
        self.freeze(
            data,
            limit,
            now,
            Coverage::NameOnly,
            None,
            (None, None, spec.packs.is_some()),
        )
    }

    pub fn semantic(
        &self,
        spec: &ScopeSpec,
        limit: usize,
        id: &str,
        provider: &dyn RankProvider,
        clock: impl Fn() -> u64,
        cancelled: impl Fn() -> bool,
    ) -> Result<Page> {
        if !(1..=120).contains(&limit) || !spec.description {
            return Err(Error::InvalidInput);
        }
        let grant = spec
            .reference
            .map(|t| provider.grant(t, &self.instance, clock()))
            .transpose()?;
        let query = crate::semantic::Query {
            id,
            instance: &self.instance,
            filter: spec,
            image: grant.as_deref(),
            now: &clock,
            cancelled: &cancelled,
        };
        let (data, coverage, index, trace) =
            crate::semantic::discover_with_trace(self.catalog.as_ref(), provider, &query)?;
        if cancelled() {
            return Err(Error::ListExpired);
        }
        self.freeze(
            data,
            limit,
            clock() / 1000,
            coverage,
            index,
            (trace, spec.reference, spec.packs.is_some()),
        )
    }
    pub fn ranked(
        &self,
        spec: &ScopeSpec,
        limit: usize,
        query: &str,
        provider: &dyn RankProvider,
        clock: impl Fn() -> u64,
    ) -> Result<Page> {
        if !(1..=120).contains(&limit) {
            return Err(Error::InvalidInput);
        }
        let mut data = self.catalog.snapshot(spec)?;
        let r = rank::Request {
            query,
            scope: data.version.scope,
            index: 1,
            reference: None,
            limit: 512,
            deadline: clock() + 500,
            candidates: data.items.iter().take(512).map(|a| a.id.clone()).collect(),
        };
        let coverage = if spec.unknown_exclusion {
            Coverage::UnknownExclusion
        } else {
            rank::refine(&mut data.items, &r, provider, &clock, || false)
        };
        self.freeze(
            View::ranked(data),
            limit,
            clock() / 1000,
            coverage,
            matches!(coverage, Coverage::Partial | Coverage::Fixture).then_some(1),
            (None, None, spec.packs.is_some()),
        )
    }
    fn freeze(
        &self,
        data: View,
        limit: usize,
        now: u64,
        coverage: Coverage,
        index: Option<u64>,
        (trace, reference, pack_scoped): (
            Option<crate::screen::Trace>,
            Option<shijing_domain::binding::Digest>,
            bool,
        ),
    ) -> Result<Page> {
        if data.records.bytes + data.positions.capacity() * size_of::<u32>() > MAX_BYTES {
            return Err(Error::Busy);
        }
        let mut pool = self.pool.lock().map_err(|_| Error::Busy)?;
        while pool.lists.len() >= 32 || pool.bytes_with(&data) > MAX_BYTES {
            pool.lists.pop_front().ok_or(Error::Busy)?;
        }
        pool.serial += 1;
        let list = List {
            id: format!("{}-{}", self.instance, pool.serial),
            limit,
            data,
            coverage,
            index,
            trace: trace.map(Arc::new),
            reference,
            pack_scoped,
            touched: now,
        };
        let page = list.page(0);
        pool.lists.push_back(list);
        drop(pool);
        self.check(page, now)
    }
    fn check(&self, page: Page, now: u64) -> Result<Page> {
        self.validate(
            &page.version,
            page.index,
            page.reference,
            page.pack_scoped,
            now,
        )?;
        Ok(page)
    }
    fn validate(
        &self,
        version: &Version,
        index: Option<u64>,
        reference: Option<shijing_domain::binding::Digest>,
        pack_scoped: bool,
        now: u64,
    ) -> Result<()> {
        if let Some(t) = reference {
            self.active
                .as_ref()
                .ok_or(Error::ListExpired)?
                .grant(t, &self.instance, now.saturating_mul(1000))
                .map_err(|_| Error::ListExpired)?;
        }
        let current = self.catalog.current_version()?;
        if current.scope != version.scope {
            return Err(Error::ScopeChanged);
        }
        if pack_scoped && version.catalog != current.catalog {
            return Err(Error::ListExpired);
        }
        if index.is_some()
            && (version.catalog != current.catalog
                || self
                    .active
                    .as_ref()
                    .is_some_and(|p| p.channel().map(|v| v.index) != index))
        {
            return Err(Error::ListExpired);
        }
        Ok(())
    }
    pub fn locate(&self, list_id: &str, asset_id: &str, now: u64) -> Result<Option<usize>> {
        let pool = self.pool.lock().map_err(|_| Error::Busy)?;
        let list = pool
            .lists
            .iter()
            .find(|l| l.id == list_id && now.saturating_sub(l.touched) < 300)
            .ok_or(Error::ListExpired)?;
        let version = list.data.version.clone();
        let index = list.index;
        let reference = list.reference;
        let pack_scoped = list.pack_scoped;
        let position = list
            .data
            .positions
            .iter()
            .position(|&n| list.data.records.rows[n as usize].id.0 == asset_id);
        drop(pool);
        self.validate(&version, index, reference, pack_scoped, now)?;
        Ok(position)
    }
    pub fn page(&self, id: &str, position: Position, now: u64) -> Result<Page> {
        let mut pool = self.pool.lock().map_err(|_| Error::Busy)?;
        pool.lists.retain(|l| now.saturating_sub(l.touched) < 300);
        let idx = pool
            .lists
            .iter()
            .position(|l| l.id == id)
            .ok_or(Error::ListExpired)?;
        let list = &pool.lists[idx];
        let start = match position {
            Position::Start(s) => s,
            Position::Cursor(c) => {
                let s = c
                    .strip_prefix(&format!("{id}-"))
                    .and_then(|v| v.parse::<usize>().ok())
                    .ok_or(Error::InvalidInput)?;
                if s == 0 || s >= list.data.positions.len() {
                    return Err(Error::InvalidInput);
                }
                s
            }
        };
        if !start.is_multiple_of(list.limit) {
            return Err(Error::InvalidInput);
        }
        let page = list.page(start);
        let mut list = pool.lists.remove(idx).ok_or(Error::ListExpired)?;
        list.touched = now;
        pool.lists.push_back(list);
        drop(pool);
        self.check(page, now)
    }
}

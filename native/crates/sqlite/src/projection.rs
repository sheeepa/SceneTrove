//! A bounded immutable projection, valid only at the same catalog and scope revisions.
use super::*;
use std::sync::Arc;

#[derive(Default)]
pub(super) struct Cache(Mutex<Option<Arc<Records>>>);
const CAP: usize = 64 * 1024 * 1024;
impl Cache {
    pub fn invalidate(&self) {
        if let Ok(mut entry) = self.0.lock() {
            *entry = None
        }
    }
    fn load(&self, tx: &Transaction, v: &Version) -> Result<Arc<Records>> {
        let mut current = self.0.lock().map_err(|_| Error::Storage)?;
        if let Some(p) = current.as_ref()
            && p.scope == v.scope
            && p.catalog == v.catalog
        {
            return Ok(p.clone());
        }
        let mut stmt = tx
            .prepare("SELECT * FROM readable ORDER BY name,id")
            .map_err(db)?;
        let rows = stmt
            .query_map([], asset)
            .map_err(db)?
            .collect::<rusqlite::Result<Vec<_>>>()
            .map_err(db)?;
        let projection = Arc::new(Records::new(rows, v));
        let size = projection.bytes;
        if size <= CAP {
            *current = Some(projection.clone())
        }
        Ok(projection)
    }
    pub fn select(&self, tx: &Transaction, spec: &ScopeSpec) -> Result<View> {
        let started = std::time::Instant::now();
        let version = version(tx)?;
        let projection = self.load(tx, &version)?;
        let projection_us = started.elapsed().as_micros() as u64;
        let filtering = std::time::Instant::now();
        let mut found = View {
            version,
            positions: vec![],
            records: projection.clone(),
            unknown: 0,
            too_tall: 0,
            projection_us,
            filter_us: 0,
        };
        let members = super::packs::members(tx, spec)?;
        for (n, a) in projection.rows.iter().enumerate() {
            if members.as_ref().is_some_and(|ids| !ids.contains(&a.id.0)) {
                continue;
            }
            match spec.visibility(a, SourceState::Active, true, false) {
                Visibility::Included => found
                    .positions
                    .push(u32::try_from(n).map_err(|_| Error::Blocked)?),
                Visibility::Unknown => found.unknown += 1,
                Visibility::TooTall => found.too_tall += 1,
                Visibility::Excluded => (),
            }
        }
        found.filter_us = filtering.elapsed().as_micros() as u64;
        Ok(found)
    }
}

#![forbid(unsafe_code)]
use rusqlite::{Connection, OptionalExtension, Transaction, TransactionBehavior, params};
use shijing_application::{AssetRevision, catalog::*};
use shijing_domain::{AssetId, Error, Result, Revision, SourceId, catalog::*};
use std::{path::Path, sync::Mutex, time::Duration};

mod albums;
mod exchange;
mod extensions;
mod generations;
mod index_facts;
mod memberships;
mod pack_edits;
mod projection;
mod provenance;
mod recipes;
mod relations;
mod units;
pub mod vectors;
mod wal;
mod workshop;
pub struct Database {
    cache: projection::Cache,
    writer: Mutex<Connection>,
    readers: Vec<Mutex<Connection>>,
}

fn db(e: rusqlite::Error) -> Error {
    match e.sqlite_error_code() {
        Some(rusqlite::ErrorCode::ConstraintViolation) => Error::RevisionConflict,
        Some(rusqlite::ErrorCode::DatabaseBusy | rusqlite::ErrorCode::DatabaseLocked) => {
            Error::Busy
        }
        _ => Error::Storage,
    }
}
const STEPS: &[&str] = &[
    include_str!("../migrations/001_catalog.sql"),
    include_str!("../migrations/002_media.sql"),
    include_str!("../migrations/003_jobs.sql"),
    include_str!("../migrations/004_variants.sql"),
    include_str!("../migrations/005_selection.sql"),
    include_str!("../migrations/006_shadow.sql"),
    include_str!("../migrations/007_runs.sql"),
    include_str!("../migrations/008_links.sql"),
    include_str!("../migrations/009_discovery.sql"),
    include_str!("../migrations/010_folders.sql"),
    include_str!("../migrations/011_derivations.sql"),
    include_str!("../migrations/012_connections.sql"),
    include_str!("../migrations/013_packages.sql"),
    include_str!("../migrations/014_objects.sql"),
    include_str!("../migrations/015_covers.sql"),
    include_str!("../migrations/016_index_head.sql"),
    include_str!("../migrations/017_project_file.sql"),
    include_str!("../migrations/018_albums.sql"),
    include_str!("../migrations/019_pack_rules.sql"),
    include_str!("../migrations/020_representations.sql"),
    include_str!("../migrations/021_units.sql"),
    include_str!("../migrations/022_provenance.sql"),
    include_str!("../migrations/023_relations.sql"),
    include_str!("../migrations/024_validators.sql"),
    include_str!("../migrations/025_recipes.sql"),
    include_str!("../migrations/026_workshop.sql"),
];

fn configure(cx: &Connection) -> Result<()> {
    cx.busy_timeout(Duration::from_millis(150)).map_err(db)?;
    cx.execute_batch("PRAGMA foreign_keys=ON; PRAGMA trusted_schema=OFF;")
        .map_err(db)
}

// Historical Windows worktrees could have one CR before the final LF.
// Never trim SQL whitespace, normalize embedded literals or rewrite the original receipt.
fn migration_body(script: &str) -> &str {
    script
        .strip_suffix("\r\n")
        .or_else(|| script.strip_suffix('\n'))
        .unwrap_or(script)
}
fn migrate(cx: &mut Connection, profile: &str, steps: &[&str]) -> Result<()> {
    let tx = cx
        .transaction_with_behavior(TransactionBehavior::Immediate)
        .map_err(db)?;
    let version: usize = tx
        .query_row("PRAGMA user_version", [], |r| r.get(0))
        .map_err(db)?;
    if version > steps.len() {
        return Err(Error::Blocked);
    }
    if version == 0
        && tx
            .query_row(
                "SELECT EXISTS(SELECT 1 FROM sqlite_master WHERE name NOT LIKE 'sqlite_%')",
                [],
                |r| r.get::<_, bool>(0),
            )
            .map_err(db)?
    {
        return Err(Error::Blocked);
    }
    for (i, script) in steps.iter().enumerate() {
        if i < version {
            let original: String = tx
                .query_row(
                    "SELECT script FROM migrations WHERE version=?",
                    [i + 1],
                    |r| r.get(0),
                )
                .map_err(db)?;
            if original != *script
                && !(original.ends_with('\n')
                    && script.ends_with('\n')
                    && migration_body(&original) == migration_body(script))
            {
                return Err(Error::Blocked);
            }
            continue;
        }
        tx.execute_batch(script).map_err(db)?;
        if i == 0 {
            tx.execute("INSERT INTO profile VALUES(1,?,0,0)", [profile])
                .map_err(db)?;
        }
        tx.execute("INSERT INTO migrations VALUES(?,?)", params![i + 1, script])
            .map_err(db)?;
        tx.pragma_update(None, "user_version", i + 1).map_err(db)?;
    }
    if !tx
        .query_row(
            "SELECT profile_id=? FROM profile WHERE singleton=1",
            [profile],
            |r| r.get::<_, bool>(0),
        )
        .map_err(db)?
    {
        return Err(Error::Blocked);
    }
    if version < 18 && steps.len() >= 19 {
        albums::adopt(&tx)?;
    }
    tx.commit().map_err(db)
}

impl Database {
    pub fn open(path: &Path, profile: &str) -> Result<Self> {
        let mut cx = Connection::open(path).map_err(db)?;
        configure(&cx)?;
        migrate(&mut cx, profile, STEPS)?;
        cx.execute_batch("PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL;")
            .map_err(db)?;
        let mut readers = Vec::new();
        for _ in 0..3 {
            let r = Connection::open_with_flags(path, rusqlite::OpenFlags::SQLITE_OPEN_READ_ONLY)
                .map_err(db)?;
            configure(&r)?;
            readers.push(Mutex::new(r));
        }
        Ok(Self {
            cache: projection::Cache::default(),
            writer: Mutex::new(cx),
            readers,
        })
    }
    fn read<T>(&self, action: impl FnOnce(&Transaction) -> Result<T>) -> Result<T> {
        self.with_reader(false, action)
    }
    fn with_reader<T>(
        &self,
        media: bool,
        action: impl FnOnce(&Transaction) -> Result<T>,
    ) -> Result<T> {
        // Bound contention on synchronous workers. Image requests cannot consume the interactive slot.
        let pool = &self.readers[usize::from(media)..];
        let start = std::time::Instant::now();
        let mut cx = loop {
            if let Some(cx) = pool.iter().find_map(|r| r.try_lock().ok()) {
                break cx;
            }
            if start.elapsed() >= Duration::from_millis(100) {
                return Err(Error::Busy);
            }
            std::thread::sleep(Duration::from_millis(1));
        };
        let tx = cx.transaction().map_err(db)?;
        let result = action(&tx)?;
        tx.commit().map_err(db)?;
        Ok(result)
    }
    fn write<T>(&self, action: impl FnOnce(&Transaction) -> Result<T>) -> Result<T> {
        let mut cx = self.writer.lock().map_err(|_| Error::Storage)?;
        let tx = cx
            .transaction_with_behavior(TransactionBehavior::Immediate)
            .map_err(db)?;
        let result = action(&tx)?;
        tx.commit().map_err(db)?;
        self.cache.invalidate();
        Ok(result)
    }
}

fn version(tx: &Connection) -> Result<Version> {
    tx.query_row("SELECT scope_epoch,catalog_rev,coalesce((SELECT max(seq) FROM changes),0) FROM profile WHERE singleton=1", [], |r|Ok(Version{scope:r.get(0)?,catalog:r.get(1)?,sequence:r.get(2)?})).map_err(db)
}

fn changed(tx: &Connection, scope: bool) -> Result<()> {
    tx.execute(
        "UPDATE profile SET catalog_rev=catalog_rev+1,scope_epoch=scope_epoch+?",
        [scope],
    )
    .map_err(db)?;
    tx.execute("INSERT INTO changes(topic,entity_id,revision,scope_epoch) SELECT ?,'',catalog_rev,scope_epoch FROM profile",[if scope{"scope"}else{"catalog"}]).map_err(db)?;
    Ok(())
}
fn insert(tx: &Connection, assets: &[Asset]) -> Result<()> {
    let mut stmt=tx.prepare("INSERT INTO assets(id,source_id,object_key,name,kind,form,components,height_mm,evidence,revision,state) VALUES(?,?,?,?,?,?,?,?,?,?,'available')").map_err(db)?;
    for a in assets {
        if a.id.0.is_empty() || a.key.is_empty() || a.evidence.is_empty() {
            return Err(Error::InvalidInput);
        }
        stmt.execute(params![
            a.id.0,
            a.source.0,
            a.key,
            a.name,
            a.kind,
            a.form,
            a.components,
            a.height_mm,
            a.evidence,
            a.rev.0
        ])
        .map_err(db)?;
    }
    Ok(())
}
impl CatalogCommit for Database {
    fn enroll(&self, s: &Source, assets: &[Asset]) -> Result<()> {
        if s.id.0.is_empty()
            || s.identity.is_empty()
            || s.boundary.is_empty()
            || assets.iter().any(|a| a.source != s.id)
        {
            return Err(Error::InvalidInput);
        }
        self.write(|tx| {
            tx.execute(
                "INSERT INTO sources VALUES(?,?,?,'active',1)",
                params![s.id.0, s.boundary, s.identity],
            )
            .map_err(db)?;
            insert(tx, assets)?;
            changed(tx, true)
        })
    }
    fn add(&self, assets: &[Asset]) -> Result<()> {
        self.write(|tx| {
            for a in assets {
                if !tx
                    .query_row(
                        "SELECT EXISTS(SELECT 1 FROM sources WHERE id=? AND state='active')",
                        [&a.source.0],
                        |r| r.get::<_, bool>(0),
                    )
                    .map_err(db)?
                {
                    return Err(Error::NotVisible);
                }
            }
            insert(tx, assets)?;
            changed(tx, false)
        })
    }
    fn hide(&self, id: &AssetId) -> Result<()> {
        self.write(|tx| {
            if tx
                .execute(
                    "UPDATE assets SET hidden=1 WHERE id=? AND id IN (SELECT id FROM readable)",
                    [&id.0],
                )
                .map_err(db)?
                == 0
            {
                return Err(Error::NotVisible);
            }
            changed(tx, true)
        })
    }
    fn set_state(&self, id: &SourceId, state: SourceState) -> Result<()> {
        let value = match state {
            SourceState::Active => "active",
            SourceState::Disabled => "disabled",
            SourceState::Offline => "offline",
            SourceState::Review => "review",
        };
        self.write(|tx| {
            if tx
                .execute(
                    "UPDATE sources SET state=?1,revision=revision+1 WHERE id=?2 AND state!=?1",
                    params![value, id.0],
                )
                .map_err(db)?
                == 0
            {
                return Err(Error::RevisionConflict);
            }
            changed(tx, true)
        })
    }
}

fn asset(row: &rusqlite::Row) -> rusqlite::Result<Asset> {
    Ok(Asset {
        id: AssetId(row.get("id")?),
        source: SourceId(row.get("source_id")?),
        key: row.get("object_key")?,
        name: row.get("name")?,
        kind: row.get("kind")?,
        form: row.get("form")?,
        components: row.get("components")?,
        variant: row.get("variant")?,
        height_mm: row.get("height_mm")?,
        evidence: row.get("evidence")?,
        rev: Revision(row.get("revision")?),
    })
}

fn detail(tx: &Connection, id: &AssetId) -> Result<Asset> {
    tx.query_row("SELECT * FROM readable WHERE id=?", [&id.0], asset)
        .optional()
        .map_err(db)?
        .ok_or(Error::NotVisible)
}
impl AssetRevision for Database {
    fn current(&self, id: &AssetId) -> Result<Revision> {
        Ok(self.detail(id)?.rev)
    }
}
impl CatalogRead for Database {
    fn folders(
        &self,
        source: Option<&SourceId>,
        parent: &str,
        objects: bool,
    ) -> Result<shijing_application::folders::Level> {
        self.level(source, parent, objects)
    }
    fn state(&self) -> Result<State> {
        self.read(|tx| {
            let version = version(tx)?;
            tx.query_row(
                "SELECT (SELECT count(*) FROM sources WHERE state='active'),count(*) FROM readable",
                [],
                |r| {
                    Ok(State {
                        version,
                        source_count: r.get(0)?,
                        visible_count: r.get(1)?,
                    })
                },
            )
            .map_err(db)
        })
    }
    fn detail(&self, id: &AssetId) -> Result<Asset> {
        self.read(|tx| detail(tx, id))
    }
    fn current_version(&self) -> Result<Version> {
        self.read(|tx| version(tx))
    }
    fn view(&self, spec: &ScopeSpec) -> Result<View> {
        self.read(|tx| self.cache.select(tx, spec))
    }
    fn thumbnail(&self, id: &AssetId, rev: u64) -> Result<Vec<u8>> {
        self.with_reader(true,|tx|tx.query_row("SELECT m.png FROM media m JOIN readable a ON m.asset_id=a.id AND m.revision=a.revision AND m.evidence=a.evidence WHERE a.id=?1 AND a.revision=?2 UNION ALL SELECT v.png FROM thumbnails t JOIN variants v ON v.id=t.variant_id JOIN readable a ON t.asset_id=a.id AND t.revision=a.revision AND t.evidence=a.evidence WHERE a.id=?1 AND a.revision=?2 LIMIT 1",params![&id.0,rev],|r|r.get(0)).optional().map_err(db)?.ok_or(Error::NotVisible))
    }
    fn changes(&self, after: u64) -> Result<Events> {
        self.read(|tx| {
            let top = version(tx)?.sequence;
            let reset = after > top || top - after > 1024;
            let mut events = Events {
                through: top,
                reset,
                changes: vec![],
            };
            if !reset {
                let mut stmt = tx
                    .prepare(
                        "SELECT seq,topic,revision FROM changes WHERE seq>? ORDER BY seq LIMIT 128",
                    )
                    .map_err(db)?;
                events.changes = stmt
                    .query_map([after], |r| {
                        Ok(Change {
                            seq: r.get(0)?,
                            topic: r.get(1)?,
                            revision: r.get(2)?,
                        })
                    })
                    .map_err(db)?
                    .collect::<rusqlite::Result<_>>()
                    .map_err(db)?;
                if let Some(last) = events.changes.last() {
                    events.through = last.seq;
                }
            }
            Ok(events)
        })
    }
}

#[cfg(test)]
mod tests;

impl Database {
    pub fn save_thumbnail(&self, a: &Asset, png: &[u8], origin: &str) -> Result<()> {
        self.write(|tx|{
            if detail(tx,&a.id)?!=*a{return Err(Error::RevisionConflict)}
            tx.execute("INSERT INTO media VALUES(?,?,?,?,?,1) ON CONFLICT(asset_id) DO UPDATE SET revision=excluded.revision,evidence=excluded.evidence,png=excluded.png,origin=excluded.origin WHERE media.origin!='pinned' OR excluded.origin='pinned'",params![a.id.0,a.rev.0,a.evidence,png,origin]).map_err(db)?;
            Ok(())
        })
    }
}
pub mod work;

impl Database {
    pub fn cache_variants(&self, images: &[Vec<u8>], items: &[Asset]) -> Result<()> {
        if images.is_empty() {
            return Err(Error::InvalidInput);
        }
        self.write(|tx| {
            for (i, png) in images.iter().enumerate() {
                tx.execute("INSERT INTO variants VALUES(?,?)", params![i, png])
                    .map_err(db)?;
            }
            let mut insert = tx
                .prepare("INSERT INTO thumbnails VALUES(?,?,?,?)")
                .map_err(db)?;
            for (i, a) in items.iter().enumerate() {
                insert
                    .execute(params![a.id.0, a.rev.0, a.evidence, i % images.len()])
                    .map_err(db)?;
            }
            Ok(())
        })
    }
}
mod care;
mod evidence;
mod folders;
mod health;
pub mod history;
mod links;
pub mod maintenance;
mod packages;
mod packs;
pub mod selection;

pub mod discovery;

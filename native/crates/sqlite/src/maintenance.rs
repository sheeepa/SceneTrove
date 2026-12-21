use super::*;
use rusqlite::{OpenFlags, backup::Backup};
use shijing_application::maintenance::{BackupStore, Manifest, Report, ShadowStore};
use std::fs::File;

fn integrity(cx: &Connection) -> Result<()> {
    let check: String = cx
        .query_row("PRAGMA integrity_check", [], |r| r.get(0))
        .map_err(db)?;
    if check != "ok"
        || cx
            .prepare("PRAGMA foreign_key_check")
            .map_err(db)?
            .exists([])
            .map_err(db)?
    {
        return Err(Error::Blocked);
    }
    Ok(())
}
fn readonly(p: &Path) -> Result<Connection> {
    let cx = Connection::open_with_flags(p, OpenFlags::SQLITE_OPEN_READ_ONLY).map_err(db)?;
    configure(&cx)?;
    integrity(&cx)?;
    Ok(cx)
}
pub struct FreshCopy {
    output: Connection,
}
impl FreshCopy {
    pub fn create(path: &Path) -> Result<Self> {
        File::create_new(path).map_err(|_| Error::Blocked)?;
        let output =
            Connection::open_with_flags(path, OpenFlags::SQLITE_OPEN_READ_WRITE).map_err(db)?;
        configure(&output)?;
        Ok(Self { output })
    }
    pub fn freeze_legacy(&mut self, path: &Path) -> Result<()> {
        let source = readonly(path)?;
        copy(&source, &mut self.output)
    }
    pub fn restore(&mut self, path: &Path, profile: &str) -> Result<()> {
        self.restore_with_progress(path, profile, |_| {})
    }
    pub fn restore_with_progress(
        &mut self,
        path: &Path,
        profile: &str,
        mut progress: impl FnMut(i32),
    ) -> Result<()> {
        let source = readonly(path)?;
        if source
            .query_row("SELECT profile_id FROM profile", [], |r| {
                r.get::<_, String>(0)
            })
            .map_err(db)?
            != profile
            || source
                .query_row("PRAGMA user_version", [], |r| r.get::<_, usize>(0))
                .map_err(db)?
                != STEPS.len()
        {
            return Err(Error::Blocked);
        }
        if self
            .output
            .query_row("PRAGMA page_count", [], |r| r.get::<_, u32>(0))
            .map_err(db)?
            != 0
        {
            return Err(Error::Blocked);
        }
        let task = Backup::new(&source, &mut self.output).map_err(db)?;
        loop {
            match task.step(4).map_err(db)? {
                rusqlite::backup::StepResult::Done => break,
                rusqlite::backup::StepResult::More => progress(task.progress().remaining),
                _ => return Err(Error::Busy),
            }
        }
        drop(task);
        integrity(&self.output)
    }
}
fn copy(source: &Connection, target: &mut Connection) -> Result<()> {
    if target
        .query_row("PRAGMA page_count", [], |r| r.get::<_, usize>(0))
        .map_err(db)?
        != 0
    {
        return Err(Error::Blocked);
    }
    Backup::new(source, target)
        .map_err(db)?
        .run_to_completion(128, Duration::from_millis(1), None)
        .map_err(db)?;
    integrity(target)
}
impl BackupStore for Database {
    type Output = FreshCopy;
    fn snapshot(&self, out: &mut FreshCopy) -> Result<()> {
        let cx = self
            .readers
            .last()
            .ok_or(Error::Storage)?
            .lock()
            .map_err(|_| Error::Storage)?;
        copy(&cx, &mut out.output)
    }
}

pub struct Shadow<'a> {
    pub target: &'a Database,
    pub main: &'a Path,
    pub labels: &'a Path,
    pub covers: &'a Path,
    pub digest: fn(&[u8]) -> Result<[u8; 32]>,
}
impl Shadow<'_> {
    fn paths(&self) -> [&Path; 3] {
        [self.main, self.labels, self.covers]
    }
    fn fingerprint(&self) -> Result<[u8; 32]> {
        let mut combined = vec![];
        for p in self.paths() {
            if p.metadata().map_err(|_| Error::Blocked)?.len() > 64 * 1024 * 1024 {
                return Err(Error::Blocked);
            }
            combined.extend((self.digest)(
                &std::fs::read(p).map_err(|_| Error::Storage)?,
            )?);
        }
        (self.digest)(&combined)
    }
}
fn report(tx: &Connection) -> Result<Report> {
    tx.query_row("SELECT (SELECT count(*) FROM id_map),(SELECT count(*) FROM readable),(SELECT count(*) FROM shadow_issues WHERE kind='entry')",[],
        |r|Ok(Report{assets:r.get(0)?,visible:r.get(1)?,unresolved:r.get(2)?,receipts_verified:false})).map_err(db)
}

impl ShadowStore for Shadow<'_> {
    fn manifest(&self) -> Result<Manifest> {
        let actual = self.paths().iter().filter(|p| p.is_file()).count();
        if actual != 3 {
            return Err(Error::Blocked);
        }
        let source = readonly(self.main)?;
        let pending = source
            .query_row(
                "SELECT EXISTS(SELECT 1 FROM jobs WHERE state IN ('running','leased'))",
                [],
                |r| r.get(0),
            )
            .map_err(db)?;
        let version: usize = source
            .query_row("PRAGMA user_version", [], |r| r.get(0))
            .map_err(db)?;
        let synthetic:bool=source.query_row("SELECT EXISTS(SELECT 1 FROM settings WHERE key='native_synthetic' AND value='true')",[],|r|r.get(0)).map_err(db)?;
        if version != 1 || !synthetic {
            return Err(Error::Blocked);
        }
        Ok(Manifest {
            batch: self.fingerprint()?,
            expected: 3,
            actual,
            pending,
        })
    }
    fn convert_once(&self, fingerprint: &[u8; 32]) -> Result<Report> {
        let mut cx = self.target.writer.lock().map_err(|_| Error::Storage)?;
        if cx
            .query_row(
                "SELECT EXISTS(SELECT 1 FROM shadow_run WHERE fingerprint=? AND status='complete')",
                [fingerprint],
                |r| r.get(0),
            )
            .map_err(db)?
        {
            return report(&cx);
        }
        if version(&cx)?.sequence != 0 {
            return Err(Error::Blocked);
        }
        let result = (|| {
            for (name, p) in ["old", "vision", "art"].into_iter().zip(self.paths()) {
                cx.execute_batch(&format!("ATTACH ':memory:' AS {name}"))
                    .map_err(db)?;
                let legacy = readonly(p)?;
                Backup::new_with_names(&legacy, "main", &mut cx, name)
                    .map_err(db)?
                    .run_to_completion(64, Duration::from_millis(1), None)
                    .map_err(db)?;
            }
            if self.fingerprint()? != *fingerprint {
                return Err(Error::Blocked);
            }
            let tx = cx.transaction().map_err(db)?;
            tx.execute(
                "INSERT INTO shadow_run VALUES(?,'complete',0)",
                [fingerprint],
            )
            .map_err(db)?;
            tx.execute_batch(CONVERT).map_err(db)?;
            integrity(&tx)?;
            changed(&tx, true)?;
            let state = report(&tx)?;
            tx.commit().map_err(db)?;
            Ok(state)
        })();
        for name in ["old", "vision", "art"] {
            let _ = cx.execute_batch(&format!("DETACH {name}"));
        }
        result
    }
}
const CONVERT: &str = r#"
INSERT INTO sources
 SELECT 'source-'||id,cast(folder AS blob),cast('legacy-'||id AS blob),
 CASE WHEN enabled=0 THEN 'disabled' WHEN last_error<>'' THEN 'offline' ELSE 'active' END,1 FROM old.sources;
INSERT INTO shadow_sources SELECT 'source-'||id,pack,engine,project,source_type FROM old.sources;
INSERT INTO shadow_groups SELECT key,value FROM old.settings WHERE key='asset_space_v1';
INSERT INTO assets(id,source_id,object_key,name,kind,height_mm,evidence,revision,state,hidden)
 SELECT 'asset-'||a.id,'source-'||a.source_id,a.path,a.name,
 CASE a.kind WHEN 'StaticMesh' THEN 'staticMesh' WHEN 'Blueprint' THEN 'blueprint' ELSE 'unknown' END,
 NULL,cast(coalesce(a.content_hash,a.id) AS blob),a.revision,
 CASE WHEN a.state IN('ready','no_preview') THEN 'available' ELSE 'review' END,
 EXISTS(SELECT 1 FROM old.settings x,json_each(x.value,'$.hidden') h WHERE x.key='asset_space_v1' AND
 ((json_extract(h.value,'$.kind')='asset' AND h.key=a.id) OR
 (json_extract(h.value,'$.kind')='pack' AND lower(substr(a.file_path,1,length(json_extract(h.value,'$.path'))+1))=lower(json_extract(h.value,'$.path')||'/'))))
 FROM old.assets a;
INSERT INTO id_map SELECT id,'asset-'||id,(SELECT fingerprint FROM shadow_run) FROM old.assets;
INSERT INTO shadow_assets SELECT 'asset-'||id,pack,kind,state,info FROM old.assets;
INSERT INTO favorites SELECT a.id,a.evidence FROM old.favorites f JOIN assets a ON a.id='asset-'||f.asset_id ORDER BY f.created,f.asset_id;
INSERT INTO shadow_subjects SELECT h.asset_id,h.digest,h.version,d.kind,d.form,d.component FROM old.subject_heads h LEFT JOIN old.subject_history d ON d.id=h.decision;
INSERT INTO corrections(asset_id,evidence,note) SELECT a.id,a.evidence,h.kind FROM shadow_subjects h JOIN assets a ON a.id='asset-'||h.asset_id AND a.evidence=cast(h.digest AS blob);
INSERT INTO scenes(id,title,note,revision,archived) SELECT id,name,note,revision,archived FROM old.scene_plans;
INSERT INTO shadow_entries SELECT id,asset_id,evidence FROM old.scene_entries;
INSERT INTO shadow_issues SELECT 'entry',e.id FROM old.scene_entries e LEFT JOIN id_map m ON m.legacy_id=e.asset_id WHERE m.new_id IS NULL;
INSERT INTO sources VALUES('missing',x'00',x'00','review',1);
INSERT INTO assets(id,source_id,object_key,name,kind,evidence,revision,state)
 SELECT 'lost-'||legacy_id,'missing',legacy_id,'Unavailable','unknown',x'00',1,'missing' FROM shadow_issues WHERE kind='entry';
INSERT INTO entries SELECT e.scene,coalesce(m.new_id,'lost-'||e.id),e.id,e.position,e.selected,cast(e.evidence as blob),e.note
 FROM old.scene_entries e LEFT JOIN id_map m ON m.legacy_id=e.asset_id;
INSERT INTO shadow_labels SELECT digest,model,revision,original,correction FROM vision.labels;
INSERT INTO shadow_covers SELECT pack,choice,pinned FROM art.choices;
INSERT INTO shadow_issues VALUES('receipts','unverified');
"#;

/// Never call this on a live or user-selected database. The composition root supplies a new staged copy.
pub fn upgrade_copy(
    path: &Path,
    profile: &str,
) -> Result<shijing_application::maintenance::Restored> {
    use shijing_application::maintenance::Restored;
    let wal_frames = crate::wal::verify(path)?;
    let mut cx =
        Connection::open_with_flags(path, OpenFlags::SQLITE_OPEN_READ_WRITE).map_err(db)?;
    configure(&cx)?;
    let from = cx
        .query_row("PRAGMA user_version", [], |r| r.get::<_, usize>(0))
        .map_err(db)?;
    if !(12..=STEPS.len()).contains(&from) {
        return Err(Error::Blocked);
    }
    integrity(&cx)?;
    let count = |cx: &Connection| -> Result<(u64, u64)> {
        cx.query_row(
            "SELECT (SELECT count(*) FROM assets),(SELECT count(*) FROM scenes)",
            [],
            |r| Ok((r.get(0)?, r.get(1)?)),
        )
        .map_err(db)
    };
    let (assets, scenes) = count(&cx)?;
    if cx.query_row("SELECT EXISTS(SELECT 1 FROM file_runs) OR EXISTS(SELECT 1 FROM shadow_run)
        OR EXISTS(SELECT 1 FROM jobs WHERE state='running') OR EXISTS(SELECT 1 FROM scans WHERE phase='scanning')
        OR EXISTS(SELECT 1 FROM operations WHERE actor!='desktop' OR state!='completed')
        OR (SELECT count(*) FROM migrations)<>? OR (SELECT count(*) FROM profile)<>1",[from],|r|r.get::<_,bool>(0)).map_err(db)?{
        return Err(Error::Blocked)
    }
    migrate(&mut cx, &format!("library-{profile}"), STEPS)?;
    integrity(&cx)?;
    let busy = cx
        .query_row("PRAGMA wal_checkpoint(TRUNCATE)", [], |r| {
            r.get::<_, i64>(0)
        })
        .map_err(db)?;
    if busy != 0 || count(&cx)? != (assets, scenes) {
        return Err(Error::Blocked);
    }
    cx.close().map_err(|(_, e)| db(e))?;
    Ok(Restored {
        from,
        current: STEPS.len(),
        wal_frames,
        assets,
        scenes,
    })
}

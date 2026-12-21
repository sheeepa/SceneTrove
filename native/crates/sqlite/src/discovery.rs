use super::*;
use shijing_application::{discovery::*, library::Link};

fn get(tx: &Connection, op: &str) -> Result<Option<Progress>> {
    tx.query_row(
        "SELECT source_id,revision,step,seen,updated,blocked,phase FROM scans WHERE op=?",
        [op],
        |r| {
            Ok(Progress {
                op: op.into(),
                source: SourceId(r.get(0)?),
                revision: r.get(1)?,
                step: r.get(2)?,
                seen: r.get(3)?,
                updated: r.get(4)?,
                blocked: r.get(5)?,
                phase: r.get(6)?,
            })
        },
    )
    .optional()
    .map_err(db)
}
fn owner(tx: &Connection, previous: &Progress) -> Result<()> {
    if previous.phase != "scanning"
        || get(tx, &previous.op)?.as_ref() != Some(previous)
        || !tx
            .query_row(
                "SELECT EXISTS(SELECT 1 FROM sources WHERE id=? AND state='active' AND revision=?)",
                params![previous.source.0, previous.revision],
                |r| r.get::<_, bool>(0),
            )
            .map_err(db)?
    {
        return Err(Error::RevisionConflict);
    }
    Ok(())
}
fn finish(tx: &Connection, next: &Progress) -> Result<()> {
    tx.execute(
        "UPDATE scans SET step=?,seen=?,updated=?,blocked=?,phase=? WHERE op=?",
        params![
            next.step,
            next.seen,
            next.updated,
            next.blocked,
            next.phase,
            next.op
        ],
    )
    .map_err(db)?;
    tx.execute(
        "UPDATE links SET phase=? WHERE source_id=?",
        params![next.phase, next.source.0],
    )
    .map_err(db)?;
    Ok(())
}
impl Database {
    pub fn recover_passes(&self) -> Result<()> {
        self.write(|tx| {
            tx.execute(
                "UPDATE validator_checks SET status='interrupted' WHERE status='active'",
                [],
            )
            .map_err(db)?;
            tx.execute("UPDATE scans SET phase='paused' WHERE phase='scanning'", [])
                .map_err(db)?;
            tx.execute("UPDATE links SET phase='paused' WHERE phase='scanning'", [])
                .map_err(db)?;
            Ok(())
        })
    }
}
// A directory can be both discovered and inaccessible in one pass. Its issue row is
// resolved only when a later, completed pass actually observed the directory again.
fn reconcile_unseen(tx: &Connection, src: &str, op: &str) -> Result<bool> {
    tx.execute(
        "DELETE FROM discovered WHERE source_id=?1 AND last_seen!=?2 AND asset_id IS NULL
         AND problem IN ('unsafeFolder','unreadableFolder','folderLimit','redirectOrOffline',
                         'metadata','excludedFolder','blockedByFolder','missing')
         AND EXISTS(SELECT 1 FROM folders f WHERE f.source_id=?1 AND f.last_seen=?2
                    AND f.path=discovered.object_key||'/')",
        params![src, op],
    )
    .map_err(db)?;
    // An unreadable subtree is not proof of removal. Keep the previous identity for
    // reconnection, but revoke visibility and cached evidence until a successful read.
    tx.execute(
        "WITH barriers(prefix) AS MATERIALIZED (
            SELECT object_key||'/' FROM discovered WHERE source_id=?1 AND last_seen=?2
            AND problem IN ('unsafeFolder','unreadableFolder','folderLimit',
                            'metadata','redirectOrOffline','excludedFolder'))
         UPDATE discovered SET problem=CASE WHEN EXISTS(
            SELECT 1 FROM barriers WHERE substr(discovered.object_key,1,length(prefix))=prefix)
            THEN 'blockedByFolder' ELSE 'missing' END
         WHERE source_id=?1 AND last_seen!=?2",
        params![src, op],
    )
    .map_err(db)?;
    let mut changed = false;
    for (reason, state) in [("blockedByFolder", "review"), ("missing", "missing")] {
        changed |= tx
            .execute(
                "UPDATE assets SET state=?3,revision=revision+1 WHERE source_id=?1 AND state!=?3
             AND id IN (SELECT asset_id FROM discovered WHERE source_id=?1 AND last_seen!=?2
                         AND problem=?4 AND asset_id IS NOT NULL)",
                params![src, op, state, reason],
            )
            .map_err(db)?
            > 0;
    }
    Ok(changed)
}

// Directory renames preserve decisions only with independent file and parent
// identity evidence. A partial match, copy or same-name replacement never qualifies.
fn relocate(
    tx: &Connection,
    src: &str,
    entry: &Entry,
    op: &str,
) -> Result<(Option<AssetId>, bool)> {
    use shijing_domain::pack_tree::parent;
    let Some(input) = &entry.id else {
        return Ok((None, false));
    };
    if entry.stamp.len() != 32 {
        return Ok((entry.id.clone(), false));
    }
    let alias = tx
        .query_row(
            "SELECT asset_id FROM pack_relocations WHERE source_id=? AND file_key=?",
            params![src, input.0],
            |r| r.get::<_, String>(0),
        )
        .optional()
        .map_err(db)?;
    let resolved = alias.map(AssetId).unwrap_or_else(|| input.clone());
    let old=tx.query_row("SELECT id,object_key FROM assets WHERE source_id=? AND evidence=? AND state='available'",
        params![src,entry.stamp],|r|Ok((r.get::<_,String>(0)?,r.get::<_,String>(1)?))).optional().map_err(db)?;
    let Some((id, from)) = old else {
        return Ok((Some(resolved), false));
    };
    if from == entry.key || from.rsplit('/').next() != entry.key.rsplit('/').next() {
        return Ok((Some(resolved), false));
    }
    let confirmed: bool = tx
        .query_row(
            "SELECT EXISTS(SELECT 1 FROM scan_markers a JOIN scan_markers b
        ON a.source_id=b.source_id AND a.identity=b.identity
        WHERE a.source_id=?1 AND a.path=?2 AND b.path=?3 AND a.kind='dir' AND b.kind='dir'
        AND a.last_seen!=?4 AND b.last_seen=?4 AND NOT EXISTS(SELECT 1 FROM assets
            WHERE source_id=?1 AND object_key=?5 AND state IN ('available','pending')))",
            params![src, parent(&from), parent(&entry.key), op, entry.key],
            |r| r.get(0),
        )
        .map_err(db)?;
    if !confirmed {
        return Ok((Some(resolved), false));
    }
    tx.execute(
        "DELETE FROM discovered WHERE source_id=? AND object_key=? AND asset_id=?",
        params![src, from, id],
    )
    .map_err(db)?;
    tx.execute(
        "UPDATE assets SET object_key=?,
          revision=revision+EXISTS(SELECT 1 FROM exchange e WHERE e.asset_id=assets.id AND e.revision=assets.revision) WHERE id=?",
        params![entry.key, id],
    )
    .map_err(db)?;
    tx.execute("UPDATE packages SET parser=0 WHERE asset_id=?", [&id])
        .map_err(db)?;
    tx.execute(
        "INSERT OR REPLACE INTO pack_relocations VALUES(?,?,?)",
        params![src, input.0, id],
    )
    .map_err(db)?;
    Ok((Some(AssetId(id)), true))
}

impl ScanStore for Database {
    fn limits(&self, id: &SourceId) -> Result<shijing_application::pack_edits::Limits> {
        self.read(|tx| super::pack_edits::limits(tx, &id.0))
    }
    fn progress(&self, op: &str) -> Result<Option<Progress>> {
        self.read(|tx| get(tx, op))
    }
    fn begin(&self, op: &str, source: &Link) -> Result<Progress> {
        self.begin_limited(op, source, &self.limits(&source.id)?)
    }
    fn begin_limited(
        &self,
        op: &str,
        source: &Link,
        limits: &shijing_application::pack_edits::Limits,
    ) -> Result<Progress> {
        self.write(|tx|{
            if tx.execute("UPDATE sources SET revision=revision+1 WHERE id=? AND identity=? AND revision=? AND state='active'",
                params![source.id.0,source.origin.chain,source.revision]).map_err(db)?!=1{return Err(Error::RevisionConflict)}
            tx.execute("INSERT INTO scans VALUES(?,?,?,0,0,0,0,'scanning')",params![op,source.id.0,source.revision+1]).map_err(db)?;
            // Mark only the prior records outside a focused scan as carried forward.
            // Discovery opens just the affected top-level branches. Never trust a client path.
            if !limits.branches.is_empty(){
                tx.execute_batch("CREATE TEMP TABLE IF NOT EXISTS keep_branches(k TEXT PRIMARY KEY); DELETE FROM keep_branches;").map_err(db)?;
                let mut keep=tx.prepare("INSERT OR IGNORE INTO keep_branches VALUES(?)").map_err(db)?;
                let mut paths=tx.prepare("SELECT path FROM folders WHERE source_id=? AND instr(rtrim(path,'/'),'/')=0").map_err(db)?;
                for path in paths.query_map([&source.id.0],|r|r.get::<_,String>(0)).map_err(db)?{
                    let path=path.map_err(db)?;
                    if !limits.branches.contains(&path.trim_end_matches('/').to_lowercase()){
                        keep.execute([path]).map_err(db)?;
                    }
                }
                for (table,column) in [("folders","path"),("artwork","path"),("scan_markers","path"),("discovered","object_key")] {
                    tx.execute(&format!("UPDATE {table} SET last_seen=?1 WHERE source_id=?2 AND instr({column},'/')>0 AND
                         substr({column},1,instr({column},'/')) IN (SELECT k FROM keep_branches)"),params![op,source.id.0]).map_err(db)?;
                }
            }
            for prefix in limits.held.iter().chain(&limits.excluded){
                for (table,column) in [("folders","path"),("artwork","path"),("scan_markers","path"),("discovered","object_key")] {
                    tx.execute(&format!("UPDATE {table} SET last_seen=?1 WHERE source_id=?2 AND substr({column},1,length(?3))=?3"),
                        params![op,source.id.0,prefix]).map_err(db)?;
                }
            }
            let state=get(tx,op)?.ok_or(Error::Storage)?;
            finish(tx,&state)?;
            Ok(state)
        })
    }
    fn pause(&self, old: &Progress, failed: bool) -> Result<Progress> {
        self.write(|tx| {
            owner(tx, old)?;
            let mut next = old.clone();
            next.phase = if failed { "failed" } else { "paused" }.into();
            next.step += 1;
            finish(tx, &next)?;
            if failed {
                tx.execute(
                    "UPDATE assets SET state='missing' WHERE source_id=? AND state='available'",
                    [&old.source.0],
                )
                .map_err(db)?;
                tx.execute("DELETE FROM folders WHERE source_id=?", [&old.source.0])
                    .map_err(db)?;
                tx.execute(
                    "UPDATE sources SET state='review',revision=revision+1 WHERE id=?",
                    [&old.source.0],
                )
                .map_err(db)?;
                changed(tx, true)?;
            }
            Ok(next)
        })
    }
    fn advance(&self, old: &Progress, batch: Batch) -> Result<Progress> {
        if batch.entries.len() > BATCH {
            return Err(Error::InvalidInput);
        }
        self.write(|tx|{
            owner(tx,old)?;
            let mut next=old.clone();
            next.step+=1;
            let mut withdrew=false;
            let src=&next.source.0;
            let mut cover_changed=false;
            for mark in batch.markers{
                if mark.kind=="image"{
                    cover_changed|=tx.query_row("SELECT EXISTS(SELECT 1 FROM scan_markers WHERE source_id=? AND path=? AND identity!=?)",
                        params![src,mark.path,mark.identity],|r|r.get::<_,bool>(0)).map_err(db)?;
                }
                tx.execute("INSERT INTO scan_markers VALUES(?,?,?,?,?) ON CONFLICT(source_id,path)
                   DO UPDATE SET kind=excluded.kind,identity=excluded.identity,last_seen=excluded.last_seen",
                   params![src,mark.path,mark.kind,mark.identity,old.op]).map_err(db)?;
            }
            for path in batch.artwork {
                tx.execute("INSERT INTO artwork VALUES(?,?,?) ON CONFLICT(source_id,path) DO UPDATE SET last_seen=excluded.last_seen",params![src,path,old.op]).map_err(db)?;
            }
            for path in batch.folders{
                tx.execute("INSERT INTO folders VALUES(?,?,?) ON CONFLICT(source_id,path) DO UPDATE SET last_seen=excluded.last_seen",params![src,path,old.op]).map_err(db)?;
            }
            for item in batch.entries{
                next.seen+=1;
                let (effective,moved)=relocate(tx,src,&item,&old.op)?;
                let current=effective.as_ref().map(|id|&id.0);
                withdrew|=moved;next.updated+=usize::from(moved);
                let previous=tx.query_row("SELECT asset_id FROM discovered WHERE source_id=? AND object_key=?",
                    params![src,item.key],|r|r.get::<_,Option<String>>(0)).optional().map_err(db)?.flatten();
                if previous.as_ref()!=current && let Some(id)=&previous{
                    tx.execute("UPDATE assets SET state='missing',revision=revision+1 WHERE id=? AND state!='missing'",[id]).map_err(db)?;
                    withdrew=true;
                }
                if let Some(id)=current{
                    let name=item.key.rsplit('/').next().and_then(|n|n.rsplit_once('.')).map(|p|p.0).ok_or(Error::InvalidInput)?;
                    let written=tx.execute("INSERT INTO assets(id,source_id,object_key,name,kind,evidence,revision,state)
                        VALUES(?,?,?,?,'unknown',?,1,'available')
                        ON CONFLICT(id) DO UPDATE SET evidence=excluded.evidence,revision=assets.revision+1,
                        kind='unknown',form='unknown',components=NULL,height_mm=NULL,state='available'
                        WHERE assets.source_id=excluded.source_id AND assets.object_key=excluded.object_key
                        AND (assets.evidence!=excluded.evidence OR assets.state!='available')",
                        params![id,src,item.key,name,item.stamp]).map_err(db)?;
                    next.updated+=written;
                    withdrew |= written>0 && previous.is_some();
                }else{next.blocked+=1}
                tx.execute("INSERT INTO discovered VALUES(?,?,?,?,?,?,?) ON CONFLICT(source_id,object_key)
                    DO UPDATE SET asset_id=excluded.asset_id,bytes=excluded.bytes,stamp=excluded.stamp,
                    problem=excluded.problem,last_seen=excluded.last_seen",
                    params![src,item.key,current,item.size,item.stamp,item.problem,old.op]).map_err(db)?;
            }
            if batch.last{
                withdrew |= reconcile_unseen(tx,src,&old.op)?;
                tx.execute("DELETE FROM folders WHERE source_id=? AND last_seen!=?",params![src,old.op]).map_err(db)?;
                tx.execute("DELETE FROM artwork WHERE source_id=? AND last_seen!=?",params![src,old.op]).map_err(db)?;
                tx.execute("DELETE FROM scan_markers WHERE source_id=? AND last_seen!=?",params![src,old.op]).map_err(db)?;
                let invalidated=super::exchange::invalidate(tx,src)?;
                next.updated+=invalidated;
                withdrew |= invalidated>0;
                withdrew |= super::exchange::unbound(tx,src)?>0;
                if super::albums::publish(tx,src)? {
                    changed(tx,false)?;
                }
                next.phase="complete".into();
            }
            if cover_changed || withdrew || next.updated!=old.updated{changed(tx,withdrew)?;}
            finish(tx,&next)?;
            Ok(next)
        })
    }
}

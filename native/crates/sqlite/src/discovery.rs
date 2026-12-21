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

impl ScanStore for Database {
    fn progress(&self, op: &str) -> Result<Option<Progress>> {
        self.read(|tx| get(tx, op))
    }
    fn begin(&self, op: &str, source: &Link) -> Result<Progress> {
        self.write(|tx|{
            if tx.execute("UPDATE sources SET revision=revision+1 WHERE id=? AND identity=? AND revision=? AND state='active'",
                params![source.id.0,source.origin.chain,source.revision]).map_err(db)?!=1{return Err(Error::RevisionConflict)}
            tx.execute("INSERT INTO scans VALUES(?,?,?,0,0,0,0,'scanning')",params![op,source.id.0,source.revision+1]).map_err(db)?;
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
            for path in batch.artwork {
                tx.execute("INSERT INTO artwork VALUES(?,?,?) ON CONFLICT(source_id,path) DO UPDATE SET last_seen=excluded.last_seen",params![src,path,old.op]).map_err(db)?;
            }
            for path in batch.folders{
                tx.execute("INSERT INTO folders VALUES(?,?,?) ON CONFLICT(source_id,path) DO UPDATE SET last_seen=excluded.last_seen",params![src,path,old.op]).map_err(db)?;
            }
            for item in batch.entries{
                next.seen+=1;
                let current=item.id.as_ref().map(|id|&id.0);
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
                next.phase="complete".into();
            }
            if withdrew || next.updated!=old.updated{changed(tx,withdrew)?;}
            finish(tx,&next)?;
            Ok(next)
        })
    }
}

use super::*;
use shijing_application::work::*;
use shijing_domain::work::{Action, eligible};

fn jobs(tx: &Connection) -> Result<Vec<Job>> {
    let mut s=tx.prepare("SELECT j.asset_id,j.revision,j.state,j.error,j.attempts,j.generation,
        a.source_id,a.id IS NOT NULL,j.revision=a.revision AND j.evidence=a.evidence AND j.algorithm=1,j.component
        FROM jobs j LEFT JOIN readable a ON a.id=j.asset_id ORDER BY j.rowid").map_err(db)?;
    s.query_map([], |r| {
        Ok(Job {
            id: AssetId(r.get(0)?),
            revision: r.get(1)?,
            state: r.get(2)?,
            error: r.get(3)?,
            attempts: r.get(4)?,
            generation: r.get(5)?,
            source: r.get::<_, Option<String>>(6)?.unwrap_or_default(),
            eligibility: eligible(
                r.get(7)?,
                r.get::<_, Option<bool>>(8)?.unwrap_or(false),
                r.get(9)?,
            ),
        })
    })
    .map_err(db)?
    .collect::<rusqlite::Result<_>>()
    .map_err(db)
}
fn notify(tx: &Connection, id: &AssetId) -> Result<()> {
    tx.execute("INSERT INTO changes(topic,entity_id,revision,scope_epoch) SELECT 'jobs',?,catalog_rev,scope_epoch FROM profile",[&id.0]).map_err(db)?;
    Ok(())
}
impl JobStore for Database {
    fn queue(&self, a: &Asset) -> Result<()> {
        self.write(|tx|{
            if detail(tx,&a.id)?!=*a{return Err(Error::RevisionConflict)}
            let n=tx.execute("INSERT INTO jobs(asset_id,revision,evidence,algorithm,state) VALUES(?,?,?,1,'queued')
                ON CONFLICT(asset_id) DO UPDATE SET revision=excluded.revision,evidence=excluded.evidence,algorithm=1,
                generation=generation+1,state='queued',ready=0,attempts=0,error='' WHERE jobs.revision!=excluded.revision OR jobs.evidence!=excluded.evidence OR jobs.algorithm!=1",
                params![a.id.0,a.rev.0,a.evidence]).map_err(db)?;
            if n>0 {notify(tx,&a.id)?}
            Ok(())
        })
    }
    fn jobs(&self) -> Result<Vec<Job>> {
        self.read(|tx| jobs(tx))
    }
    fn act(&self, action: Action, selected: &[Job]) -> Result<Vec<AssetId>> {
        self.write(|tx|{
            let mut updated=vec![];
            for current in jobs(tx)?{
                if !selected.contains(&current){continue}
                if let Some(next)=action.transition(&current.state,current.eligibility){
                    tx.execute("UPDATE jobs SET state=?,generation=generation+1,ready=0 WHERE asset_id=?",params![next,current.id.0]).map_err(db)?;
                    tx.execute("UPDATE attempts SET state=? WHERE asset_id=? AND generation=? AND state='running'",params![next,current.id.0,current.generation]).map_err(db)?;
                    notify(tx,&current.id)?;
                    updated.push(current.id);
                }
            }
            Ok(updated)
        })
    }
    fn claim(&self, now: u64) -> Result<Option<Lease>> {
        self.write(|tx|{
            let id:Option<String>=tx.query_row("SELECT j.asset_id FROM jobs j JOIN readable a ON j.asset_id=a.id AND j.evidence=a.evidence AND j.revision=a.revision
             WHERE j.algorithm=1 AND j.component=1 AND ((j.state='queued' AND j.ready<=?1) OR (j.state='running' AND j.until<=?1)) ORDER BY j.rowid LIMIT 1",
                [now],|r|r.get(0)).optional().map_err(db)?;
            let Some(id)=id else{return Ok(None)};
            let id=AssetId(id);
            let scope=version(tx)?.scope;
            let until=now.checked_add(30).ok_or(Error::InvalidInput)?;
            tx.execute("UPDATE attempts SET state='expired' WHERE asset_id=? AND state='running'",[&id.0]).map_err(db)?;
            let generation=tx.query_row("UPDATE jobs SET generation=generation+1,attempts=attempts+1,state='running',until=?,scope=? WHERE asset_id=? RETURNING generation",
                params![until,scope,id.0],|r|r.get(0)).map_err(db)?;
            tx.execute("INSERT INTO attempts(asset_id,generation,state) VALUES(?,?,'running')",params![id.0,generation]).map_err(db)?;
            notify(tx,&id)?;
            Ok(Some(Lease{asset:detail(tx,&id)?,generation,until,scope,algorithm:1}))
        })
    }
    fn finish(&self, l: &Lease, now: u64, result: Outcome) -> Result<()> {
        self.write(|tx|{
            let id=&l.asset.id;
            if now>=l.until || version(tx)?.scope!=l.scope || detail(tx,id)?!=l.asset{return Err(Error::RevisionConflict)}
            let tries:u32=tx.query_row("SELECT attempts FROM jobs WHERE asset_id=? AND generation=? AND scope=? AND until=? AND component=1 AND state='running' AND revision=? AND evidence=? AND algorithm=?",
                params![id.0,l.generation,l.scope,l.until,l.asset.rev.0,l.asset.evidence,l.algorithm],|r|r.get(0)).optional().map_err(db)?.ok_or(Error::RevisionConflict)?;
            let (state,error,delay)=match result{
                Outcome::Thumbnail(png)=>{
                    tx.execute("INSERT INTO media VALUES(?,?,?,?,'synthetic',1) ON CONFLICT(asset_id) DO UPDATE SET revision=excluded.revision,evidence=excluded.evidence,png=excluded.png,origin=excluded.origin WHERE media.origin!='pinned'",params![id.0,l.asset.rev.0,l.asset.evidence,png]).map_err(db)?;
                    ("succeeded","",0)
                }
                Outcome::InvalidImage=>("failed","invalidImage",0),
                Outcome::Transient if tries<=2=>("queued","read",2_u64.pow(tries)),
                Outcome::Transient=>("failed","read",0),
            };
            tx.execute("UPDATE jobs SET state=?,error=?,ready=? WHERE asset_id=?",params![state,error,now+delay,id.0]).map_err(db)?;
            tx.execute("UPDATE attempts SET state=?,error=? WHERE asset_id=? AND generation=?",params![if state=="queued"{"failed"}else{state},error,id.0,l.generation]).map_err(db)?;
            notify(tx,id)
        })
    }
}

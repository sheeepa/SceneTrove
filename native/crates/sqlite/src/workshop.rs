//! Commit the job intent before filesystem work and bind every receipt to exactly one step.
use super::*;
use shijing_application::workshop::{FileRecord, Journal, Run};
use shijing_domain::{
    outputs::{Artifact, MAX_OUTPUTS},
    production::{Context, PROCESSOR},
};

fn load(tx: &Connection, id: &str) -> Result<Option<Run>> {
    let Some(mut r)=tx.query_row("SELECT id,ticket,label,request,plan,stage,seal,phase,created,touched,step FROM workshop_runs
        WHERE id=? AND processor=?",params![id,PROCESSOR],|q|Ok(Run{id:q.get(0)?,ticket:q.get(1)?,label:q.get(2)?,
        request:q.get(3)?,plan:q.get(4)?,stage:q.get(5)?,seal:q.get(6)?,phase:q.get(7)?,created:q.get(8)?,
        touched:q.get(9)?,step:q.get(10)?,rows:vec![]})).optional().map_err(db)? else{return Ok(None)};
    let mut files=tx.prepare("SELECT role,name,original,pick,source_digest,digest,bytes,needs,note,evidence FROM workshop_artifacts
        WHERE job=? ORDER BY ordinal LIMIT 129").map_err(db)?;
    r.rows = files
        .query_map([id], |q| {
            Ok(FileRecord {
                item: Artifact {
                    role: q.get(0)?,
                    name: q.get(1)?,
                    before: q.get(2)?,
                    input: q.get(3)?,
                    source_digest: q.get(4)?,
                    digest: q.get(5)?,
                    bytes: q.get(6)?,
                    needs: q.get::<_, String>(7)?.lines().map(str::to_owned).collect(),
                    note: q.get(8)?,
                },
                evidence: q.get(9)?,
            })
        })
        .map_err(db)?
        .collect::<rusqlite::Result<_>>()
        .map_err(db)?;
    if r.rows.is_empty()
        || r.rows.len() > MAX_OUTPUTS
        || r.rows[r.done()..].iter().any(|v| v.evidence.is_some())
    {
        return Err(Error::Blocked);
    }
    Ok(Some(r))
}
fn transition(old: &str, new: &str) -> bool {
    matches!(
        (old, new),
        ("accepted", "preparing")
            | ("preparing", "preparing" | "paused" | "writing" | "prepared")
            | ("writing", "preparing" | "paused")
            | ("paused", "preparing")
            | ("prepared", "publishing" | "paused")
            | ("publishing", "complete" | "paused")
            | ("complete", "parking")
            | ("parking", "held" | "complete")
            | ("held", "restoring")
            | ("restoring", "complete" | "held")
    )
}
impl Journal for Database {
    fn runs(&self) -> Result<Vec<Run>> {
        self.read(|tx|{
            let ids=tx.prepare("SELECT id FROM workshop_runs WHERE processor=? ORDER BY touched DESC,rowid DESC LIMIT 40")
                .map_err(db)?.query_map([PROCESSOR],|r|r.get::<_,String>(0)).map_err(db)?.collect::<rusqlite::Result<Vec<_>>>().map_err(db)?;
            ids.iter().map(|id|load(tx,id)?.ok_or(Error::Storage)).collect()
        })
    }
    fn run(&self, id: &str) -> Result<Option<Run>> {
        self.read(|tx| load(tx, id))
    }
    fn reserve(&self, r: &Run, ctx: &Context) -> Result<()> {
        self.write(|tx| {
            super::recipes::verify(tx, ctx)?;
            if r.phase != "accepted"
                || r.step != 0
                || r.rows.is_empty()
                || r.rows.len() > MAX_OUTPUTS
                || r.request.len() > 128 * 1024
            {
                return Err(Error::InvalidInput);
            }
            tx.execute(
                "INSERT INTO workshop_runs VALUES(?,?,?,?,?,?,X'',X'','accepted',?,?,0)",
                params![
                    r.id, r.ticket, r.label, r.request, r.plan, PROCESSOR, r.created, r.touched
                ],
            )
            .map_err(db)?;
            let mut insert = tx
                .prepare("INSERT INTO workshop_artifacts VALUES(?,?,?,?,?,?,?,?,?,?,?,NULL)")
                .map_err(db)?;
            for (ordinal, file) in r.rows.iter().enumerate() {
                let a = &file.item;
                insert
                    .execute(params![
                        r.id,
                        ordinal,
                        a.role,
                        a.name,
                        a.before,
                        a.input,
                        a.source_digest,
                        a.digest,
                        a.bytes,
                        a.needs.join("\n"),
                        a.note
                    ])
                    .map_err(db)?;
            }
            tx.execute(
                "INSERT INTO workshop_journal VALUES(?,0,'accepted',?,NULL,NULL)",
                params![r.id, r.created],
            )
            .map_err(db)?;
            Ok(())
        })
    }
    fn advance(
        &self,
        r: &Run,
        phase: &str,
        now: u64,
        value: &[u8],
        ctx: Option<&Context>,
    ) -> Result<Run> {
        self.write(|tx|{
            if !transition(&r.phase,phase){return Err(Error::RevisionConflict)}
            if let Some(scope)=ctx{super::recipes::verify(tx,scope)?;}
            let stage=if r.phase=="accepted"{value}else{&r.stage};
            let seal=if phase=="prepared"{value}else{&r.seal};
            if stage.is_empty() || phase=="prepared" && (r.done()!=r.rows.len()||value.is_empty()){
                return Err(Error::Blocked)
            }
            let order=if phase=="writing"||r.phase=="writing"{Some(r.done())}else{None};
            if phase=="preparing" && r.phase=="writing" && (value.is_empty()||
                tx.execute("UPDATE workshop_artifacts SET evidence=? WHERE job=? AND ordinal=? AND evidence IS NULL",
                    params![value,r.id,order]).map_err(db)?!=1){return Err(Error::RevisionConflict)}
            let n=r.step+1;
            if tx.execute("UPDATE workshop_runs SET step=?,phase=?,touched=?,stage=?,seal=? WHERE id=? AND phase=? AND step=? AND plan=?",
                 params![n,phase,now,stage,seal,r.id,r.phase,r.step,r.plan]).map_err(db)?!=1{return Err(Error::RevisionConflict)}
            tx.execute("INSERT INTO workshop_journal VALUES(?,?,?,?,?,?)",params![r.id,n,phase,now,order,value]).map_err(db)?;
            load(tx,&r.id)?.ok_or(Error::Storage)
        })
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn no_unreceipted_commit_or_hidden_replay() {
        for at in [
            "accepted",
            "writing",
            "paused",
            "preparing",
            "prepared",
            "held",
        ] {
            assert!(!transition(at, "complete"))
        }
        assert!(!transition("complete", "writing"));
        assert!(transition("prepared", "publishing"));
    }
}

use super::*;
use shijing_application::{care::SourceStateStore, library::Link};
impl SourceStateStore for Database {
    fn recorded(&self, id: &SourceId, rev: u64, to: &str, op: &str) -> Result<bool> {
        self.read(|tx|{
            let row=tx.query_row("SELECT source_id=? AND expected_rev=? AND new_state=? FROM link_events WHERE op=?",
                params![id.0,rev,to,op],|r|r.get::<_,bool>(0)).optional().map_err(db)?;
            match row{None=>Ok(false),Some(true)=>Ok(true),Some(false)=>Err(Error::OperationMismatch)}
        })
    }
    fn set(&self, s: &Link, to: &str, op: &str) -> Result<()> {
        self.write(|tx|{
            if to=="active"{
                shijing_application::library::allow_reconnect(s,&super::links::sources(tx)?)?;
            }
            if tx.execute("UPDATE sources SET state=?,revision=revision+1 WHERE id=? AND revision=? AND identity=?",
                params![to,s.id.0,s.revision,s.origin.chain]).map_err(db)?!=1{return Err(Error::RevisionConflict)}
            tx.execute("INSERT INTO link_events VALUES(?,?,?,?)",params![op,s.id.0,s.revision,to]).map_err(db)?;
            tx.execute("UPDATE links SET phase=? WHERE source_id=?",params![if to=="active"{"ready"}else{"paused"},s.id.0]).map_err(db)?;
            tx.execute("UPDATE scans SET phase='paused' WHERE phase='scanning' AND source_id=?",[&s.id.0]).map_err(db)?;
            if to!="active"{
                tx.execute("UPDATE assets SET state='missing' WHERE source_id=? AND state='available'",[&s.id.0]).map_err(db)?;
                tx.execute("DELETE FROM artwork WHERE source_id=?",[&s.id.0]).map_err(db)?;
                tx.execute("DELETE FROM folders WHERE source_id=?",[&s.id.0]).map_err(db)?;
            }
            changed(tx,true)
        })
    }
}

use super::*;
use shijing_application::publish::{History, Run, State};

fn code(s: State) -> Result<&'static str> {
    match s {
        State::Accepted => Ok("accepted"),
        State::Committed => Ok("committed"),
        State::Undone => Ok("undone"),
        _ => Err(Error::InvalidInput),
    }
}
fn event(tx: &Connection, run: &Run) -> Result<()> {
    tx.execute("INSERT INTO changes(topic,entity_id,revision,scope_epoch) SELECT 'run',?,catalog_rev,scope_epoch FROM profile",[&run.id]).map_err(db)?;
    Ok(())
}
pub struct TransactionHistory(pub std::sync::Arc<Database>);
impl History for Database {
    fn lookup(&self, op: &str) -> Result<Option<Run>> {
        self.find_operation(op, "file-lab")
    }
    fn accept(&self, r: &Run) -> Result<()> {
        self.start_operation(r, "file-lab")
    }
    fn mark(&self, r: &Run, before: State, after: State) -> Result<()> {
        self.end_operation(r, before, after, "file-lab")
    }
}
impl History for TransactionHistory {
    fn lookup(&self, op: &str) -> Result<Option<Run>> {
        self.0.find_operation(op, "delivery")
    }
    fn accept(&self, r: &Run) -> Result<()> {
        self.0.start_operation(r, "delivery")
    }
    fn mark(&self, r: &Run, before: State, after: State) -> Result<()> {
        self.0.end_operation(r, before, after, "delivery")
    }
}
impl Database {
    fn find_operation(&self, op: &str, actor: &str) -> Result<Option<Run>> {
        self.read(|tx| {
            let row = tx
                .query_row(
                    "SELECT id,body_hash,state FROM file_runs WHERE op=?",
                    [op],
                    |r| Ok((r.get(0)?, r.get::<_, Vec<u8>>(1)?, r.get::<_, String>(2)?)),
                )
                .optional()
                .map_err(db)?;
            let Some((id, hash, state)) = row else {
                if tx.query_row("SELECT EXISTS(SELECT 1 FROM operations WHERE op_id=?)",[op],|r|r.get::<_,bool>(0)).map_err(db)?{return Err(Error::OperationMismatch)}
                return Ok(None)
            };
            if !tx.query_row("SELECT EXISTS(SELECT 1 FROM operations WHERE op_id=? AND actor=? AND body_hash=? AND outcome_ref=? AND state=?)",
                params![op,actor,hash,id,state],|r|r.get::<_,bool>(0)).map_err(db)?{return Err(Error::OperationMismatch)}
            Ok(Some(Run {
                id,
                op: op.into(),
                hash: hash.try_into().map_err(|_| Error::Storage)?,
                state: match state.as_str() {
                    "accepted" => State::Accepted,
                    "committed" => State::Committed,
                    "undone" => State::Undone,
                    _ => return Err(Error::Storage),
                },
            }))
        })
    }
    fn start_operation(&self, r: &Run, actor: &str) -> Result<()> {
        self.write(|tx| {
            tx.execute(
                "INSERT INTO operations VALUES(?,?,?,'accepted',?)",
                params![r.op, actor, r.hash, r.id],
            )
            .map_err(db)?;
            tx.execute(
                "INSERT INTO file_runs VALUES(?,?,?,'accepted')",
                params![r.id, r.op, r.hash],
            )
            .map_err(db)?;
            event(tx, r)
        })
    }
    fn end_operation(&self, r: &Run, before: State, after: State, actor: &str) -> Result<()> {
        self.write(|tx|{
            let old=code(before)?;let next=code(after)?;
            if tx.execute("UPDATE file_runs SET state=? WHERE id=? AND op=? AND body_hash=? AND state=?",params![next,r.id,r.op,r.hash,old]).map_err(db)?!=1||
               tx.execute("UPDATE operations SET state=? WHERE op_id=? AND actor=? AND body_hash=? AND state=?",params![next,r.op,actor,r.hash,old]).map_err(db)?!=1{
                return Err(Error::RevisionConflict)
            }
            event(tx,r)
        })
    }
}

/// The actor isolates native delivery operations from earlier controlled tests.
pub struct ImportHistory(pub std::sync::Arc<Database>);
const IMPORT: &str = "isolated-import/1";
impl History for ImportHistory {
    fn lookup(&self, op: &str) -> Result<Option<Run>> {
        self.0.find_operation(op, IMPORT)
    }
    fn accept(&self, run: &Run) -> Result<()> {
        self.0.start_operation(run, IMPORT)
    }
    fn mark(&self, run: &Run, before: State, after: State) -> Result<()> {
        self.0.end_operation(run, before, after, IMPORT)
    }
}
impl shijing_application::imports::Archive for ImportHistory {
    fn runs(&self) -> Result<Vec<Run>> {
        let ops=self.0.read(|tx|{
            tx.prepare("SELECT f.op FROM file_runs f JOIN operations o ON o.op_id=f.op WHERE o.actor=? ORDER BY f.rowid DESC LIMIT 1001")
            .map_err(db)?.query_map([IMPORT],|r|r.get::<_,String>(0)).map_err(db)?.collect::<rusqlite::Result<Vec<_>>>().map_err(db)
        })?;
        if ops.len() > 1000 {
            return Err(Error::Blocked);
        }
        ops.into_iter()
            .map(|op| self.lookup(&op)?.ok_or(Error::Storage))
            .collect()
    }
}

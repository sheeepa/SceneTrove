use super::*;
use shijing_application::extensions::Registry;
use shijing_domain::extensions::{Change as Configure, Request, Status};

fn validate(tx: &Connection, id: &str, a: &Asset, q: &Request) -> Result<()> {
    let v = version(tx)?;
    if v.catalog != q.catalog || v.scope != q.scope || detail(tx, &a.id)? != *a {
        return Err(Error::ScopeChanged);
    }
    if !tx.query_row("SELECT EXISTS(SELECT 1 FROM validators WHERE id=? AND enabled=1 AND generation=?) AND
        NOT EXISTS(SELECT 1 FROM pack_limits WHERE source_id=?3 AND substr(?4,1,length(path))=path)",
        params![id,q.generation,a.source.0,a.key],|r|r.get::<_,bool>(0)).map_err(db)?{
        return Err(Error::CapabilityDenied)
    }
    Ok(())
}
impl Registry for Database {
    fn installed(&self) -> Result<Vec<Status>> {
        self.read(|tx| {
            tx.prepare("SELECT * FROM validators ORDER BY id")
                .map_err(db)?
                .query_map([], |r| {
                    Ok(Status {
                        id: r.get(0)?,
                        publisher: r.get(1)?,
                        version: r.get(2)?,
                        document: r.get(3)?,
                        digest: r.get(4)?,
                        enabled: r.get(5)?,
                        failures: r.get(6)?,
                        generation: r.get(7)?,
                    })
                })
                .map_err(db)?
                .collect::<rusqlite::Result<_>>()
                .map_err(db)
        })
    }
    fn configure(&self, op: &str, hash: &[u8; 32], c: &Configure) -> Result<u64> {
        self.write(|tx| {
            if let Some((seq, ok)) = tx
                .query_row(
                    "SELECT seq,digest=? FROM validator_events WHERE operation=?",
                    params![hash, op],
                    |r| Ok((r.get(0)?, r.get::<_, bool>(1)?)),
                )
                .optional()
                .map_err(db)?
            {
                return if ok {
                    Ok(seq)
                } else {
                    Err(Error::OperationMismatch)
                };
            }
            let old = tx
                .query_row(
                    "SELECT generation,publisher,version FROM validators WHERE id=?",
                    [&c.id],
                    |r| {
                        Ok((
                            r.get::<_, u64>(0)?,
                            r.get::<_, String>(1)?,
                            r.get::<_, u32>(2)?,
                        ))
                    },
                )
                .optional()
                .map_err(db)?;
            if old.as_ref().map_or(0, |v| v.0) != c.expected {
                return Err(Error::RevisionConflict);
            }
            tx.execute(
                "INSERT INTO validator_events(operation,digest,id,action) VALUES(?,?,?,?)",
                params![op, hash, c.id, c.action],
            )
            .map_err(db)?;
            let n = tx.last_insert_rowid() as u64;
            match c.action.as_str() {
                "install" => {
                    let m = c.manifest.as_ref().ok_or(Error::InvalidInput)?;
                    m.validate()?;
                    if m.id != c.id
                        || old
                            .as_ref()
                            .is_some_and(|v| v.1 != m.publisher || v.2 >= m.version)
                    {
                        return Err(Error::Blocked);
                    }
                    if old.is_none()
                        && tx
                            .query_row("SELECT count(*) FROM validators", [], |r| {
                                r.get::<_, u32>(0)
                            })
                            .map_err(db)?
                            >= 32
                    {
                        return Err(Error::Blocked);
                    }
                    tx.execute(
                        "INSERT OR REPLACE INTO validators VALUES(?,?,?,?,?,0,0,?)",
                        params![m.id, m.publisher, m.version, m.data, m.digest, n],
                    )
                    .map_err(db)?;
                }
                "enable" | "disable" if old.is_some() => {
                    tx.execute(
                        "UPDATE validators SET enabled=?,failures=0,generation=? WHERE id=?",
                        params![c.action == "enable", n, c.id],
                    )
                    .map_err(db)?;
                }
                "remove" if old.is_some() => {
                    tx.execute("DELETE FROM validators WHERE id=?", [&c.id])
                        .map_err(db)?;
                }
                _ => return Err(Error::InvalidInput),
            }
            Ok(n)
        })
    }
    fn begin_check(&self, id: &str, a: &Asset, q: &Request) -> Result<()> {
        self.write(|tx| {
            validate(tx, id, a, q)?;
            tx.execute(
                "INSERT INTO validator_checks VALUES(?,?,?,'active')",
                params![q.operation, id, q.generation],
            )
            .map_err(db)?;
            Ok(())
        })
    }
    fn current_check(&self, id: &str, a: &Asset, q: &Request) -> Result<()> {
        self.read(|tx| validate(tx, id, a, q))
    }
    fn end_check(&self, id: &str, a: &Asset, q: &Request, result: Result<()>) -> Result<()> {
        self.write(|tx|{
            let scope=validate(tx,id,a,q);
            let outcome=scope.and(result);
            let state=match outcome{
                Ok(())=>"complete",Err(Error::ListExpired|Error::ScopeChanged|Error::NotVisible|Error::CapabilityDenied|Error::Busy)=>"cancelled",
                _=>"failed"
            };
            if tx.execute("UPDATE validator_checks SET status=? WHERE operation=? AND status='active'",
                params![state,q.operation]).map_err(db)?!=1{return Err(Error::RevisionConflict)}
            if state=="failed"{
                tx.execute("UPDATE validators SET failures=failures+1,enabled=(failures<2) WHERE id=? AND generation=?",
                    params![id,q.generation]).map_err(db)?;
            }else if state=="complete"{
                tx.execute("UPDATE validators SET failures=0 WHERE id=? AND generation=?",params![id,q.generation]).map_err(db)?;
            }
            Ok(scope)
        })?
    }
}

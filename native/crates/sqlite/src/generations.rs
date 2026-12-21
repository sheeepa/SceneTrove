use crate::{Database, db, version};
use rusqlite::{Transaction, params};
use shijing_application::generations::{Head, IndexStore, Pointer};
use shijing_domain::{Error, Result};

fn read(tx: &Transaction) -> Result<Head> {
    let mut stmt = tx
        .prepare(
            "SELECT epoch,seal,config,scope,catalog FROM index_history ORDER BY epoch DESC LIMIT 2",
        )
        .map_err(db)?;
    let rows = stmt
        .query_map([], |r| {
            Ok((
                r.get::<_, u64>(0)?,
                Pointer {
                    seal: r.get(1)?,
                    config: r.get(2)?,
                    scope: r.get(3)?,
                    catalog: r.get(4)?,
                },
            ))
        })
        .map_err(db)?
        .collect::<rusqlite::Result<Vec<_>>>()
        .map_err(db)?;
    let Some(&(epoch, current)) = rows.first() else {
        return Ok(Head::default());
    };
    let prior = rows.get(1).copied();
    if prior.map_or(0, |v| v.0) + 1 != epoch {
        return Err(Error::Blocked);
    }
    Ok(Head {
        epoch,
        active: Some(current),
        previous: prior.map(|v| v.1),
    })
}
impl IndexStore for Database {
    fn head(&self) -> Result<Head> {
        self.read(read)
    }
    fn announce(&self, epoch: u64) -> Result<()> {
        self.write(|tx| {
            let v = version(tx)?;
            if epoch != 0 && read(tx)?.epoch != epoch {
                return Err(Error::RevisionConflict);
            }
            tx.execute(
                "INSERT INTO changes(topic,entity_id,revision,scope_epoch) VALUES('index','',?,?)",
                params![epoch, v.scope],
            )
            .map_err(db)?;
            Ok(())
        })
    }
    fn confirm(&self, head: Head) -> Result<()> {
        self.read(|tx| {
            if read(tx)? != head {
                return Err(Error::RevisionConflict);
            }
            let p = head.active.ok_or(Error::ProviderUnavailable)?;
            let v = version(tx)?;
            if (v.catalog, v.scope) != (p.catalog, p.scope) {
                return Err(Error::ScopeChanged);
            }
            Ok(())
        })
    }
    fn exchange(&self, expected: Head, next: Pointer) -> Result<Head> {
        self.write(|tx| record(tx, expected, next))
    }
}
fn record(tx: &Transaction, expected: Head, next: Pointer) -> Result<Head> {
    if read(tx)? != expected
        || expected.active == Some(next)
        || next.seal == [0; 32]
        || next.config == 0
    {
        return Err(Error::RevisionConflict);
    }
    let v = version(tx)?;
    if (v.catalog, v.scope) != (next.catalog, next.scope) {
        return Err(Error::ScopeChanged);
    }
    let epoch = expected.epoch.checked_add(1).ok_or(Error::Blocked)?;
    tx.execute(
        "INSERT INTO index_history(epoch,seal,config,scope,catalog) VALUES(?,?,?,?,?)",
        params![epoch, next.seal, next.config, next.scope, next.catalog],
    )
    .map_err(db)?;
    tx.execute(
        "INSERT INTO changes(topic,entity_id,revision,scope_epoch) VALUES('index','',?,?)",
        params![epoch, next.scope],
    )
    .map_err(db)?;
    read(tx)
}

#[cfg(test)]
mod tests {
    use super::*;
    use shijing_application::catalog::CatalogRead;
    #[test]
    fn uncommitted_exchange_and_event_are_never_visible() {
        let arg = "SHIJING_TEST_EXIT_BEFORE_COMMIT";
        let old = Pointer {
            seal: [1; 32],
            config: 1,
            catalog: 0,
            scope: 0,
        };
        let new = Pointer {
            seal: [2; 32],
            config: 2,
            ..old
        };
        let owner = std::env::var(arg).ok().map(|v| v.parse::<u32>().unwrap());
        let path = std::env::temp_dir().join(format!(
            "power-{}.sqlite",
            owner.unwrap_or_else(std::process::id)
        ));
        let open = || Database::open(&path, "PowerTest").unwrap();
        if owner.is_some() {
            let db = open();
            let head = db.head().unwrap();
            assert_eq!(head.active, Some(old));
            let never: Result<()> = db.write(|tx| {
                let next = record(tx, head, new)?;
                assert_eq!(next.active, Some(new));
                std::process::exit(83)
            });
            panic!("unexpected result {never:?}")
        }
        assert!(!path.exists());
        let first = open().exchange(Head::default(), old).unwrap();
        let status = std::process::Command::new(std::env::current_exe().unwrap())
            .args([
                "--exact",
                "generations::tests::uncommitted_exchange_and_event_are_never_visible",
            ])
            .env(arg, std::process::id().to_string())
            .status()
            .unwrap();
        assert_eq!(status.code(), Some(83));
        for _ in 0..2 {
            let db = open();
            assert_eq!(db.head().unwrap(), first);
            assert_eq!(db.changes(0).unwrap().changes.len(), 1);
        }
        assert_eq!(open().exchange(first, new).unwrap().epoch, 2);
    }
}

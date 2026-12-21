//! Private derived data store. No extension of the selection or catalog tables.
use crate::db;
use rusqlite::{Connection, OptionalExtension, params};
use shijing_application::indexer::{CACHE_BLOCK, Cache, CachedFeature, Checkpoint, Prefix};
use shijing_domain::{Error, Result, binding::Digest};
use std::{path::Path, sync::Mutex};

pub struct Vectors {
    connection: Mutex<Connection>,
    _lease: Box<dyn Send + Sync>,
}
impl Vectors {
    pub fn open(path: &Path, profile: &str, lease: Box<dyn Send + Sync>) -> Result<Self> {
        let cx = Connection::open(path).map_err(db)?;
        cx.execute_batch("PRAGMA trusted_schema=OFF;
            PRAGMA journal_mode=WAL;
            PRAGMA synchronous=FULL;
            CREATE TABLE IF NOT EXISTS vectors(k BLOB PRIMARY KEY, digest BLOB NOT NULL,value BLOB NOT NULL) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS checkpoint(id INTEGER PRIMARY KEY CHECK(id=1), code INTEGER NOT NULL,source TEXT,completed INTEGER NOT NULL,generated INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS prefix_proof(id INTEGER PRIMARY KEY CHECK(id=1),
                head INTEGER NOT NULL,scope INTEGER NOT NULL,catalog INTEGER NOT NULL,code INTEGER NOT NULL,
                covered INTEGER NOT NULL,total INTEGER NOT NULL,seal BLOB NOT NULL CHECK(length(seal)=32));
            CREATE TABLE IF NOT EXISTS settings(id INTEGER PRIMARY KEY CHECK(id=1),owner TEXT NOT NULL,config INTEGER NOT NULL);").map_err(db)?;
        cx.execute("INSERT OR IGNORE INTO settings VALUES(1,?,0)", [profile])
            .map_err(db)?;
        if cx
            .query_row("SELECT owner FROM settings WHERE id=1", [], |r| {
                r.get::<_, String>(0)
            })
            .map_err(db)?
            != profile
        {
            return Err(Error::Blocked);
        }
        Ok(Self {
            connection: Mutex::new(cx),
            _lease: lease,
        })
    }
    fn lock(&self) -> Result<std::sync::MutexGuard<'_, Connection>> {
        self.connection.lock().map_err(|_| Error::Storage)
    }
}
impl Cache for Vectors {
    fn prefix(&self) -> Result<Option<Prefix>> {
        self.lock()?
            .query_row(
                "SELECT head,scope,catalog,code,covered,total,seal FROM prefix_proof WHERE id=1",
                [],
                |row| {
                    Ok(Prefix {
                        head: row.get(0)?,
                        scope: row.get(1)?,
                        catalog: row.get(2)?,
                        code: row.get(3)?,
                        covered: row.get(4)?,
                        total: row.get(5)?,
                        seal: row.get(6)?,
                    })
                },
            )
            .optional()
            .map_err(db)
    }
    fn set_prefix(&self, proof: Option<Prefix>) -> Result<()> {
        let mut connection = self.lock()?;
        let tx = connection.transaction().map_err(db)?;
        if let Some(p) = proof {
            if !p.valid(p.head, p.scope, p.catalog, p.code, p.total) {
                return Err(Error::Blocked);
            }
            let affected=tx.execute("INSERT OR REPLACE INTO prefix_proof
                SELECT 1,?,?,?,?,?,?,? WHERE EXISTS(SELECT 1 FROM checkpoint WHERE id=1 AND code=? AND source IS NULL)",
                params![p.head,p.scope,p.catalog,p.code,p.covered,p.total,p.seal,p.code]).map_err(db)?;
            if affected != 1 {
                return Err(Error::RevisionConflict);
            }
        } else {
            tx.execute("DELETE FROM prefix_proof WHERE id=1", [])
                .map_err(db)?;
        }
        tx.commit().map_err(db)
    }

    fn pending(&self) -> Result<Option<Checkpoint>> {
        self.lock()?
            .query_row(
                "SELECT code, source, completed, generated FROM checkpoint WHERE id=1",
                [],
                |r| {
                    Ok(Checkpoint {
                        code: r.get(0)?,
                        source: r.get(1)?,
                        completed: r.get(2)?,
                        generated: r.get(3)?,
                    })
                },
            )
            .optional()
            .map_err(db)
    }
    fn remember(&self, point: Option<&Checkpoint>) -> Result<()> {
        let mut connection = self.lock()?;
        let tx = connection.transaction().map_err(db)?;
        if let Some(p) = point {
            tx.execute(
                "INSERT OR REPLACE INTO checkpoint VALUES (1,?,?,?,?)",
                params![p.code, p.source, p.completed, p.generated],
            )
            .map_err(db)?;
            tx.execute(
                "DELETE FROM prefix_proof WHERE code!=? OR ? IS NOT NULL",
                params![p.code, p.source],
            )
            .map_err(db)?;
        } else {
            tx.execute("DELETE FROM checkpoint WHERE id=1", [])
                .map_err(db)?;
            tx.execute("DELETE FROM prefix_proof WHERE id=1", [])
                .map_err(db)?;
        }
        tx.commit().map_err(db)
    }
    fn load(&self, key: &Digest) -> Result<Option<(Digest, Vec<u8>)>> {
        let connection = self.lock()?;
        let mut stmt=connection.prepare_cached(
            "SELECT digest,CASE WHEN length(value)<=262144 THEN value END FROM vectors WHERE k=?"
        ).map_err(db)?;
        stmt.query_row([key], |row| Ok((row.get(0)?, row.get(1)?)))
            .optional()
            .map_err(db)
    }
    fn load_block(&self, keys: &[Digest], width: usize) -> Result<Vec<Option<CachedFeature>>> {
        if !(1..=CACHE_BLOCK).contains(&keys.len())
            || !(4..=262144).contains(&width)
            || !width.is_multiple_of(4)
        {
            return Err(Error::InvalidInput);
        }
        let mut connection = self.lock()?;
        let transaction = connection.transaction().map_err(db)?;
        let mut result = Vec::with_capacity(keys.len());
        {
            // Validate size before materializing an untrusted value. A null value here
            // means corruption, while a missing row means no feature has been built.
            let mut stmt = transaction.prepare_cached(
                "SELECT digest,CASE WHEN length(value)=?2 THEN value END FROM vectors WHERE k=?1"
            ).map_err(db)?;
            for key in keys {
                let entry = stmt
                    .query_row(params![key, width], |row| {
                        Ok((row.get(0)?, row.get::<_, Option<Vec<u8>>>(1)?))
                    })
                    .optional()
                    .map_err(db)?;
                result.push(match entry {
                    Some((hash, Some(value))) => Some((hash, value)),
                    Some((_, None)) => return Err(Error::Blocked),
                    None => None,
                });
            }
        }
        transaction.commit().map_err(db)?;
        Ok(result)
    }
    fn save(&self, key: &Digest, hash: &Digest, bytes: &[u8]) -> Result<()> {
        if bytes.is_empty() || bytes.len() > 262144 {
            return Err(Error::InvalidInput);
        }
        self.lock()?
            .execute(
                "INSERT INTO vectors VALUES(?,?,?)",
                params![key, hash, bytes],
            )
            .map_err(db)?;
        Ok(())
    }
    fn setting(&self) -> Result<Option<u64>> {
        let code = self
            .lock()?
            .query_row("SELECT config FROM settings WHERE id=1", [], |r| {
                r.get::<_, u64>(0)
            })
            .map_err(db)?;
        Ok((code != 0).then_some(code))
    }
    fn choose(&self, config: u64) -> Result<()> {
        if self
            .lock()?
            .execute("UPDATE settings SET config=? WHERE id=1", [config])
            .map_err(db)?
            != 1
        {
            return Err(Error::Blocked);
        }
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn bounded_vector_reads_retain_duplicates_and_reject_a_malformed_tail() {
        let path = std::env::temp_dir().join(format!("feature-block-{}.db", std::process::id()));
        assert!(!path.exists());
        let db = Vectors::open(&path, "one", Box::new(())).unwrap();
        let proof = Prefix {
            head: 0,
            scope: 1,
            catalog: 1,
            code: 1,
            covered: 2,
            total: 4,
            seal: [1; 32],
        };
        assert!(db.set_prefix(Some(proof)).is_err());
        db.remember(Some(&Checkpoint {
            code: 1,
            ..Default::default()
        }))
        .unwrap();
        db.set_prefix(Some(proof)).unwrap();
        assert_eq!(db.prefix().unwrap(), Some(proof));
        db.remember(Some(&Checkpoint {
            code: 17,
            ..Default::default()
        }))
        .unwrap();
        assert_eq!(db.prefix().unwrap(), None);
        db.remember(None).unwrap();
        let key = [3; 32];
        let other = [4; 32];
        db.save(&key, &[7; 32], b"abcd").unwrap();
        db.save(&other, &[8; 32], b"abc").unwrap();
        let expected = Some(([7; 32], b"abcd".to_vec()));
        assert_eq!(
            db.load_block(&[key, [0; 32], key], 4).unwrap(),
            vec![expected.clone(), None, expected.clone()]
        );
        assert!(db.load_block(&[key, other], 4).is_err());
        assert!(db.load_block(&[key; 65], 4).is_err());
        assert!(db.load_block(&[], 4).is_err());
        for bad in [0, 3, 262148, usize::MAX] {
            assert!(db.load_block(&[[2; 32]], bad).is_err());
        }
        // A rejection must release the transaction. No lost, shifted or truncated records.
        db.save(&[2; 32], &[1; 32], b"1234").unwrap();
        assert_eq!(db.load_block(&[key; 64], 4).unwrap(), vec![expected; 64]);
    }

    #[test]
    fn owned_cache_reopens_and_rejects_cross_profile_or_duplicate() {
        let path = std::env::temp_dir().join(format!("private-model-{}.db", std::process::id()));
        assert!(!path.exists());
        let db = Vectors::open(&path, "one", Box::new(())).unwrap();
        assert_eq!(db.setting().unwrap(), None);
        let point = Checkpoint {
            code: 17,
            source: Some("source".into()),
            completed: 23,
            generated: 5,
        };
        db.remember(Some(&point)).unwrap();
        db.choose(3).unwrap();
        db.save(&[1; 32], &[2; 32], b"value").unwrap();
        assert!(db.save(&[1; 32], &[3; 32], b"new").is_err());
        drop(db);
        assert!(Vectors::open(&path, "two", Box::new(())).is_err());
        let db = Vectors::open(&path, "one", Box::new(())).unwrap();
        assert_eq!(db.pending().unwrap(), Some(point));
        db.remember(None).unwrap();
        assert_eq!(db.pending().unwrap(), None);
        assert_eq!(db.setting().unwrap(), Some(3));
        assert_eq!(
            db.load(&[1; 32]).unwrap(),
            Some(([2; 32], b"value".to_vec()))
        );
    }
}

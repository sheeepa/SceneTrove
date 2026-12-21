use super::*;
use shijing_application::{
    library::Link,
    media::{EvidenceStore, GENERATOR, LIMIT, Proof},
};
impl EvidenceStore for Database {
    fn pending(&self, id: &SourceId) -> Result<Vec<Asset>> {
        self.read(|tx| {
            tx.prepare(
                "SELECT a.* FROM readable a LEFT JOIN derivations d ON a.id=d.asset_id
                AND a.evidence=d.evidence AND a.revision=d.revision AND d.generator=?1
                WHERE a.source_id=?2 AND d.asset_id IS NULL AND NOT EXISTS (SELECT 1 FROM pack_limits x WHERE x.source_id=a.source_id AND substr(a.object_key,1,length(x.path))=x.path) ORDER BY a.object_key LIMIT ?3",
            )
            .map_err(db)?
            .query_map(params![GENERATOR, id.0, LIMIT], asset)
            .map_err(db)?
            .collect::<rusqlite::Result<_>>()
            .map_err(db)
        })
    }
    fn store(&self, s: &Link, rows: &[Proof]) -> Result<()> {
        if rows.len() > LIMIT {
            return Err(Error::InvalidInput);
        }
        self.write(|tx|{
            if !tx.query_row("SELECT EXISTS(SELECT 1 FROM sources WHERE id=? AND identity=? AND revision=? AND state='active')",
                params![s.id.0,s.origin.chain,s.revision],|r|r.get::<_,bool>(0)).map_err(db)?{
                return Err(Error::RevisionConflict)
            }
            for p in rows{
                let a=&p.target;
                if a.source!=s.id || detail(tx,&a.id)?!=*a{return Err(Error::RevisionConflict)}
                tx.execute("INSERT OR REPLACE INTO derivations VALUES(?,?,?,?,?,?)",
                    params![a.id.0,a.rev.0,a.evidence,GENERATOR,p.result.reason,p.digest]).map_err(db)?;
                if let Some(png)=&p.result.image{
                    tx.execute("INSERT INTO media VALUES(?,?,?,?,?,?) ON CONFLICT(asset_id) DO UPDATE SET
                        revision=excluded.revision,evidence=excluded.evidence,png=excluded.png,origin=excluded.origin,
                        generator=excluded.generator WHERE media.origin!='pinned'",
                        params![a.id.0,a.rev.0,a.evidence,png,p.result.reason,GENERATOR]).map_err(db)?;
                }
            }
            Ok(())
        })
    }
    fn status(&self, a: &Asset) -> Result<(String, Option<Vec<u8>>)> {
        self.read(|tx|{
            if detail(tx,&a.id)?!=*a{return Err(Error::RevisionConflict)}
            Ok(tx.query_row("SELECT reason,png_digest FROM derivations WHERE asset_id=? AND revision=? AND evidence=? AND generator=?",
                params![a.id.0,a.rev.0,a.evidence,GENERATOR],|r|Ok((r.get(0)?,r.get(1)?))).optional().map_err(db)?
                .unwrap_or_else(||("pending".into(),None)))
        })
    }
}

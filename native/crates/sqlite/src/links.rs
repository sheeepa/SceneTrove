use super::*;
use shijing_application::library::{Boundary, Link, LinkStore, Overview, Processing, compare};
use shijing_domain::library::{Origin, Relation};

pub(super) fn sources(tx: &Connection) -> Result<Vec<Link>> {
    tx.prepare(
        "SELECT s.id,l.root,s.identity,l.label,l.layout,s.state,s.revision,l.phase
        FROM links l JOIN sources s ON l.source_id=s.id ORDER BY l.label,s.id",
    )
    .map_err(db)?
    .query_map([], |r| {
        Ok(Link {
            id: SourceId(r.get(0)?),
            root: r.get(1)?,
            origin: Origin {
                chain: r.get(2)?,
                name: r.get(3)?,
            },
            layout: r.get(4)?,
            state: r.get(5)?,
            revision: r.get(6)?,
            phase: r.get(7)?,
        })
    })
    .map_err(db)?
    .collect::<rusqlite::Result<_>>()
    .map_err(db)
}

impl LinkStore for Database {
    fn overview(&self) -> Result<Overview> {
        self.read(|tx|{
            let mut result=Vec::new();
            let mut counts=tx.prepare(
                "SELECT count(*),count(*)-count(p.asset_id)-count(e.asset_id),count(*)-count(d.asset_id)
                 FROM readable a LEFT JOIN packages p ON p.asset_id=a.id AND p.evidence=a.evidence
                 AND p.revision=a.revision AND p.parser=?1
                 LEFT JOIN exchange e ON e.asset_id=a.id AND e.revision=a.revision AND e.parser=?4
                 LEFT JOIN derivations d ON d.asset_id=a.id AND d.evidence=a.evidence
                 AND d.revision=a.revision AND d.generator=?2 WHERE a.source_id=?3 AND NOT EXISTS (SELECT 1 FROM pack_limits x WHERE x.source_id=a.source_id AND substr(a.object_key,1,length(x.path))=x.path)"
            ).map_err(db)?;
            for link in sources(tx)? {
                let mut work=Processing::default();
                if link.state=="active" {
                    (work.packs,work.selectable)=tx.query_row("SELECT count(DISTINCT m.pack_id),coalesce(sum(a.kind IN ('staticMesh','blueprint','model','image')),0)
                        FROM album_members m JOIN readable a ON a.id=m.asset_id JOIN albums b ON b.id=m.pack_id AND b.live=1 WHERE a.source_id=?",
                        [&link.id.0],|r|Ok((r.get(0)?,r.get(1)?))).map_err(db)?;
                    work.seen=tx.query_row("SELECT seen FROM scans WHERE source_id=? ORDER BY rowid DESC LIMIT 1",
                        [&link.id.0],|r|r.get(0)).optional().map_err(db)?.unwrap_or_default();
                    if link.phase=="complete" {
                        (work.files,work.pending_packages,work.pending_previews)=counts.query_row(
                            params![shijing_application::packages::PARSER,shijing_application::media::GENERATOR,link.id.0,shijing_application::formats::REVISION],
                            |r|Ok((r.get(0)?,r.get(1)?,r.get(2)?))).map_err(db)?;
                    }
                }
                result.push((link,work));
            }
            Ok((version(tx)?.catalog,result))
        })
    }
    fn list(&self) -> Result<(u64, Vec<Link>)> {
        self.read(|tx| Ok((version(tx)?.catalog, sources(tx)?)))
    }
    fn registered(&self, operation: &str) -> Result<Option<SourceId>> {
        self.read(|tx| {
            tx.query_row(
                "SELECT source_id FROM links WHERE linked_by=?",
                [operation],
                |r| Ok(SourceId(r.get(0)?)),
            )
            .optional()
            .map_err(db)
        })
    }
    fn register(&self, operation: &str, revision: u64, chosen: &Boundary) -> Result<SourceId> {
        self.write(|tx| {
            if version(tx)?.catalog != revision
                || !matches!(
                    compare(&chosen.origin, &sources(tx)?)?,
                    Relation::Distinct | Relation::SameName
                )
            {
                return Err(Error::RevisionConflict);
            }
            let id = SourceId(format!("s-{operation}"));
            tx.execute(
                "INSERT INTO sources VALUES(?,?,?,'active',1)",
                params![id.0, chosen.root.as_bytes(), chosen.origin.chain],
            )
            .map_err(db)?;
            tx.execute(
                "INSERT INTO links(source_id,root,label,layout,linked_by) VALUES(?,?,?,?,?)",
                params![
                    id.0,
                    chosen.root,
                    chosen.origin.name,
                    chosen.layout,
                    operation
                ],
            )
            .map_err(db)?;
            tx.execute("INSERT INTO pack_policy VALUES(?,'',1)", [&id.0])
                .map_err(db)?;
            changed(tx, true)?;
            Ok(id)
        })
    }
}

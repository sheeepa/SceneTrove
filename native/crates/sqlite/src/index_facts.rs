//! Short read transactions for immutable search input. No media payloads, edges or scripts.
use super::*;
use shijing_application::{
    indexer::{Corpus, IndexFacts},
    media::GENERATOR,
    packages::PARSER,
};
use shijing_domain::packages::Metadata;

impl Corpus for Database {
    fn index_facts(&self, rows: &[Asset], expected: &Version) -> Result<Vec<IndexFacts>> {
        if rows.is_empty() || rows.len() > 64 {
            return Err(Error::InvalidInput);
        }
        self.read(|tx| {
            let current = version(tx)?;
            if expected.catalog != current.catalog || expected.scope != current.scope {
                return Err(Error::ScopeChanged);
            }
            let mut query = tx
                .prepare_cached(
                    "SELECT a.*,d.reason,d.png_digest,p.status,p.exported,t.value,e.x_mm,e.y_mm,e.z_mm
                FROM readable a
                LEFT JOIN derivations d ON a.id=d.asset_id AND a.revision=d.revision
                    AND a.evidence=d.evidence AND d.generator=?2
                LEFT JOIN packages p ON a.id=p.asset_id AND a.revision=p.revision
                    AND a.evidence=p.evidence AND p.parser=?3
                LEFT JOIN exchange e ON e.asset_id=a.id AND e.revision=a.revision
                LEFT JOIN package_tags t ON t.asset_id=p.asset_id AND t.name='ApproxSize'
                WHERE a.id=?1",
                )
                .map_err(db)?;
            let mut facts = Vec::with_capacity(rows.len());
            for requested in rows {
                let (actual, reason, bytes, status, exported, size, measured) = query
                    .query_row(params![requested.id.0, GENERATOR, PARSER], |row| {
                        Ok((
                            asset(row)?,
                            row.get::<_, Option<String>>("reason")?,
                            row.get::<_, Option<Vec<u8>>>("png_digest")?,
                            row.get::<_, Option<String>>("status")?,
                            row.get::<_, Option<String>>("exported")?,
                            row.get::<_, Option<String>>("value")?,
                            [row.get("x_mm")?,row.get("y_mm")?,row.get("z_mm")?],
                        ))
                    })
                    .optional()
                    .map_err(db)?
                    .ok_or(Error::NotVisible)?;
                if *requested != actual || matches!(reason.as_deref(), None | Some("pending")) {
                    return Err(Error::RevisionConflict);
                }
                let picture = bytes
                    .map(|v| v.try_into().map_err(|_| Error::Blocked))
                    .transpose()?;
                let axes =
                    if let (Some(status), Some(exported), Some(value)) = (status, exported, size) {
                        // Keep type eligibility and unit parsing in domain::geometry.
                        Metadata {
                            status,
                            exported,
                            tags: [("ApproxSize".into(), value)].into(),
                            ..Default::default()
                        }
                        .geometry()
                        .axes
                    } else {
                        measured
                    };
                facts.push(IndexFacts {
                    id: actual.id,
                    revision: actual.rev,
                    picture,
                    axes,
                });
            }
            Ok(facts)
        })
    }
}

use super::*;
use super::{
    memberships::{self, group, rejected},
    provenance::stamp,
};
use shijing_application::{packages::PARSER, relations::Relationships};
use shijing_domain::{provenance::Stamp, relations::*};
const LATEST: u64 = i64::MAX as u64;

fn data(tx: &Connection, a: &Asset) -> Result<(Option<u64>, Option<Vec<u8>>)> {
    tx.query_row(
        "SELECT bytes,content FROM file_history WHERE asset_id=? AND revision=?",
        params![a.id.0, a.rev.0],
        |r| Ok((r.get(0)?, r.get(1)?)),
    )
    .map_err(db)
}
fn candidate(tx: &Connection, a: Asset, root: &Asset, work: &str) -> Result<Candidate> {
    let (size, content) = data(tx, &a)?;
    let environment=tx.prepare("SELECT role,digest FROM exchange_links WHERE asset_id=? AND revision=? ORDER BY position")
        .map_err(db)?.query_map(params![a.id.0,a.rev.0],|r| Ok((r.get(0)?,r.get(1)?))).map_err(db)?
        .collect::<rusqlite::Result<Vec<_>>>().map_err(db)?;
    let declined = rejected(tx, root, &a, LATEST)?;
    let grouped = !work.is_empty() && group(tx, &a, LATEST)?.id == work;
    Ok(Candidate {
        asset: a,
        size,
        content,
        environment,
        declined,
        grouped,
    })
}

fn revisions(tx: &Connection, a: &Asset) -> Result<Vec<History>> {
    tx.prepare("SELECT f.revision,f.bytes,f.state,coalesce(e.format,''),coalesce(e.status,''),
        f.content IS NOT NULL,f.content IS NOT NULL AND f.content IS current.content,
        f.content IS NOT NULL AND f.content IS current.content AND NOT EXISTS (
         SELECT role,path,digest FROM exchange_links WHERE asset_id=?1 AND revision=f.revision
         EXCEPT SELECT role,path,digest FROM exchange_links WHERE asset_id=?1 AND revision=?2)
        AND NOT EXISTS (SELECT role,path,digest FROM exchange_links WHERE asset_id=?1 AND revision=?2
         EXCEPT SELECT role,path,digest FROM exchange_links WHERE asset_id=?1 AND revision=f.revision)
        FROM file_history f JOIN file_history current ON f.asset_id=current.asset_id AND current.revision=?2
        LEFT JOIN exchange e ON f.asset_id=e.asset_id AND f.revision=e.revision
        WHERE f.asset_id=?1 ORDER BY f.revision DESC LIMIT 33").map_err(db)?
      .query_map(params![a.id.0,a.rev.0],|r|Ok(History{revision:r.get(0)?,bytes:r.get(1)?,state:r.get(2)?,format:r.get(3)?,
        reason:r.get(4)?,content_known:r.get(5)?,same_main:r.get(6)?,same_inputs:r.get(7)?})).map_err(db)?
      .collect::<rusqlite::Result<Vec<_>>>().map_err(db)
}
fn plans(tx: &Connection, a: &Asset) -> Result<Vec<UsedBy>> {
    tx.prepare("SELECT s.title,e.chosen,e.ordinal+1, (SELECT revision FROM decision_history h
        WHERE h.scene_id=e.scene_id AND h.entry_id=e.entry_id ORDER BY seq DESC LIMIT 1) IS NOT ?2
        FROM entries e JOIN scenes s ON s.id=e.scene_id WHERE e.asset_id=?1 AND e.reviewed_evidence=?3
        ORDER BY s.rowid DESC LIMIT 33").map_err(db)?
        .query_map(params![a.id.0,a.rev.0,a.evidence],|r|Ok(UsedBy{title:r.get(0)?,primary:r.get(1)?,position:r.get(2)?,changed:r.get(3)?})).map_err(db)?
        .collect::<rusqlite::Result<Vec<_>>>().map_err(db)
}
fn relations(tx: &Connection, a: &Asset, work: &str) -> Result<Vec<Related>> {
    let mut result = vec![];
    if !work.is_empty() {
        let mut stmt=tx.prepare("SELECT * FROM linked_items WHERE work=? AND id!=? ORDER BY preferred DESC,name,id LIMIT 64").map_err(db)?;
        for row in stmt
            .query_map(params![work, a.id.0], |r| {
                Ok(Related {
                    kind: "member".into(),
                    role: r.get("role")?,
                    preferred: r.get("preferred")?,
                    label: String::new(),
                    other: Some(asset(r)?),
                })
            })
            .map_err(db)?
        {
            result.push(row.map_err(db)?)
        }
    }
    let mut add = |id: Option<String>, role: String, kind: &str, label: String| -> Result<()> {
        let other = id.map(|item| detail(tx, &AssetId(item))).transpose()?;
        result.push(Related {
            kind: kind.into(),
            other,
            role,
            label,
            preferred: false,
        });
        Ok(())
    };
    let mut external=tx.prepare("SELECT t.id,e.role,CASE WHEN m.identity IS NOT NULL THEN m.path ELSE '' END
        FROM exchange_links e LEFT JOIN scan_markers m ON m.source_id=?1 AND m.path=e.path AND m.identity=e.stamp
        LEFT JOIN readable t ON t.source_id=m.source_id AND t.object_key=m.path AND t.evidence=m.identity
        WHERE e.asset_id=?2 AND e.revision=?3 AND NOT EXISTS(SELECT 1 FROM pack_limits l
        WHERE l.source_id=?1 AND substr(e.path,1,length(l.path))=l.path)
        AND NOT EXISTS(SELECT 1 FROM assets x WHERE x.source_id=?1 AND x.object_key=e.path AND x.evidence=e.stamp AND x.hidden=1)
        ORDER BY e.position LIMIT 65").map_err(db)?;
    for row in external
        .query_map(params![a.source.0, a.id.0, a.rev.0], |r| {
            Ok((
                r.get::<_, Option<String>>(0)?,
                r.get::<_, String>(1)?,
                r.get::<_, String>(2)?,
            ))
        })
        .map_err(db)?
    {
        let (id, role, path) = row.map_err(db)?;
        let kind = if path.is_empty() {
            "missing"
        } else if id.is_some() {
            "input"
        } else {
            "companion"
        };
        add(id, role, kind, path)?;
    }
    let mut incoming = tx
        .prepare(
            "SELECT DISTINCT r.id,e.role FROM exchange_links e JOIN readable r ON
        r.id=e.asset_id AND r.revision=e.revision WHERE r.source_id=? AND e.path=? AND e.stamp=?
        ORDER BY r.id LIMIT 65",
        )
        .map_err(db)?;
    for row in incoming
        .query_map(params![a.source.0, a.key, a.evidence], |r| {
            Ok((r.get(0)?, r.get(1)?))
        })
        .map_err(db)?
    {
        let (id, role) = row.map_err(db)?;
        add(Some(id), role, "consumer", String::new())?;
    }
    let mut ue=tx.prepare("WITH permitted AS MATERIALIZED (
        SELECT p.asset_id,p.candidate,m.physical FROM readable b JOIN packages p ON b.id=p.asset_id AND
        p.revision=b.revision AND p.evidence=b.evidence AND p.parser=?3 JOIN album_members m ON m.asset_id=b.id
        WHERE b.source_id=?1 AND m.verified AND p.candidate!='')
        SELECT min(t.asset_id),e.soft,0,count(t.asset_id) FROM permitted x JOIN package_edges e ON x.asset_id=e.asset_id
        LEFT JOIN permitted t ON t.physical=x.physical AND t.candidate=e.path COLLATE NOCASE
          WHERE x.asset_id=?2 AND e.path LIKE '/Game/%' GROUP BY e.path,e.soft
        UNION ALL SELECT r.asset_id,e.soft,1,1 FROM permitted x JOIN package_edges e ON x.candidate=e.path COLLATE NOCASE
        JOIN permitted r ON r.asset_id=e.asset_id AND x.physical=r.physical WHERE x.asset_id=?2
        AND NOT EXISTS(SELECT 1 FROM permitted alt WHERE alt.asset_id!=x.asset_id AND alt.physical=x.physical
          AND alt.candidate=x.candidate COLLATE NOCASE)
        LIMIT 65").map_err(db)?;
    for row in ue
        .query_map(params![a.source.0, a.id.0, PARSER], |r| {
            Ok((
                r.get::<_, Option<String>>(0)?,
                r.get::<_, bool>(1)?,
                r.get::<_, bool>(2)?,
                r.get::<_, usize>(3)?,
            ))
        })
        .map_err(db)?
    {
        let (id, soft, back, count) = row.map_err(db)?;
        let kind = if count != 1 {
            "unresolved"
        } else if back {
            "consumer"
        } else {
            "input"
        };
        add(
            id.filter(|_| count == 1),
            if soft { "soft" } else { "hard" }.into(),
            kind,
            String::new(),
        )?;
    }
    Ok(result)
}

impl Relationships for Database {
    fn related(&self, id: &AssetId) -> Result<Relations> {
        self.read(|tx| {
            let a = detail(tx, id)?;
            let work = group(tx, &a, LATEST)?.id;
            let mut items = relations(tx, &a, &work)?;
            let mut history = revisions(tx, &a)?;
            let mut uses = plans(tx, &a)?;
            let truncated = items.len() > 64 || uses.len() > 32 || history.len() > 32;
            items.truncate(64);
            history.truncate(32);
            uses.truncate(32);
            let aliases = tx
                .query_row(
                    "SELECT count(DISTINCT identity) FROM scan_markers m
                WHERE source_id=? AND kind='alias' AND NOT EXISTS(SELECT 1 FROM pack_limits l
                WHERE l.source_id=m.source_id AND substr(m.path,1,length(l.path))=l.path)",
                    [&a.source.0],
                    |r| r.get(0),
                )
                .map_err(db)?;
            let undo = memberships::previous(tx, &a)?.map(|(_, id, rev)| (id, rev));
            Ok(Relations {
                root: a,
                work,
                stamp: stamp(tx)?,
                items,
                history,
                uses,
                truncated,
                aliases,
                undo,
            })
        })
    }
    fn decide(&self, op: &str, hash: &[u8; 32], change: &Decision) -> Result<u64> {
        self.write(|tx| memberships::decide(tx, op, hash, change))
    }
    fn verify_pool(&self, expected: Stamp) -> Result<()> {
        self.read(|tx| {
            if stamp(tx)? == expected {
                Ok(())
            } else {
                Err(Error::RevisionConflict)
            }
        })
    }
    fn pool(&self, id: &AssetId) -> Result<Pool> {
        self.read(|tx|{
            let selected=detail(tx,id)?;
            if tx.query_row("SELECT EXISTS(SELECT 1 FROM pack_limits WHERE source_id=? AND substr(?2,1,length(path))=path)",
                params![selected.source.0,selected.key],|r|r.get::<_,bool>(0)).map_err(db)?{return Err(Error::NotVisible)}
            let work=group(tx,&selected,LATEST)?.id;
            let main=candidate(tx,selected.clone(),&selected,&work)?;
            let mut assets=tx.prepare("SELECT r.* FROM readable r JOIN file_history f ON f.asset_id=r.id AND f.revision=r.revision
                JOIN links l ON l.source_id=r.source_id AND l.phase='complete' WHERE r.id!=?1 AND
                (r.kind=?2 OR r.name=?3 COLLATE NOCASE OR f.content=?4 OR f.bytes=?5) AND NOT EXISTS(
                  SELECT 1 FROM pack_limits p WHERE r.source_id=p.source_id AND substr(r.object_key,1,length(p.path))=p.path)
                ORDER BY coalesce(f.content=?4,0) DESC,r.name=?3 COLLATE NOCASE DESC,
                  coalesce(f.bytes=?5,0) DESC,r.kind=?2 DESC,r.id LIMIT 49").map_err(db)?
                .query_map(params![id.0,selected.kind,selected.name,main.content,main.size],asset).map_err(db)?
                .collect::<rusqlite::Result<Vec<_>>>().map_err(db)?;
            let truncated=assets.len()>48;assets.truncate(48);
            let others=assets.into_iter().map(|row|candidate(tx,row,&selected,&work)).collect::<Result<Vec<_>>>()?;
            Ok(Pool{stamp:stamp(tx)?,main,others,truncated})
        })
    }
}

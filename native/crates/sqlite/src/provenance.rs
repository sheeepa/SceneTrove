//! A pack decision covers only members verified at the time of review.
use super::*;
use shijing_application::provenance::Register;
use shijing_domain::provenance::{Change, Line, Origin, Rights, Sheet, Stamp, Summary};
pub(super) fn stamp(tx: &Connection) -> Result<Stamp> {
    let v = version(tx)?;
    let revision = tx
        .query_row("SELECT coalesce(max(seq),0) FROM register_ops", [], |r| {
            r.get(0)
        })
        .map_err(db)?;
    Ok(Stamp {
        catalog: v.catalog,
        scope: v.scope,
        revision,
    })
}
pub(super) fn prior(tx: &Connection, op: &str, hash: &[u8; 32]) -> Result<Option<u64>> {
    match tx
        .query_row(
            "SELECT digest=?1,seq FROM register_ops WHERE operation=?2",
            params![hash, op],
            |r| Ok((r.get::<_, bool>(0)?, r.get::<_, u64>(1)?)),
        )
        .optional()
        .map_err(db)?
    {
        Some((true, n)) => Ok(Some(n)),
        Some(_) => Err(Error::OperationMismatch),
        None => Ok(None),
    }
}
pub(super) fn start(tx: &Connection, op: &str, hash: &[u8; 32], expected: Stamp) -> Result<u64> {
    if stamp(tx)? != expected {
        return Err(Error::RevisionConflict);
    }
    tx.execute(
        "INSERT INTO register_ops(operation,digest) VALUES(?,?)",
        params![op, hash],
    )
    .map_err(db)?;
    let seq = tx.last_insert_rowid() as u64;
    tx.execute("INSERT INTO changes(topic,entity_id,revision,scope_epoch) SELECT 'library','',?,scope_epoch FROM profile",[seq]).map_err(db)?;
    Ok(seq)
}
fn entry(
    tx: &Connection,
    a: &Asset,
    key: &str,
    pack: bool,
    outdated: &mut bool,
) -> Result<Option<Origin>> {
    let row=tx.query_row("SELECT withdrawn,EXISTS(SELECT 1 FROM provenance_scope m WHERE p.seq=m.seq
        AND m.asset_id=?3 AND m.evidence=?4 AND m.revision=?5),p.creator,p.site,p.received,p.license,p.proof,p.reviewer,p.reviewed,p.uses
        FROM provenance p WHERE owner=?1 AND pack=?2 ORDER BY seq DESC LIMIT 1",
        params![key,pack,a.id.0,a.evidence,a.rev.0],|r|Ok((r.get::<_,bool>(0)?,r.get::<_,bool>(1)?,Origin{
            creator:r.get(2)?,site:r.get(3)?,received:r.get(4)?,license:r.get(5)?,proof:r.get(6)?,
            reviewer:r.get(7)?,reviewed:r.get(8)?,uses:r.get(9)?}))).optional().map_err(db)?;
    match row {
        Some((false, true, p)) => Ok(Some(p)),
        Some((false, false, _)) => {
            *outdated = true;
            Ok(None)
        }
        _ => Ok(None),
    }
}
fn album(tx: &Connection, a: &Asset) -> Result<String> {
    tx.query_row("SELECT m.pack_id FROM album_members m JOIN albums b ON m.pack_id=b.id
        JOIN links l ON b.source_id=l.source_id WHERE m.asset_id=? AND b.source_id=? AND b.live AND l.phase='complete'",
        params![a.id.0,a.source.0],|r|r.get(0)).optional().map_err(db)?.ok_or(Error::NotVisible)
}
fn combined(tx: &Connection, a: &Asset, pack_id: &str) -> Result<Rights> {
    let mut outdated = false;
    let file = entry(tx, a, &a.id.0, false, &mut outdated)?;
    let pack = entry(tx, a, pack_id, true, &mut outdated)?;
    Ok(Rights {
        file,
        pack,
        outdated,
    })
}
impl Register for Database {
    fn rights(&self, id: &AssetId) -> Result<Sheet> {
        self.read(|tx| {
            let a = detail(tx, id)?;
            let pack_id = album(tx, &a)?;
            let members = tx
                .query_row(
                    "SELECT count(*) FROM album_members m JOIN readable a ON a.id=m.asset_id
                WHERE m.pack_id=?",
                    [&pack_id],
                    |r| r.get(0),
                )
                .map_err(db)?;
            let rights = combined(tx, &a, &pack_id)?;
            Ok(Sheet {
                asset: id.clone(),
                revision: a.rev.0,
                pack_id,
                members,
                stamp: stamp(tx)?,
                rights,
            })
        })
    }
    fn update(&self, op: &str, hash: &[u8; 32], c: &Change) -> Result<u64> {
        self.write(|tx|{
            if let Some(n)=prior(tx,op,hash)?{return Ok(n)}
            let a=detail(tx,&c.asset)?;
            if a.rev.0!=c.revision{return Err(Error::RevisionConflict)}
            let group=album(tx,&a)?;
            let target=if c.pack{&group}else{&a.id.0};
            let n=start(tx,op,hash,c.stamp)?;
            if let Some(p)=&c.record{p.validate()?}
            let p=c.record.clone().unwrap_or_default();
            tx.execute("INSERT INTO provenance VALUES(?,?,?,?,?,?,?,?,?,?,?,?)",
                params![n,target,c.pack,c.record.is_none(),p.creator,p.site,p.received,p.license,p.proof,p.reviewer,p.reviewed,p.uses]).map_err(db)?;
            if c.record.is_some(){
                let members=tx.execute("INSERT INTO provenance_scope SELECT ?1,r.id,r.evidence,r.revision FROM readable r
                   JOIN album_members m ON m.asset_id=r.id WHERE m.pack_id=?2 AND (?3 OR r.id=?4)",
                   params![n,group,c.pack,a.id.0]).map_err(db)?;
                if members==0{return Err(Error::RevisionConflict)}
            }
            Ok(n)
        })
    }
    fn summary(&self, scene: &str, revision: u64) -> Result<Summary> {
        self.read(|tx|{
            if !tx.query_row("SELECT EXISTS(SELECT 1 FROM scenes WHERE id=? AND revision=?)",
                params![scene,revision],|r|r.get::<_,bool>(0)).map_err(db)?{return Err(Error::RevisionConflict)}
            let mut stmt=tx.prepare("SELECT e.chosen,a.id,
                (SELECT h.revision FROM decision_history h WHERE h.scene_id=e.scene_id AND h.entry_id=e.entry_id
                 ORDER BY h.seq DESC LIMIT 1) FROM entries e LEFT JOIN readable a
                 ON a.id=e.asset_id AND a.evidence=e.reviewed_evidence WHERE e.scene_id=? ORDER BY e.ordinal LIMIT 513").map_err(db)?;
            let mut rows=stmt.query([scene]).map_err(db)?;
            let mut lines=vec![];
            while let Some(row)=rows.next().map_err(db)?{
                if lines.len()>=512{return Err(Error::Blocked)}
                let chosen=row.get(0).map_err(db)?;
                let id:Option<String>=row.get(1).map_err(db)?;
                let old:Option<u64>=row.get(2).map_err(db)?;
                let mut item=Line{chosen,visible:false,changed:false,conflict:false,file:false,known:false,uses:"?????".into()};
                if let Some(id)=id{
                    let a=detail(tx,&AssetId(id))?;
                    if let Some(group)=match album(tx,&a){Err(Error::NotVisible)=>None,r=>Some(r?)}{
                        let rights=combined(tx,&a,&group)?;
                        item.visible=true;
                        item.changed=old!=Some(a.rev.0) || rights.outdated;
                        item.conflict=rights.conflicts();
                        item.file=rights.file.is_some();
                        if let Some(info)=rights.current(){item.known=true;item.uses.clone_from(&info.uses)}
                    }
                }
                lines.push(item);
            }
            Ok(Summary{stamp:stamp(tx)?,lines})
        })
    }
}

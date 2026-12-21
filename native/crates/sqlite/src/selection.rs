use super::*;
use shijing_application::selection::{Operation, Receipt, SelectionStore};
use shijing_domain::selection::{Batch, Board, Checked, Edit, Entry, Scene, Shelf, Slot};

fn revision(tx: &Connection, key: &str) -> Result<u64> {
    tx.query_row(
        "SELECT revision FROM draft_versions WHERE kind=?",
        [key],
        |r| r.get(0),
    )
    .map_err(db)
}
fn ids(tx: &Connection, sql: &str) -> Result<Vec<AssetId>> {
    tx.prepare(sql)
        .map_err(db)?
        .query_map([], |r| Ok(AssetId(r.get(0)?)))
        .map_err(db)?
        .collect::<rusqlite::Result<_>>()
        .map_err(db)
}
pub(super) fn scene(tx: &Connection, id: &str) -> Result<Scene> {
    let (title, revision, note, project_file) = tx
        .query_row(
            "SELECT title,revision,note,project_file FROM scenes WHERE id=?",
            [id],
            |r| Ok((r.get(0)?, r.get(1)?, r.get(2)?, r.get(3)?)),
        )
        .map_err(db)?;
    let mut s=tx.prepare("SELECT e.entry_id,a.id,e.chosen,e.note FROM entries e LEFT JOIN readable a ON e.asset_id=a.id AND e.reviewed_evidence=a.evidence WHERE e.scene_id=? ORDER BY e.ordinal").map_err(db)?;
    let entries = s
        .query_map([id], |r| {
            Ok(Entry {
                id: r.get(0)?,
                asset: r.get::<_, Option<String>>(1)?.map(AssetId),
                chosen: r.get(2)?,
                note: r.get(3)?,
            })
        })
        .map_err(db)?
        .collect::<rusqlite::Result<_>>()
        .map_err(db)?;
    Ok(Scene {
        project_file,
        id: id.into(),
        title,
        revision,
        note,
        entries,
    })
}

fn board(tx: &Connection) -> Result<Board> {
    let v = version(tx)?;
    let basket = ids(
        tx,
        "SELECT a.id FROM basket b JOIN readable a ON b.asset_id=a.id AND b.evidence=a.evidence ORDER BY b.ordinal",
    )?;
    let total: usize = tx
        .query_row("SELECT count(*) FROM basket", [], |r| r.get(0))
        .map_err(db)?;
    let favorites = ids(
        tx,
        "SELECT a.id FROM favorites f JOIN readable a ON f.asset_id=a.id AND f.evidence=a.evidence ORDER BY f.rowid",
    )?;
    let corrections=tx.prepare("SELECT a.id,c.note FROM corrections c JOIN readable a ON c.asset_id=a.id AND c.evidence=a.evidence WHERE c.note IS NOT NULL AND c.seq=(SELECT max(seq) FROM corrections WHERE asset_id=c.asset_id AND evidence=c.evidence) ORDER BY c.seq").map_err(db)?
        .query_map([],|r|Ok((AssetId(r.get(0)?),r.get(1)?))).map_err(db)?.collect::<rusqlite::Result<_>>().map_err(db)?;
    let names = tx
        .prepare("SELECT id FROM scenes ORDER BY rowid")
        .map_err(db)?
        .query_map([], |r| r.get::<_, String>(0))
        .map_err(db)?
        .collect::<rusqlite::Result<Vec<_>>>()
        .map_err(db)?;
    let scenes = names
        .iter()
        .map(|id| scene(tx, id))
        .collect::<Result<_>>()?;
    Ok(Board {
        seq: v.sequence,
        scope: v.scope,
        catalog: v.catalog,
        basket_rev: revision(tx, "basket")?,
        unavailable: total - basket.len(),
        basket,
        favorite_rev: revision(tx, "favorites")?,
        favorites,
        correction_rev: revision(tx, "corrections")?,
        corrections,
        scenes,
    })
}
fn prior(
    tx: &Connection,
    id: &str,
    actor: &str,
    hash: Option<&[u8; 32]>,
) -> Result<Option<Receipt>> {
    let old=tx.query_row("SELECT o.body_hash,o.actor,r.revision,r.seq FROM operations o JOIN results r USING(op_id) WHERE op_id=?",[id],
        |r|Ok((r.get::<_,Vec<u8>>(0)?,r.get::<_,String>(1)?,r.get(2)?,r.get(3)?))).optional().map_err(db)?;
    let Some((digest, owner, revision, sequence)) = old else {
        return Ok(None);
    };
    if owner != actor {
        return Err(Error::CapabilityDenied);
    }
    if hash.is_some_and(|h| digest != *h) {
        return Err(Error::OperationMismatch);
    }
    let approved=tx.prepare("SELECT a.id FROM approvals b JOIN readable a ON b.asset_id=a.id AND a.evidence=b.evidence WHERE b.op_id=? ORDER BY b.rowid").map_err(db)?
        .query_map([id],|r|Ok(AssetId(r.get(0)?))).map_err(db)?.collect::<rusqlite::Result<_>>().map_err(db)?;
    Ok(Some(Receipt {
        revision,
        sequence,
        approved,
    }))
}

fn bump(tx: &Connection, kind: &str, rev: u64) -> Result<()> {
    if tx
        .execute(
            "UPDATE draft_versions SET revision=revision+1 WHERE kind=? AND revision=?",
            params![kind, rev],
        )
        .map_err(db)?
        != 1
    {
        return Err(Error::RevisionConflict);
    }
    Ok(())
}
fn check_object(tx: &Connection, a: &Asset) -> Result<()> {
    if !selection_item(&a.key, &a.kind)
        && tx
            .query_row(
                "SELECT EXISTS(SELECT 1 FROM links WHERE source_id=?)",
                [&a.source.0],
                |r| r.get::<_, bool>(0),
            )
            .map_err(db)?
    {
        return Err(Error::Blocked);
    }
    Ok(())
}
fn file_decision(
    tx: &Connection,
    scene: &str,
    entry: &str,
    asset: &AssetId,
    revision: u64,
) -> Result<()> {
    use shijing_application::packages::PARSER;
    let item = detail(tx, asset)?;
    if item.rev.0 != revision {
        return Err(Error::RevisionConflict);
    }
    let exported=tx.query_row("SELECT p.exported FROM packages p JOIN readable r ON r.id=p.asset_id JOIN links l ON l.source_id=r.source_id
        WHERE r.source_state='active' AND p.asset_id=? AND p.evidence=r.evidence AND p.revision=r.revision AND p.parser=?
        AND p.status='matched' AND p.registrations=1 AND p.mount IN ('relative','matched')",
        params![asset.0,PARSER],|r|r.get::<_,String>(0)).optional().map_err(db)?.ok_or(Error::Blocked)?;
    if !shijing_domain::qualification::file_entry(&item.kind, &exported)
        || !item.key.to_ascii_lowercase().ends_with(".uasset")
    {
        return Err(Error::Blocked);
    }
    let title = format!(
        "工程文件 · {}",
        item.name.chars().take(25).collect::<String>()
    );
    tx.execute("INSERT INTO scenes(id,revision,title,note,project_file) VALUES(?,1,?,'独立工程文件，须在隔离工程验证。',1)",params![scene,title]).map_err(db)?;
    tx.execute("INSERT INTO entries(scene_id,asset_id,entry_id,ordinal,chosen,reviewed_evidence,note) VALUES(?,?,?,0,1,?,?)",
        params![scene,item.id.0,entry,item.evidence,exported]).map_err(db)?;
    Ok(())
}
fn save(tx: &Connection, s: &Scene, rev: u64) -> Result<()> {
    if rev == 0 {
        tx.execute(
            "INSERT INTO scenes(id,revision,title,note) VALUES(?,1,?,?)",
            params![s.id, s.title, s.note],
        )
        .map_err(db)?;
    } else {
        if tx
            .execute(
                "UPDATE scenes SET revision=revision+1,title=?,note=? WHERE id=? AND revision=? AND project_file=0",
                params![s.title, s.note, s.id, rev],
            )
            .map_err(db)?
            != 1
        {
            return Err(Error::RevisionConflict);
        }
        tx.execute("DELETE FROM entries WHERE scene_id=?", [&s.id])
            .map_err(db)?;
    }
    for (i, e) in s.entries.iter().enumerate() {
        let a = detail(tx, e.asset.as_ref().ok_or(Error::NotVisible)?)?;
        check_object(tx, &a)?;
        tx.execute("INSERT INTO entries(scene_id,asset_id,entry_id,ordinal,chosen,reviewed_evidence,note) VALUES(?,?,?,?,?,?,?)",
            params![s.id,a.id.0,e.id,i,e.chosen,a.evidence,e.note]).map_err(db)?;
    }
    Ok(())
}
fn apply_batch(tx: &Connection, batch: &Batch, rev: u64) -> Result<()> {
    match batch {
        Batch::Members {
            shelf,
            insert,
            members,
        } => {
            let key = match shelf {
                Shelf::Basket => "basket",
                Shelf::Favorites => "favorites",
            };
            bump(tx, key, rev)?;
            for slot in members {
                membership(tx, *shelf, *insert, slot)?;
            }
        }
        Batch::Annotations(items) => {
            bump(tx, "corrections", rev)?;
            let mut form_changed = false;
            for item in items {
                let a = detail(tx, &item.asset)?;
                let before:Option<String>=tx.query_row(
                    "SELECT note FROM corrections WHERE asset_id=? AND evidence=? ORDER BY seq DESC LIMIT 1",
                    params![a.id.0,a.evidence],|row|row.get(0)).optional().map_err(db)?.flatten();
                let effective = item.form.as_deref().unwrap_or(&a.form);
                if a.form == effective && before == item.note {
                    return Err(Error::InvalidInput);
                }
                if a.form != effective {
                    if !selection_item(&a.key, &a.kind) {
                        return Err(Error::Blocked);
                    }
                    if tx
                        .execute(
                            "UPDATE assets SET form=? WHERE id=? AND evidence=?",
                            params![effective, a.id.0, a.evidence],
                        )
                        .map_err(db)?
                        != 1
                    {
                        return Err(Error::RevisionConflict);
                    }
                    form_changed = true;
                }
                tx.execute(
                    "INSERT INTO corrections(asset_id,evidence,note,form) VALUES(?,?,?,?)",
                    params![a.id.0, a.evidence, item.note, effective],
                )
                .map_err(db)?;
            }
            changed(tx, form_changed)?;
        }
    }
    Ok(())
}

// Only insert or remove the named identities. When undoing a removal, make room
// before the current visible neighbor without replacing unrelated evidence.
fn membership(tx: &Connection, shelf: Shelf, insert: bool, slot: &Slot) -> Result<()> {
    let a = detail(tx, &slot.asset)?;
    let (delete, find, shift, restore, add, append) = match shelf {
        Shelf::Basket => (
            "DELETE FROM basket WHERE asset_id=? AND evidence=?",
            "SELECT ordinal FROM basket ORDER BY ordinal LIMIT 1 OFFSET ?",
            "UPDATE basket SET ordinal=-ordinal-1 WHERE ordinal>=?",
            "UPDATE basket SET ordinal=-ordinal WHERE ordinal<0",
            "INSERT INTO basket(asset_id,evidence,ordinal) VALUES(?,?,?)",
            "INSERT INTO basket(asset_id,evidence,ordinal) VALUES(?,?,(SELECT coalesce(max(ordinal)+1,0) FROM basket))",
        ),
        Shelf::Favorites => (
            "DELETE FROM favorites WHERE asset_id=? AND evidence=?",
            "SELECT f.rowid FROM favorites f JOIN readable a ON f.asset_id=a.id AND a.evidence=f.evidence ORDER BY f.rowid LIMIT 1 OFFSET ?",
            "UPDATE favorites SET rowid=-rowid-1 WHERE rowid>=?",
            "UPDATE favorites SET rowid=-rowid WHERE rowid<0",
            "INSERT INTO favorites(asset_id,evidence,rowid) VALUES(?,?,?)",
            "INSERT INTO favorites(asset_id,evidence) VALUES(?,?)",
        ),
    };
    if !insert {
        if tx
            .execute(delete, params![a.id.0, a.evidence])
            .map_err(db)?
            != 1
        {
            return Err(Error::RevisionConflict);
        }
        return Ok(());
    }
    if shelf == Shelf::Basket {
        check_object(tx, &a)?;
    }
    if shelf == Shelf::Favorites
        && tx
            .query_row(
                "SELECT EXISTS(SELECT 1 FROM favorites WHERE asset_id=?)",
                [&a.id.0],
                |r| r.get::<_, bool>(0),
            )
            .map_err(db)?
    {
        return Err(Error::Blocked);
    }
    let position: Option<i64> = tx
        .query_row(find, [slot.position], |r| r.get(0))
        .optional()
        .map_err(db)?;
    if let Some(ordinal) = position {
        if ordinal < 0 || ordinal == i64::MAX {
            return Err(Error::Blocked);
        }
        let affected = tx.execute(shift, [ordinal]).map_err(db)?;
        if tx.execute(restore, []).map_err(db)? != affected {
            return Err(Error::Blocked);
        }
        tx.execute(add, params![a.id.0, a.evidence, ordinal])
            .map_err(db)?;
    } else {
        tx.execute(append, params![a.id.0, a.evidence])
            .map_err(db)?;
    }
    Ok(())
}

impl SelectionStore for Database {
    fn board(&self) -> Result<Board> {
        self.read(|tx| board(tx))
    }
    fn operation(&self, id: &str, actor: &str, hash: Option<&[u8; 32]>) -> Result<Option<Receipt>> {
        self.read(|tx| prior(tx, id, actor, hash))
    }
    fn commit(&self, c: Checked, op: &Operation) -> Result<Receipt> {
        self.write(|tx|{
            if let Some(r)=prior(tx,&op.id,&op.actor,Some(&op.digest))?{return Ok(r)}
            if version(tx)?.scope!=c.scope(){return Err(Error::ScopeChanged)}
            let rev=c.expected();
            let mut updated=None;
            match c.edit(){
                Edit::Apply{catalog,batch,..}=>{
                    if version(tx)?.catalog!=*catalog{return Err(Error::ScopeChanged);}
                    apply_batch(tx,batch,rev)?;
                }
                Edit::Basket(items)=>{
                    if board(tx)?.unavailable>0{return Err(Error::Blocked);}
                    bump(tx,"basket",rev)?;
                    tx.execute("DELETE FROM basket",[]).map_err(db)?;
                    for (i,id) in items.iter().enumerate(){
                        let a=detail(tx,id)?;
                        check_object(tx,&a)?;
                        tx.execute("INSERT INTO basket VALUES(?,?,?)",params![id.0,i,a.evidence]).map_err(db)?;
                    }
                }
                Edit::Favorite(id,yes)=>{
                    bump(tx,"favorites",rev)?;
                    let a=detail(tx,id)?;
                    if *yes{tx.execute("INSERT INTO favorites VALUES(?,?) ON CONFLICT(asset_id) DO UPDATE SET evidence=excluded.evidence",params![id.0,a.evidence]).map_err(db)?;}
                    else{tx.execute("DELETE FROM favorites WHERE asset_id=?",[&id.0]).map_err(db)?;}
                }
                Edit::Correct(id,note,form)=>{
                    bump(tx,"corrections",rev)?;
                    let a=detail(tx,id)?;
                    let effective=form.as_deref().unwrap_or(&a.form);
                    tx.execute("INSERT INTO corrections(asset_id,evidence,note,form) VALUES(?,?,?,?)",params![id.0,a.evidence,note,effective]).map_err(db)?;
                    if a.form!=effective{
                        if !selection_item(&a.key,&a.kind){return Err(Error::Blocked)}
                        tx.execute("UPDATE assets SET form=? WHERE id=?",params![effective,id.0]).map_err(db)?;
                        changed(tx,true)?;
                    }else{
                        changed(tx,false)?;
                    }
                }
                Edit::SaveFile{scene,entry,asset,revision}=>{
                    file_decision(tx,scene,entry,asset,*revision)?;
                    updated=Some(scene);
                }
                Edit::Save(s)=>{save(tx,s,rev)?;updated=Some(&s.id);}
                Edit::Choose(id,edits)=>{
                    if tx.execute("UPDATE scenes SET revision=revision+1 WHERE id=? AND revision=? AND project_file=0",params![id,rev]).map_err(db)?!=1{return Err(Error::RevisionConflict)}
                    for (entry,chosen) in edits{
                        if tx.execute("UPDATE entries SET chosen=? WHERE entry_id=? AND scene_id=? AND EXISTS(SELECT 1 FROM readable a WHERE a.id=asset_id AND a.evidence=reviewed_evidence)",params![chosen,entry,id]).map_err(db)?!=1{return Err(Error::NotVisible)}
                    }
                    updated=Some(id);
                }
            }
            let revision=rev+1;
            tx.execute("INSERT INTO changes(topic,entity_id,revision,scope_epoch) VALUES('selection','',?,?)",params![revision,c.scope()]).map_err(db)?;
            let sequence=version(tx)?.sequence;
            tx.execute("INSERT INTO operations VALUES(?,?,?,'completed',?)",params![op.id,op.actor,op.digest,sequence.to_string()]).map_err(db)?;
            tx.execute("INSERT INTO results VALUES(?,?,?)",params![op.id,revision,sequence]).map_err(db)?;
            if let Some(id)=updated{
                tx.execute("INSERT INTO approvals SELECT ?,a.id,a.evidence FROM entries e JOIN readable a ON a.id=e.asset_id AND a.evidence=e.reviewed_evidence WHERE e.scene_id=? AND e.chosen=1 ORDER BY e.ordinal",params![op.id,id]).map_err(db)?;
            }
            prior(tx,&op.id,&op.actor,None)?.ok_or(Error::Storage)
        })
    }
}

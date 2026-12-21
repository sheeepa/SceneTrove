//! Rebuild presentation membership only at a completed discovery boundary.
//! Historical links, decisions and asset revisions remain owned by their original tables.
use super::*;
use shijing_domain::pack_tree::{Root, Tree, enclosing, leaf, parent};
use std::collections::{BTreeMap, BTreeSet};

pub(super) fn adopt(tx: &Connection) -> Result<()> {
    let ids = tx
        .prepare("SELECT source_id FROM links ORDER BY source_id")
        .map_err(db)?
        .query_map([], |r| r.get::<_, String>(0))
        .map_err(db)?
        .collect::<rusqlite::Result<Vec<_>>>()
        .map_err(db)?;
    for id in ids {
        publish(tx, &id)?;
    }
    Ok(())
}

#[derive(Default)]
struct Members {
    assets: BTreeMap<String, (String, bool)>,
    art: BTreeSet<String>,
}

fn load_tree(tx: &Connection, src: &str, label: &str) -> Result<(Tree, BTreeMap<String, Vec<u8>>)> {
    let mut tree = Tree::new(label);
    let mut ids = BTreeMap::new();
    let mut marks = tx
        .prepare("SELECT path,kind,identity FROM scan_markers WHERE source_id=?")
        .map_err(db)?;
    let mut rows = marks.query([src]).map_err(db)?;
    while let Some(r) = rows.next().map_err(db)? {
        let key: String = r.get(0).map_err(db)?;
        let kind: String = r.get(1).map_err(db)?;
        if kind == "dir" {
            ids.insert(key, r.get(2).map_err(db)?);
        } else if !matches!(kind.as_str(), "image" | "sidecar" | "alias") {
            tree.descriptor(&key, &kind);
        }
    }
    Ok((tree, ids))
}

fn ensure(
    tx: &Connection,
    src: &str,
    r: &Root,
    anchor: Option<&Vec<u8>>,
) -> Result<(String, bool)> {
    // An old version had no folder identities. Adopt its path once, then require
    // the directory identity even if a new directory later has the same name.
    let prior = tx
        .query_row(
            "SELECT id FROM albums WHERE source_id=?1 AND
         ((anchor IS NOT NULL AND anchor=?2) OR (anchor IS NULL AND path=?3))
         ORDER BY anchor IS NULL LIMIT 1",
            params![src, anchor, r.prefix],
            |q| q.get::<_, String>(0),
        )
        .optional()
        .map_err(db)?;
    if let Some(id) = prior {
        let changed=tx.execute("UPDATE albums SET anchor=?1,path=?2,label=?3,reason=?4,uncertain=?5,live=1
             WHERE id=?6 AND (anchor IS NOT ?1 OR path!=?2 OR label!=?3 OR reason!=?4 OR uncertain!=?5 OR live!=1)",
             params![anchor,r.prefix,r.label,r.reason,r.uncertain,id]).map_err(db)?;
        return Ok((id, changed != 0));
    }
    let id = tx
        .query_row("SELECT 'p-'||lower(hex(randomblob(16)))", [], |q| {
            q.get::<_, String>(0)
        })
        .map_err(db)?;
    tx.execute(
        "INSERT INTO albums(id,source_id,anchor,path,label,reason,uncertain,live,revision)
        VALUES(?,?,?,?,?,?,?,1,0)",
        params![id, src, anchor, r.prefix, r.label, r.reason, r.uncertain],
    )
    .map_err(db)?;
    Ok((id, true))
}

fn original<'a>(key: &str, roots: &'a BTreeMap<String, (Root, Members)>) -> Option<&'a str> {
    let mut dir = parent(key);
    loop {
        if let Some((path, _)) = roots.get_key_value(dir) {
            return Some(path);
        }
        // A sibling image is eligible only when its directory belongs exclusively
        // to this content root. A common parent poster must never decorate its children.
        let mut descendants = roots
            .range(dir.to_owned()..)
            .take_while(|(s, _)| s.starts_with(dir));
        if let Some((path, _)) = descendants.next()
            && leaf(path).eq_ignore_ascii_case("content")
            && enclosing(path) == dir
            && descendants.next().is_none()
        {
            return Some(path);
        }
        if dir.is_empty() {
            return None;
        }
        dir = enclosing(dir);
    }
}

fn migrate_pin(tx: &Connection, src: &str) -> Result<()> {
    // Invalid pins remain in source_covers for review. Never bind a replacement.
    let applied=tx.execute(
        "INSERT OR IGNORE INTO album_covers(pack_id,asset_id,evidence,revision)
         SELECT m.pack_id,c.asset_id,c.evidence,c.revision FROM source_covers c
         JOIN album_members m ON m.asset_id=c.asset_id
         JOIN assets a ON a.id=c.asset_id AND a.source_id=c.source_id AND a.evidence=c.evidence
         WHERE c.source_id=? AND NOT EXISTS(SELECT 1 FROM album_adoption d WHERE d.source_id=c.source_id)",
        [src]).map_err(db)?;
    tx.execute("INSERT OR IGNORE INTO album_adoption SELECT source_id,CASE WHEN asset_id IS NULL THEN 'auto'
        WHEN ?1=1 THEN 'applied' ELSE 'review' END FROM source_covers WHERE source_id=?2",params![applied,src]).map_err(db)?;
    Ok(())
}

pub(super) fn publish(tx: &Connection, src: &str) -> Result<bool> {
    let Some(label) = tx
        .query_row("SELECT label FROM links WHERE source_id=?", [src], |r| {
            r.get::<_, String>(0)
        })
        .optional()
        .map_err(db)?
    else {
        return Ok(false);
    };
    let (mut tree, anchors) = load_tree(tx, src, &label)?;
    let overlay =
        super::pack_edits::Overlay::new(super::pack_edits::rules(tx, src)?, &anchors, &label);
    let keys=tx.prepare("SELECT id,object_key FROM assets WHERE source_id=? AND state='available' ORDER BY object_key")
        .map_err(db)?.query_map([src],|r|Ok((r.get::<_,String>(0)?,r.get::<_,String>(1)?))).map_err(db)?
        .collect::<rusqlite::Result<Vec<_>>>().map_err(db)?;
    for (_, key) in &keys {
        tree.observe(key);
    }
    let mut groups = BTreeMap::new();
    for (id, key) in keys {
        let r = tree.resolve(&key);
        let physical = r.physical.clone();
        let verified = !r.uncertain && r.reason != "plugin";
        let r = overlay.apply(&key, r);
        let members = &mut groups
            .entry(r.prefix.clone())
            .or_insert_with(|| (r, Members::default()))
            .1;
        members.assets.insert(id, (physical, verified));
    }
    let mut art = tx
        .prepare("SELECT path FROM artwork WHERE source_id=?")
        .map_err(db)?;
    for k in art
        .query_map([src], |r| r.get::<_, String>(0))
        .map_err(db)?
    {
        let k = k.map_err(db)?;
        if let Some(path) = original(&k, &groups).map(str::to_owned) {
            groups.get_mut(&path).ok_or(Error::Storage)?.1.art.insert(k);
        }
    }
    let mut missing = tx
        .prepare("SELECT id FROM albums WHERE source_id=? AND live=1")
        .map_err(db)?
        .query_map([src], |r| r.get::<_, String>(0))
        .map_err(db)?
        .collect::<rusqlite::Result<BTreeSet<_>>>()
        .map_err(db)?;
    let mut stale=tx.prepare("SELECT m.asset_id,m.pack_id FROM album_members m JOIN albums b ON b.id=m.pack_id WHERE b.source_id=?")
        .map_err(db)?.query_map([src],|r|Ok((r.get::<_,String>(0)?,r.get::<_,String>(1)?))).map_err(db)?
        .collect::<rusqlite::Result<BTreeMap<_,_>>>().map_err(db)?;
    let mut update=tx.prepare("INSERT INTO album_members VALUES(?1,?2,?3,?4)
        ON CONFLICT(asset_id) DO UPDATE SET pack_id=?2,physical=?3,verified=?4 WHERE pack_id!=?2 OR physical!=?3 OR verified!=?4").map_err(db)?;
    let mut affected = BTreeSet::new();
    for (path, (group, items)) in groups {
        let (id, mut dirty) = ensure(tx, src, &group, anchors.get(&path))?;
        let category = overlay.get("type", &path).unwrap_or("");
        let collapsed = overlay.get("hide", &path).is_some();
        let paused = overlay.get("pause", &path).is_some();
        dirty |= tx
            .execute(
                "UPDATE albums SET category=?1,collapsed=?2,paused=?3 WHERE id=?4
            AND (category!=?1 OR collapsed!=?2 OR paused!=?3)",
                params![category, collapsed, paused, id],
            )
            .map_err(db)?
            != 0;
        missing.remove(&id);
        for (asset, (physical, ok)) in items.assets {
            if let Some(prev) = stale.remove(&asset)
                && prev != id
            {
                affected.insert(prev);
            }
            dirty |= update
                .execute(params![asset, id, physical, ok])
                .map_err(db)?
                != 0;
        }
        let old = tx
            .prepare("SELECT path FROM album_art WHERE pack_id=?")
            .map_err(db)?
            .query_map([&id], |r| r.get::<_, String>(0))
            .map_err(db)?
            .collect::<rusqlite::Result<BTreeSet<_>>>()
            .map_err(db)?;
        if old != items.art {
            tx.execute("DELETE FROM album_art WHERE pack_id=?", [&id])
                .map_err(db)?;
            for key in items.art {
                tx.execute("INSERT INTO album_art VALUES(?,?)", params![id, key])
                    .map_err(db)?;
            }
            dirty = true;
        }
        if dirty {
            affected.insert(id);
        }
    }
    for (asset, pack) in stale {
        tx.execute("DELETE FROM album_members WHERE asset_id=?", [asset])
            .map_err(db)?;
        affected.insert(pack);
    }
    for id in missing {
        tx.execute("UPDATE albums SET live=0 WHERE id=?", [&id])
            .map_err(db)?;
        affected.insert(id);
    }
    for id in &affected {
        tx.execute("UPDATE albums SET revision=revision+1 WHERE id=?", [id])
            .map_err(db)?;
    }
    migrate_pin(tx, src)?;
    Ok(!affected.is_empty())
}

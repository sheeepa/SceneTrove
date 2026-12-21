//! Append-only user grouping. A new revision is never joined by name or digest.
use super::provenance::{prior, start};
use super::*;
use shijing_domain::relations::Decision;

#[derive(Default, Clone)]
pub(super) struct Group {
    pub id: String,
    pub role: String,
    pub preferred: bool,
}
pub(super) fn group(tx: &Connection, a: &Asset, before: u64) -> Result<Group> {
    Ok(tx
        .query_row(
            "SELECT work,role,preferred FROM work_events WHERE asset_id=? AND revision=?
        AND seq<? ORDER BY seq DESC LIMIT 1",
            params![a.id.0, a.rev.0, before],
            |r| {
                Ok(Group {
                    id: r.get(0)?,
                    role: r.get(1)?,
                    preferred: r.get(2)?,
                })
            },
        )
        .optional()
        .map_err(db)?
        .unwrap_or_default())
}
fn add(tx: &Connection, seq: u64, a: &Asset, member: &Group) -> Result<()> {
    tx.execute(
        "INSERT INTO work_events VALUES(?,?,?,?,?,?)",
        params![
            seq,
            a.id.0,
            a.rev.0,
            member.id,
            member.role,
            member.preferred
        ],
    )
    .map_err(db)?;
    Ok(())
}
fn pair<'a>(a: &'a Asset, b: &'a Asset) -> (&'a Asset, &'a Asset) {
    if a.id < b.id { (a, b) } else { (b, a) }
}
pub(super) fn rejected(tx: &Connection, root: &Asset, peer: &Asset, before: u64) -> Result<bool> {
    let (a, b) = pair(root, peer);
    Ok(tx
        .query_row(
            "SELECT declined FROM declines WHERE a=?1 AND b=?2 AND a_rev=?3 AND b_rev=?4
        AND seq<?5 ORDER BY seq DESC LIMIT 1",
            params![a.id.0, b.id.0, a.rev.0, b.rev.0, before],
            |r| r.get(0),
        )
        .optional()
        .map_err(db)?
        .unwrap_or_default())
}
fn decline(tx: &Connection, seq: u64, root: &Asset, peer: &Asset, reject: bool) -> Result<()> {
    let (a, b) = pair(root, peer);
    tx.execute(
        "INSERT INTO declines VALUES(?,?,?,?,?,?)",
        params![seq, a.id.0, b.id.0, a.rev.0, b.rev.0, reject],
    )
    .map_err(db)?;
    Ok(())
}
pub(super) fn previous(tx: &Connection, root: &Asset) -> Result<Option<(u64, AssetId, u64)>> {
    tx.query_row(
        "SELECT d.seq,d.peer,d.peer_rev FROM relation_actions d JOIN readable p ON p.id=d.peer
        WHERE d.seq=(SELECT max(seq) FROM relation_actions) AND d.root=? AND d.root_rev=?
        AND d.peer_rev=p.revision AND d.action!='undo'",
        params![root.id.0, root.rev.0],
        |r| Ok((r.get(0)?, AssetId(r.get(1)?), r.get(2)?)),
    )
    .optional()
    .map_err(db)
}
fn revert(tx: &Connection, seq: u64, undo: u64, a: &Asset, b: &Asset) -> Result<()> {
    let mut affected = tx
        .prepare("SELECT asset_id,revision FROM work_events WHERE seq=?")
        .map_err(db)?;
    for row in affected
        .query_map([undo], |r| Ok((AssetId(r.get(0)?), r.get::<_, u64>(1)?)))
        .map_err(db)?
    {
        let (id, revision) = row.map_err(db)?;
        let item = detail(tx, &id)?;
        if item.rev.0 != revision {
            return Err(Error::RevisionConflict);
        }
        add(tx, seq, &item, &group(tx, &item, undo)?)?;
    }
    decline(tx, seq, a, b, rejected(tx, a, b, undo)?)
}
pub(super) fn decide(tx: &Connection, op: &str, hash: &[u8; 32], d: &Decision) -> Result<u64> {
    if let Some(n) = prior(tx, op, hash)? {
        return Ok(n);
    }
    let a = detail(tx, &d.root)?;
    let b = detail(tx, &d.peer)?;
    if a.rev.0 != d.revision || b.rev.0 != d.peer_revision {
        return Err(Error::RevisionConflict);
    }
    let seq = start(tx, op, hash, d.stamp)?;
    let action = d.action.as_str();
    if a.id == b.id && action != "prefer" && action != "undo" {
        return Err(Error::InvalidInput);
    }
    let undo = if action == "undo" {
        Some(
            previous(tx, &a)?
                .filter(|(_, id, r)| id == &b.id && *r == b.rev.0)
                .ok_or(Error::RevisionConflict)?
                .0,
        )
    } else {
        None
    };
    tx.execute(
        "INSERT INTO relation_actions VALUES(?,?,?,?,?,?,?)",
        params![seq, a.id.0, a.rev.0, b.id.0, b.rev.0, action, undo],
    )
    .map_err(db)?;
    if let Some(n) = undo {
        revert(tx, seq, n, &a, &b)?;
        return Ok(seq);
    }
    let left = group(tx, &a, seq)?;
    let right = group(tx, &b, seq)?;
    let same = !left.id.is_empty() && left.id == right.id;
    match action {
        "same" | "version" | "derived" => {
            if !right.id.is_empty() {
                return Err(Error::Blocked);
            }
            let work = if left.id.is_empty() {
                let work = tx
                    .query_row("SELECT 'w-'||lower(hex(randomblob(16)))", [], |r| {
                        r.get::<_, String>(0)
                    })
                    .map_err(db)?;
                add(
                    tx,
                    seq,
                    &a,
                    &Group {
                        id: work.clone(),
                        role: "original".into(),
                        preferred: true,
                    },
                )?;
                work
            } else {
                left.id
            };
            if tx
                .query_row(
                    "SELECT count(*) FROM linked_items WHERE work=?",
                    [&work],
                    |r| r.get::<_, usize>(0),
                )
                .map_err(db)?
                >= 64
            {
                return Err(Error::Blocked);
            }
            add(
                tx,
                seq,
                &b,
                &Group {
                    id: work,
                    role: action.into(),
                    preferred: false,
                },
            )?;
            decline(tx, seq, &a, &b, false)?;
        }
        "separate" if same => {
            add(tx, seq, &b, &Group::default())?;
            if right.preferred {
                add(
                    tx,
                    seq,
                    &a,
                    &Group {
                        preferred: true,
                        ..left
                    },
                )?
            }
        }
        "prefer" if same => {
            let mut rows = tx
                .prepare("SELECT * FROM linked_items WHERE work=? AND preferred=1 AND id!=?")
                .map_err(db)?;
            let previous = rows
                .query_map(params![left.id, b.id.0], asset)
                .map_err(db)?
                .collect::<rusqlite::Result<Vec<_>>>()
                .map_err(db)?;
            for old in previous {
                add(
                    tx,
                    seq,
                    &old,
                    &Group {
                        preferred: false,
                        ..group(tx, &old, seq)?
                    },
                )?;
            }
            add(
                tx,
                seq,
                &b,
                &Group {
                    preferred: true,
                    ..right
                },
            )?;
        }
        "decline" | "reconsider" if !same => decline(tx, seq, &a, &b, action == "decline")?,
        _ => return Err(Error::InvalidInput),
    }
    Ok(seq)
}

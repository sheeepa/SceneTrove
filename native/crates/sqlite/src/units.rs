//! Explicit measurements belong to a representation and never change the source file.
use super::*;
use shijing_domain::representation::{UnitChoice, scaled};
pub(super) fn inherited(tx: &Connection, id: &str, hash: Option<[u8; 32]>) -> Result<String> {
    Ok(tx.query_row("SELECT unit FROM unit_decisions WHERE asset_id=? AND content=? ORDER BY catalog DESC LIMIT 1",
        params![id,hash],|r|r.get(0)).optional().map_err(db)?.unwrap_or_default())
}
pub(super) fn choose(tx: &Connection, op: &str, c: &UnitChoice) -> Result<()> {
    if let Some(same)=tx.query_row("SELECT asset_id=?2 AND revision=?3 AND catalog=?4 AND unit=?5 FROM unit_decisions WHERE operation=?1",
        params![op,c.id.0,c.revision,c.catalog,c.unit],|r|r.get::<_,bool>(0)).optional().map_err(db)?{
        return if same{Ok(())}else{Err(Error::OperationMismatch)}
    }
    if version(tx)?.catalog != c.catalog || detail(tx, &c.id)?.rev.0 != c.revision {
        return Err(Error::RevisionConflict);
    }
    let (extents, content): ([f64; 3], Vec<u8>) = tx
        .query_row(
            "SELECT x,y,z,content FROM raw_extents r JOIN file_history f USING(asset_id,revision)
        WHERE asset_id=? AND revision=? AND content IS NOT NULL",
            params![c.id.0, c.revision],
            |r| Ok(([r.get(0)?, r.get(1)?, r.get(2)?], r.get(3)?)),
        )
        .optional()
        .map_err(db)?
        .ok_or(Error::Blocked)?;
    let axes = scaled(extents, &c.unit)?;
    tx.execute(
        "INSERT INTO unit_decisions VALUES(?,?,?,?,?,?)",
        params![op, c.id.0, c.revision, content, c.catalog, c.unit],
    )
    .map_err(db)?;
    tx.execute(
        "UPDATE exchange SET unit=?,x_mm=?,y_mm=?,z_mm=? WHERE asset_id=? AND revision=?",
        params![c.unit, axes[0], axes[1], axes[2], c.id.0, c.revision],
    )
    .map_err(db)?;
    tx.execute(
        "UPDATE assets SET height_mm=? WHERE id=?",
        params![axes[2].filter(|v| *v > 0), c.id.0],
    )
    .map_err(db)?;
    changed(tx, true)
}

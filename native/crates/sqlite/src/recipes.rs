use super::*;
use shijing_application::production::Recipes;
use shijing_domain::{
    production::{Context, Preset},
    provenance::Stamp,
};
fn entry(r: &rusqlite::Row) -> rusqlite::Result<Preset> {
    Ok(Preset {
        id: r.get(0)?,
        revision: r.get(1)?,
        document: r.get(2)?,
        created: r.get(3)?,
    })
}
pub(super) fn verify(tx: &Connection, ctx: &Context) -> Result<()> {
    if super::provenance::stamp(tx)? != ctx.stamp {
        return Err(Error::RevisionConflict);
    }
    if ctx.preset == "builtin" {
        if ctx.revision != 1 {
            return Err(Error::RevisionConflict);
        }
    } else if tx
        .query_row(
            "SELECT coalesce(max(revision),0) FROM workshop_recipes WHERE id=?",
            [&ctx.preset],
            |r| r.get::<_, u64>(0),
        )
        .map_err(db)?
        != ctx.revision
        || ctx.revision == 0
    {
        return Err(Error::RevisionConflict);
    }
    if !ctx.scene.is_empty() {
        let saved = super::selection::scene(tx, &ctx.scene)?.approved(ctx.scene_revision)?;
        if saved.iter().ne(ctx.picks.iter().map(|p| &p.id)) {
            return Err(Error::RevisionConflict);
        }
    }
    for p in &ctx.picks {
        let a = detail(tx, &p.id)?;
        if a.rev.0 != p.revision {
            return Err(Error::RevisionConflict);
        }
        if !p.skip && tx.query_row("SELECT EXISTS(SELECT 1 FROM pack_limits WHERE source_id=?1 AND substr(?2,1,length(path))=path)",
           params![a.source.0,a.key],|r|r.get::<_,bool>(0)).map_err(db)?{return Err(Error::CapabilityDenied)}
    }
    Ok(())
}
impl Recipes for Database {
    fn settings(&self) -> Result<(Stamp, Vec<Preset>)> {
        self.read(|tx|Ok((super::provenance::stamp(tx)?,tx.prepare("SELECT id,revision,document,created FROM workshop_recipes p
          WHERE revision=(SELECT max(revision) FROM workshop_recipes q WHERE q.id=p.id) ORDER BY created DESC,id LIMIT 64").map_err(db)?
           .query_map([],entry).map_err(db)?.collect::<rusqlite::Result<_>>().map_err(db)?)))
    }
    fn recipe(&self, id: &str, version: u64) -> Result<Preset> {
        self.read(|tx|tx.query_row("SELECT id,revision,document,created FROM workshop_recipes WHERE id=? AND revision=?",
            params![id,version],entry).optional().map_err(db)?.ok_or(Error::NotVisible))
    }
    fn save_recipe(&self, op: &str, p: &Preset) -> Result<u64> {
        if p.id == "builtin" || p.document.len() > 16384 {
            return Err(Error::InvalidInput);
        }
        self.write(|tx|{
            if let Some((same,rev))=tx.query_row("SELECT id=?1 AND revision=?2+1 AND document=?3,revision FROM workshop_recipes WHERE operation=?4",
                params![p.id,p.revision,p.document,op],|r|Ok((r.get::<_,bool>(0)?,r.get::<_,u64>(1)?))).optional().map_err(db)?{
                return if same{Ok(rev)}else{Err(Error::OperationMismatch)}
            }
            let now:u64=tx.query_row("SELECT coalesce(max(revision),0) FROM workshop_recipes WHERE id=?",[&p.id],|r|r.get(0)).map_err(db)?;
            if now!=p.revision{return Err(Error::RevisionConflict)}
            if now==0 && tx.query_row("SELECT count(DISTINCT id) FROM workshop_recipes",[],|r|r.get::<_,usize>(0)).map_err(db)? >= 64{return Err(Error::Blocked)}
            tx.execute("INSERT INTO workshop_recipes VALUES(?,?,?,?,?)",params![p.id,now+1,p.document,op,p.created]).map_err(db)?;
            Ok(now+1)
        })
    }
    fn recheck(&self, ctx: &Context) -> Result<()> {
        self.read(|tx| verify(tx, ctx))
    }
}

use super::*;
use shijing_application::folders::{Level, Projection};

impl Database {
    pub(super) fn level(
        &self,
        source: Option<&SourceId>,
        parent: &str,
        objects: bool,
    ) -> Result<Level> {
        self.read(|tx|{
            let mut p=Projection::new(source,parent,objects);
            let id=source.map(|s|s.0.as_str());
            if !objects{
                let mut dirs=tx.prepare("SELECT f.source_id,f.path FROM folders f JOIN sources s ON s.id=f.source_id
                    WHERE s.state='active' AND (?1 IS NULL OR f.source_id=?1) AND substr(f.path,1,length(?2))=?2
                    AND NOT EXISTS (SELECT 1 FROM pack_limits x WHERE x.source_id=f.source_id AND x.action='exclude' AND substr(f.path,1,length(x.path))=x.path)").map_err(db)?;
                let mut rows=dirs.query(params![id,parent]).map_err(db)?;
                while let Some(r)=rows.next().map_err(db)?{
                    p.folder(&r.get::<_,String>(0).map_err(db)?,&r.get::<_,String>(1).map_err(db)?);
                }
            }
            let mut stmt=tx.prepare("SELECT a.source_id,a.object_key,a.kind FROM assets a JOIN sources s ON s.id=a.source_id
                    WHERE s.state='active' AND a.state='available' AND a.hidden=0 AND (?1 IS NULL OR a.source_id=?1)
                    AND substr(a.object_key,1,length(?2))=?2").map_err(db)?;
            let mut rows=stmt.query(params![id,parent]).map_err(db)?;
            while let Some(r)=rows.next().map_err(db)?{
                p.file(&r.get::<_,String>(0).map_err(db)?,&r.get::<_,String>(1).map_err(db)?,&r.get::<_,String>(2).map_err(db)?);
            }
            Ok(p.finish(version(tx)?))
        })
    }
}

use super::*;
use shijing_application::packs::{CoverStore, Options, Pack};

impl CoverStore for Database {
    fn packs(&self) -> Result<(u64, u64, Vec<Pack>)> {
        self.read(|tx|{
            let v=version(tx)?;
            let mut s=tx.prepare("SELECT a.source_id,a.kind,count(*),count(d.png_digest),coalesce(c.revision,0),c.asset_id IS NOT NULL
                FROM readable a LEFT JOIN source_covers c ON c.source_id=a.source_id
                LEFT JOIN derivations d ON d.asset_id=a.id AND d.evidence=a.evidence AND d.revision=a.revision
                AND d.generator=?1 WHERE a.kind IN ('staticMesh','blueprint') GROUP BY a.source_id,a.kind").map_err(db)?;
            let mut map=std::collections::BTreeMap::new();
            let mut rows=s.query([shijing_application::media::GENERATOR]).map_err(db)?;
            while let Some(row)=rows.next().map_err(db)?{
                let id:String=row.get(0).map_err(db)?;
                let p=map.entry(id.clone()).or_insert(Pack{source:SourceId(id),meshes:0,blueprints:0,images:0,
                    revision:row.get(4).map_err(db)?,pinned:row.get(5).map_err(db)?});
                let n=row.get::<_,usize>(2).map_err(db)?;
                if row.get::<_,String>(1).map_err(db)?=="staticMesh"{p.meshes=n;}else{p.blueprints=n;}
                p.images+=row.get::<_,usize>(3).map_err(db)?;
            }
            Ok((v.scope,v.catalog,map.into_values().collect()))
        })
    }
    fn choices(&self, id: &SourceId) -> Result<Options> {
        self.read(|tx|{
            let pinned=tx.query_row("SELECT asset_id,evidence FROM source_covers WHERE source_id=? AND asset_id IS NOT NULL",
                [&id.0],|r|Ok((AssetId(r.get(0)?),r.get(1)?))).optional().map_err(db)?;
            let candidates=|maps:bool|->Result<Vec<Asset>>{
                let mut rows=tx.prepare("SELECT a.* FROM readable a JOIN derivations d ON d.asset_id=a.id AND d.evidence=a.evidence
                    AND a.revision=d.revision AND d.png_digest IS NOT NULL AND d.generator=?1
                    WHERE a.source_id=?2 AND ((?3 AND a.kind='map') OR (NOT ?3 AND a.kind IN ('staticMesh','blueprint')))
                    ORDER BY CASE WHEN ?3 THEN a.object_key ELSE d.png_digest END,a.object_key LIMIT 128").map_err(db)?;
                rows.query_map(params![shijing_application::media::GENERATOR,id.0,maps],asset).map_err(db)?
                    .collect::<rusqlite::Result<_>>().map_err(db)
            };
            let originals=tx.prepare("SELECT path FROM artwork WHERE source_id=? ORDER BY length(path),path LIMIT 12").map_err(db)?
                .query_map([&id.0],|r|r.get(0)).map_err(db)?.collect::<rusqlite::Result<_>>().map_err(db)?;
            Ok(Options{pinned,maps:candidates(true)?,models:candidates(false)?,originals})
        })
    }
    fn pin(&self, id: &SourceId, a: Option<&Asset>, expected: u64, op: &str) -> Result<()> {
        self.write(|tx|{
            let item=a.map(|v|&v.id.0);
            let rev=a.map(|v|v.rev.0);
            let previous=tx.query_row("SELECT source_id=? AND asset_id IS ? AND expected=? AND asset_revision IS ?
                FROM cover_changes WHERE operation=?",params![id.0,item,expected,rev,op],|r|r.get::<_,bool>(0)).optional().map_err(db)?;
            if let Some(same)=previous{return if same{Ok(())}else{Err(Error::OperationMismatch)}}
            let current=tx.query_row("SELECT coalesce(c.revision,0) FROM sources s LEFT JOIN source_covers c ON s.id=c.source_id
                WHERE s.id=? AND s.state='active'",[&id.0],|r|r.get::<_,u64>(0)).optional().map_err(db)?.ok_or(Error::NotVisible)?;
            if expected!=current{return Err(Error::RevisionConflict)}
            if let Some(asset)=a && (asset.source!=*id || detail(tx,&asset.id)?!=*asset){return Err(Error::RevisionConflict)}
            tx.execute("INSERT OR REPLACE INTO source_covers VALUES(?,?,?,?)",
                params![id.0,item,a.map(|v|&v.evidence),current+1]).map_err(db)?;
            tx.execute("INSERT INTO cover_changes VALUES(?,?,?,?,?)",params![op,id.0,item,expected,rev]).map_err(db)?;
            changed(tx,false)
        })
    }
}

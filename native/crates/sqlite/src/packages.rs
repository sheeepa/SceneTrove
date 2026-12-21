use super::*;
use shijing_application::{
    library::Link,
    packages::{PARSER, PackageStore},
};
use shijing_domain::packages::Metadata;

impl PackageStore for Database {
    fn unparsed(&self, id: &SourceId) -> Result<Vec<Asset>> {
        self.read(|tx|{
            tx.prepare("SELECT a.* FROM readable a LEFT JOIN packages p ON p.asset_id=a.id AND p.revision=a.revision
              AND p.evidence=a.evidence AND p.parser=?1
              LEFT JOIN exchange x ON x.asset_id=a.id AND x.revision=a.revision AND x.parser=?3
              WHERE a.source_id=?2 AND p.asset_id IS NULL AND x.asset_id IS NULL AND NOT EXISTS(SELECT 1 FROM pack_limits x WHERE x.source_id=a.source_id AND substr(a.object_key,1,length(x.path))=x.path)
              ORDER BY a.object_key LIMIT 32").map_err(db)?
                .query_map(params![PARSER,id.0,shijing_application::formats::REVISION],asset).map_err(db)?.collect::<rusqlite::Result<_>>().map_err(db)
        })
    }
    fn write_metadata(&self, s: &Link, rows: &[(Asset, Metadata)]) -> Result<()> {
        self.write(|tx|{
            if !tx.query_row("SELECT EXISTS(SELECT 1 FROM sources WHERE id=? AND identity=? AND state='active' AND revision=?)",
                params![s.id.0,s.origin.chain,s.revision],|r|r.get::<_,bool>(0)).map_err(db)?{return Err(Error::RevisionConflict)}
            let mut insert_edge=tx.prepare("INSERT INTO package_edges VALUES(?,?,?)").map_err(db)?;
            let mut insert_tag=tx.prepare("INSERT INTO package_tags VALUES(?,?,?)").map_err(db)?;
            let mut impacts=false;
            for (a,m) in rows{
                if a.source!=s.id || detail(tx,&a.id)?!=*a{return Err(Error::RevisionConflict)}
                tx.execute("DELETE FROM mesh_references WHERE asset_id=?",[&a.id.0]).map_err(db)?;
                tx.execute("DELETE FROM package_edges WHERE asset_id=?",[&a.id.0]).map_err(db)?;
                tx.execute("DELETE FROM package_tags WHERE asset_id=?",[&a.id.0]).map_err(db)?;
                tx.execute("INSERT OR REPLACE INTO packages VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)",
                    params![a.id.0,a.rev.0,a.evidence,PARSER,m.engine,m.ue4,m.ue5,m.raw,
                        m.names,m.imports,m.exports,m.registrations,m.registered,m.exported,m.components,
                        m.scripts,m.status,m.candidate,m.mount]).map_err(db)?;
                let kind=m.classification();
                impacts|=selection_item(&a.key,&a.kind) && !selection_item(&a.key,kind);
                tx.execute("UPDATE assets SET kind=?,components=?,height_mm=?,form=coalesce((SELECT form FROM corrections
                    WHERE asset_id=? AND evidence=? ORDER BY seq DESC LIMIT 1),'unknown') WHERE id=?",
                    params![kind,(m.components>0).then_some(m.components),m.geometry().axes[2],a.id.0,a.evidence,a.id.0]).map_err(db)?;
                for path in &m.mesh_refs{tx.execute("INSERT INTO mesh_references VALUES(?,?)",params![a.id.0,path]).map_err(db)?;}
                for (soft,edges) in [(false,&m.hard),(true,&m.soft)]{
                    for path in edges{insert_edge.execute(params![a.id.0,soft,path]).map_err(db)?;}
                }
                for (name,value) in &m.tags{insert_tag.execute(params![a.id.0,name,value]).map_err(db)?;}
            }
            if !rows.is_empty(){changed(tx,impacts)?;}
            Ok(())
        })
    }
    fn metadata(&self, a: &Asset) -> Result<Option<Metadata>> {
        self.read(|tx|{
            if detail(tx,&a.id)?!=*a{return Err(Error::RevisionConflict)}
            let Some(mut m)=tx.query_row("SELECT * FROM packages WHERE asset_id=? AND evidence=? AND revision=? AND parser=?",
                params![a.id.0,a.evidence,a.rev.0,PARSER],|r|Ok(Metadata{
                    engine:r.get("engine")?,ue4:r.get("ue4")?,ue5:r.get("ue5")?,raw:r.get("raw")?,
                    names:r.get("names")?,imports:r.get("imports")?,exports:r.get("exports")?,
                    registrations:r.get("registrations")?,registered:r.get("registered")?,exported:r.get("exported")?,
                    components:r.get("components")?,scripts:r.get("scripts")?,status:r.get("status")?,
                    candidate:r.get("candidate")?,mount:r.get("mount")?,..Default::default()
                })).optional().map_err(db)? else{return Ok(None)};
            let mut edges=tx.prepare("SELECT soft,path FROM package_edges WHERE asset_id=?").map_err(db)?;
            for entry in edges.query_map([&a.id.0],|r|Ok((r.get::<_,bool>(0)?,r.get::<_,String>(1)?))).map_err(db)?{
                let (soft,path)=entry.map_err(db)?;
                if soft{m.soft.insert(path);}else{m.hard.insert(path);}
            }
            m.mesh_refs=tx.prepare("SELECT path FROM mesh_references WHERE asset_id=?").map_err(db)?
                .query_map([&a.id.0],|r|r.get(0)).map_err(db)?.collect::<rusqlite::Result<_>>().map_err(db)?;
            m.tags=tx.prepare("SELECT name,value FROM package_tags WHERE asset_id=?").map_err(db)?
                .query_map([&a.id.0],|r|Ok((r.get(0)?,r.get(1)?))).map_err(db)?
                .collect::<rusqlite::Result<_>>().map_err(db)?;
            Ok(Some(m))
        })
    }
}

impl shijing_application::inspection::Catalog for Database {
    fn mount_root(&self, asset: &Asset) -> Result<Option<String>> {
        self.read(|tx|tx.query_row("SELECT m.physical FROM album_members m JOIN readable a ON a.id=m.asset_id
            JOIN links l ON l.source_id=a.source_id
            WHERE m.verified=1 AND a.id=? AND a.source_id=? AND a.revision=? AND l.phase='complete'",
            params![asset.id.0,asset.source.0,asset.rev.0],|r|r.get(0)).optional().map_err(db))
    }
    fn candidates(&self, source: &SourceId, physical: &str) -> Result<Vec<(String, AssetId)>> {
        self.read(|tx|{
            let mut stmt=tx.prepare("SELECT p.candidate,a.id FROM readable a JOIN packages p ON p.asset_id=a.id
               AND p.revision=a.revision AND p.evidence=a.evidence AND p.parser=?
               JOIN album_members m ON m.asset_id=a.id AND m.verified=1
               WHERE a.source_id=? AND m.physical=? AND length(p.candidate)>0 ORDER BY p.candidate,a.id LIMIT 100001").map_err(db)?;
            let rows=stmt.query_map(params![PARSER,source.0,physical],|r|Ok((r.get(0)?,AssetId(r.get(1)?))))
                 .map_err(db)?.collect::<rusqlite::Result<Vec<_>>>().map_err(db)?;
            if rows.len()>100_000{return Err(Error::Blocked)}
            Ok(rows)
        })
    }
}

//! Atomic representation, relation and thumbnail publication on the existing writer.
use super::*;
use shijing_application::{
    formats::{Observation, RENDERER, REVISION, Store},
    library::Link,
    media::GENERATOR,
};
use shijing_domain::representation::{Dependency, Facts, Format};

fn active(tx: &Connection, l: &Link) -> Result<()> {
    if !tx.query_row("SELECT EXISTS(SELECT 1 FROM sources s JOIN links l ON s.id=l.source_id
        WHERE s.id=? AND s.revision=? AND s.identity=? AND s.state='active' AND l.phase='complete')",
        params![l.id.0,l.revision,l.origin.chain],|r|r.get::<_,bool>(0)).map_err(db)? {return Err(Error::RevisionConflict)}
    Ok(())
}
fn permitted(tx: &Connection, src: &str, key: &str) -> Result<Option<Vec<u8>>> {
    tx.query_row(
        "SELECT identity FROM scan_markers m WHERE m.source_id=?1 AND m.path=?2
        AND kind IN ('image','sidecar') AND NOT EXISTS(SELECT 1 FROM pack_limits l
          WHERE l.source_id=?1 AND substr(?2,1,length(l.path))=l.path)",
        params![src, key],
        |row| row.get(0),
    )
    .optional()
    .map_err(db)
}
pub(super) fn invalidate(tx: &Connection, src: &str) -> Result<usize> {
    // Invalidating the assembly keeps the original file evidence and all historical decisions.
    tx.execute("UPDATE assets SET revision=revision+1, kind='unknown',components=NULL,height_mm=NULL
        WHERE id IN (SELECT a.id FROM readable a JOIN exchange x ON x.asset_id=a.id AND x.revision=a.revision
         JOIN exchange_links e ON x.asset_id=e.asset_id AND x.revision=e.revision
         LEFT JOIN scan_markers m ON m.source_id=a.source_id AND m.path=e.path AND m.kind IN ('sidecar','image')
         WHERE a.source_id=?1 AND e.stamp IS NOT CASE WHEN EXISTS(SELECT 1 FROM pack_limits l
            WHERE l.source_id=?1 AND substr(e.path,1,length(l.path))=l.path) THEN NULL ELSE m.identity END)",
        [src]).map_err(db)
}

pub(super) fn unbound(tx: &Connection, source: &str) -> Result<usize> {
    tx.execute("UPDATE assets SET kind='image' WHERE source_id=?1 AND kind='mapImage' AND state='available'
        AND NOT EXISTS(SELECT 1 FROM exchange_links e JOIN readable p ON e.asset_id=p.id AND e.revision=p.revision
        WHERE p.source_id=?1 AND e.path=assets.object_key AND e.stamp=assets.evidence)",[source]).map_err(db)
}

impl Store for Database {
    fn set_unit(
        &self,
        operation: &str,
        c: &shijing_domain::representation::UnitChoice,
    ) -> Result<()> {
        self.write(|tx| super::units::choose(tx, operation, c))
    }
    fn companion(&self, link: &Link, key: &str) -> Result<Option<Vec<u8>>> {
        self.read(|tx| {
            active(tx, link)?;
            permitted(tx, &link.id.0, key)
        })
    }
    fn record(&self, l: &Link, a: &Asset, o: &Observation) -> Result<()> {
        self.write(|tx|{
            active(tx,l)?;
            if l.id!=a.source || detail(tx,&a.id)?!=*a || Format::candidate(&a.key)==Some(Format::Unreal){
                return Err(Error::RevisionConflict)
            }
            let mut f=o.report.facts.clone();
            if let Some(raw)=f.raw {
                f.unit=super::units::inherited(tx,&a.id.0,o.content)?;
                f.axes=shijing_domain::representation::scaled(raw,&f.unit)?;
            }
            let id=&a.id.0;
            let rev=a.rev.0;
            let mut removed=false;
            let kind=if f.kind()=="image" && tx.query_row("SELECT EXISTS(SELECT 1 FROM exchange_links e JOIN readable p
                ON e.asset_id=p.id AND e.revision=p.revision WHERE p.source_id=? AND e.path=? AND e.stamp=?)",
                params![l.id.0,a.key,a.evidence],|r|r.get::<_,bool>(0)).map_err(db)?{"mapImage"}else{f.kind()};
            tx.execute("UPDATE file_history SET content=? WHERE asset_id=? AND revision=?",params![o.content,id,rev]).map_err(db)?;
            tx.execute("INSERT OR REPLACE INTO exchange VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)",
                params![id,rev,REVISION,f.format,f.version,f.status,f.unit,f.basis,
                f.axes[0],f.axes[1],f.axes[2],f.triangles,f.instances,f.slots,f.width,f.height,f.depth,f.alpha,
                f.space,RENDERER,o.cache_key]).map_err(db)?;
            if let Some(raw)=f.raw{
                tx.execute("INSERT INTO raw_extents VALUES(?,?,?,?,?)",params![id,rev,raw[0],raw[1],raw[2]]).map_err(db)?;
            }
            let mut add=tx.prepare("INSERT INTO exchange_links VALUES(?,?,?,?,?,?,?,?)").map_err(db)?;
            for (i,r) in o.references.iter().enumerate(){
                if r.stamp!=permitted(tx,&l.id.0,&r.path)?{return Err(Error::RevisionConflict)}
                add.execute(params![id,rev,i,r.role,r.path,r.stamp,r.digest,r.bytes]).map_err(db)?;
                if let Some(stamp)=&r.stamp{
                    removed|=tx.execute("UPDATE assets SET kind='mapImage' WHERE source_id=? AND object_key=? AND evidence=?
                        AND state='available' AND kind='image'",params![l.id.0,r.path,stamp]).map_err(db)?>0;
                }
            }
            let mut part=tx.prepare("INSERT INTO exchange_parts VALUES(?,?,?,?,?)").map_err(db)?;
            for (i,(role,name)) in f.parts.iter().enumerate(){
                part.execute(params![id,rev,i,role,name]).map_err(db)?;
            }
            tx.execute("UPDATE assets SET kind=?,height_mm=?,components=?,form=coalesce((SELECT form FROM corrections
                WHERE asset_id=? AND evidence=? ORDER BY seq DESC LIMIT 1),'unknown') WHERE id=?",
                params![kind,f.axes[2].filter(|z|*z>0),f.instances.filter(|n|*n>0),id,a.evidence,id]).map_err(db)?;
            tx.execute("INSERT OR REPLACE INTO derivations VALUES(?,?,?,?,?,?)",
                params![id,rev,a.evidence,GENERATOR,o.report.reason,o.image]).map_err(db)?;
            tx.execute("DELETE FROM media WHERE asset_id=? AND origin!='pinned'",[id]).map_err(db)?;
            if let Some(png)=&o.report.png {
                tx.execute("INSERT OR IGNORE INTO media VALUES(?,?,?,?,?,?)",
                    params![id,rev,a.evidence,png,o.report.reason,GENERATOR]).map_err(db)?;
            }
            changed(tx,removed || selection_item(&a.key,&a.kind) && !selection_item(&a.key,kind))?;
            Ok(())
        })
    }
    fn exchange(&self, a: &Asset) -> Result<Option<(Facts, Vec<Dependency>)>> {
        if !Format::candidate(&a.key).is_some_and(|f| f != Format::Unreal) {
            return Ok(None);
        }
        self.read(|tx|{
            if detail(tx,&a.id)?!=*a{return Err(Error::RevisionConflict)}
            let Some(mut f)=tx.query_row("SELECT format,version,status,unit,basis,x_mm,y_mm,z_mm,triangles,
                instances,slots,width,height,depth,alpha,space FROM exchange WHERE asset_id=? AND revision=? AND parser=?",
                params![a.id.0,a.rev.0,REVISION],|r|Ok(Facts{format:r.get(0)?,version:r.get(1)?,status:r.get(2)?,
                    unit:r.get(3)?,basis:r.get(4)?,axes:[r.get(5)?,r.get(6)?,r.get(7)?],triangles:r.get(8)?,
                    instances:r.get(9)?,slots:r.get(10)?,width:r.get(11)?,height:r.get(12)?,depth:r.get(13)?,
                    alpha:r.get(14)?,space:r.get(15)?,raw:None,parts:vec![]})).optional().map_err(db)? else{return Ok(None)};
            let refs=tx.prepare("SELECT role,path,stamp,digest,bytes FROM exchange_links e WHERE asset_id=?1 AND revision=?2
                AND NOT EXISTS(SELECT 1 FROM pack_limits l WHERE l.source_id=?3 AND substr(e.path,1,length(l.path))=l.path)
                AND NOT EXISTS(SELECT 1 FROM assets h WHERE h.source_id=?3 AND h.object_key=e.path AND h.hidden=1 AND h.evidence=e.stamp)
                ORDER BY position").map_err(db)?.query_map(params![a.id.0,a.rev.0,a.source.0],|r|Ok(Dependency{
                    role:r.get(0)?,path:r.get(1)?,stamp:r.get(2)?,digest:r.get(3)?,bytes:r.get(4)?
                })).map_err(db)?.collect::<rusqlite::Result<Vec<_>>>().map_err(db)?;
            f.parts=tx.prepare("SELECT role,label FROM exchange_parts WHERE asset_id=? AND revision=? ORDER BY position")
                .map_err(db)?.query_map(params![a.id.0,a.rev.0],|r|Ok((r.get(0)?,r.get(1)?))).map_err(db)?
                .collect::<rusqlite::Result<_>>().map_err(db)?;
            if f.width.is_some(){
                let roles=tx.prepare("SELECT DISTINCT e.role FROM exchange_links e JOIN readable p
                   ON e.asset_id=p.id AND e.revision=p.revision WHERE p.source_id=? AND e.path=? AND e.stamp=? ORDER BY e.role LIMIT 32")
                   .map_err(db)?.query_map(params![a.source.0,a.key,a.evidence],|r|r.get::<_,String>(0)).map_err(db)?
                   .collect::<rusqlite::Result<Vec<_>>>().map_err(db)?;
                f.parts.extend(roles.into_iter().map(|r|("usage".into(),r)));
            }
            Ok(Some((f,refs)))
        })
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn v19_projection_failure_and_retry() {
        let mut cx = Connection::open_in_memory().unwrap();
        configure(&cx).unwrap();
        migrate(&mut cx, "test", &STEPS[..19]).unwrap();
        cx.execute_batch("INSERT INTO sources VALUES('a',X'01',X'02','active',2);
            INSERT INTO assets(id,source_id,object_key,name,kind,evidence,revision,state)
            VALUES('abc','a','object.uasset','object','staticMesh',X'07',8,'available');
            INSERT INTO packages VALUES('abc',8,X'07',4,'UE5',0,0,'',1,1,1,1,'StaticMesh','StaticMesh',0,0,'matched','/Game/object','relative');
            INSERT INTO package_edges VALUES('abc',0,'/Game/Parent');
            INSERT INTO scenes(id,revision,title,note,project_file) VALUES('s',6,'Prior','Keep',0);
            INSERT INTO entries(scene_id,asset_id,entry_id,ordinal,chosen,reviewed_evidence,note)
            VALUES('s','abc','first',0,1,X'07','memo');").unwrap();
        let mut broken = STEPS[..20].to_vec();
        broken.push("CREATE TABLE invalid(");
        assert!(migrate(&mut cx, "test", &broken).is_err());
        assert_eq!(
            cx.query_row("PRAGMA user_version", [], |r| r.get::<_, u32>(0))
                .unwrap(),
            19
        );
        for _ in 0..2 {
            migrate(&mut cx, "test", STEPS).unwrap();
            let n:i64=cx.query_row("SELECT count(*) FROM representations r JOIN file_history f USING(asset_id,revision)
                JOIN entries e USING(asset_id) JOIN representation_links l USING(asset_id,revision)
                WHERE r.format='ue' AND r.kind='staticMesh' AND r.evidence=e.reviewed_evidence
                AND e.note='memo' AND e.chosen=1 AND l.path='/Game/Parent'",[],|r|r.get(0)).unwrap();
            assert_eq!(n, 1);
        }
        assert!(migrate(&mut cx, "test", &STEPS[..19]).is_err());
        cx.execute("UPDATE assets SET revision=9,state='missing'", [])
            .unwrap();
        assert_eq!(
            cx.query_row("SELECT count(*) FROM representations", [], |r| r
                .get::<_, i64>(0))
                .unwrap(),
            0
        );
        assert_eq!(
            cx.query_row("SELECT count(*) FROM file_history", [], |r| r
                .get::<_, i64>(0))
                .unwrap(),
            2
        );
    }
}

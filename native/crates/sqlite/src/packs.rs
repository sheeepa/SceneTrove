use super::*;
use shijing_application::packs::{CoverStore, Options, Pack};
use std::collections::{BTreeMap, HashSet};

// An old client may address the source only when it really is a single pack.
fn resolve(tx: &Connection, id: &str) -> Result<(String, SourceId)> {
    let mut q = tx
        .prepare(
            "SELECT b.id,b.source_id FROM albums b JOIN sources s ON s.id=b.source_id
        WHERE b.live=1 AND s.state='active' AND (b.id=?1 OR b.source_id=?1) LIMIT 2",
        )
        .map_err(db)?;
    let mut rows = q.query([id]).map_err(db)?;
    let r = rows.next().map_err(db)?.ok_or(Error::NotVisible)?;
    let key = r.get(0).map_err(db)?;
    let source = r.get(1).map_err(db)?;
    if rows.next().map_err(db)?.is_some() {
        return Err(Error::RevisionConflict);
    }
    Ok((key, SourceId(source)))
}

pub(super) fn members(tx: &Connection, spec: &ScopeSpec) -> Result<Option<HashSet<String>>> {
    let Some(packs) = &spec.packs else {
        return Ok(None);
    };
    let mut ids = HashSet::new();
    let mut statement = tx
        .prepare("SELECT asset_id FROM album_members WHERE pack_id=?")
        .map_err(db)?;
    for (id, revision) in packs {
        let found: bool = tx
            .query_row(
                "SELECT EXISTS(SELECT 1 FROM albums b JOIN sources s ON s.id=b.source_id
            WHERE b.id=? AND b.revision=? AND b.live=1 AND s.state='active')",
                params![id, revision],
                |r| r.get(0),
            )
            .map_err(db)?;
        if !found {
            return Err(Error::ScopeChanged);
        }
        let mut rows = statement.query([id]).map_err(db)?;
        while let Some(r) = rows.next().map_err(db)? {
            ids.insert(r.get(0).map_err(db)?);
        }
    }
    Ok(Some(ids))
}

impl CoverStore for Database {
    fn packs(&self) -> Result<(u64, u64, Vec<Pack>)> {
        self.read(|tx|{
            let v=version(tx)?;
            let mut s=tx.prepare("SELECT b.id,b.source_id,b.path,b.label,b.reason,b.uncertain,b.revision,
                coalesce(c.revision,0),c.asset_id IS NOT NULL,a.kind,count(*),count(d.png_digest),b.category,b.collapsed,b.paused
                FROM readable a JOIN album_members m ON m.asset_id=a.id
                JOIN albums b ON b.id=m.pack_id AND b.source_id=a.source_id AND b.live=1
                LEFT JOIN album_covers c ON c.pack_id=b.id
                LEFT JOIN derivations d ON d.asset_id=a.id AND d.evidence=a.evidence AND d.revision=a.revision AND d.generator=?
                GROUP BY b.id,a.kind ORDER BY b.label,b.path,a.kind").map_err(db)?;
            let mut map=BTreeMap::new();
            let mut rows=s.query([shijing_application::media::GENERATOR]).map_err(db)?;
            while let Some(row)=rows.next().map_err(db)?{
                let id:String=row.get(0).map_err(db)?;
                let p=map.entry(id.clone()).or_insert(Pack{
                    id,source:SourceId(row.get(1).map_err(db)?),path:row.get(2).map_err(db)?,name:row.get(3).map_err(db)?,
                    boundary:row.get(4).map_err(db)?,review:row.get(5).map_err(db)?,generation:row.get(6).map_err(db)?,
                    revision:row.get(7).map_err(db)?,pinned:row.get(8).map_err(db)?,total:0,counts:BTreeMap::new(),
                    category:row.get(12).map_err(db)?,hidden:row.get(13).map_err(db)?,paused:row.get(14).map_err(db)?,
                    meshes:0,blueprints:0,images:0});
                let kind:String=row.get(9).map_err(db)?;
                let n:usize=row.get(10).map_err(db)?;
                if kind=="staticMesh"{p.meshes=n;}
                if kind=="blueprint"{p.blueprints=n;}
                if matches!(kind.as_str(),"staticMesh"|"blueprint"|"model"|"image"){p.images+=row.get::<_,usize>(11).map_err(db)?;}
                p.total+=n;
                p.counts.insert(kind,n);
            }
            let mut cards=map.into_values().collect::<Vec<_>>();
            cards.sort_by(|a,b|(&a.name,&a.path,&a.id).cmp(&(&b.name,&b.path,&b.id)));
            Ok((v.scope,v.catalog,cards))
        })
    }
    fn containing(&self, asset: &AssetId) -> Result<String> {
        self.read(|tx| {
            tx.query_row(
                "SELECT b.id FROM readable a JOIN album_members m ON a.id=m.asset_id
            JOIN albums b ON b.id=m.pack_id AND b.source_id=a.source_id AND b.live=1 WHERE a.id=?",
                [&asset.0],
                |r| r.get(0),
            )
            .optional()
            .map_err(db)?
            .ok_or(Error::NotVisible)
        })
    }
    fn choices(&self, key: &str) -> Result<Options> {
        self.read(|tx|{
            let (id,source)=resolve(tx,key)?;
            let pinned=tx.query_row("SELECT c.asset_id,c.evidence,m.asset_id IS NULL FROM album_covers c
                LEFT JOIN album_members m ON m.asset_id=c.asset_id AND m.pack_id=c.pack_id
                WHERE c.pack_id=? AND c.asset_id IS NOT NULL",
                [&id],|r|Ok((AssetId(r.get(0)?),r.get::<_,Vec<u8>>(1)?,r.get::<_,bool>(2)?))).optional().map_err(db)?;
            let stale=pinned.as_ref().is_some_and(|p|p.2);
            let pinned=pinned.filter(|p|!p.2).map(|(a,e,_)|(a,e));
            let candidates=|maps:bool|->Result<Vec<Asset>>{
                let mut rows=tx.prepare("SELECT a.* FROM readable a JOIN derivations d ON d.asset_id=a.id AND d.evidence=a.evidence
                    AND a.revision=d.revision AND d.png_digest IS NOT NULL AND d.generator=?1
                    JOIN album_members m ON m.asset_id=a.id
                    WHERE m.pack_id=?2 AND ((?3 AND a.kind='map') OR (NOT ?3 AND a.kind IN ('staticMesh','blueprint','model','image')))
                    ORDER BY CASE WHEN ?3 AND instr(lower(a.name),'showcase')>0 THEN 0 ELSE 1 END,
                    CASE WHEN ?3 THEN a.object_key ELSE d.png_digest END,a.object_key LIMIT 128").map_err(db)?;
                rows.query_map(params![shijing_application::media::GENERATOR,id,maps],asset).map_err(db)?
                    .collect::<rusqlite::Result<_>>().map_err(db)
            };
            let originals=tx.prepare("SELECT path FROM album_art ar WHERE pack_id=? AND NOT EXISTS(
                    SELECT 1 FROM readable a JOIN albums b ON b.source_id=a.source_id WHERE b.id=ar.pack_id
                    AND a.object_key=ar.path AND a.kind='mapImage') ORDER BY length(path),path LIMIT 12").map_err(db)?
                .query_map([&id],|r|r.get(0)).map_err(db)?.collect::<rusqlite::Result<Vec<_>>>().map_err(db)?;
            Ok(Options{source,pinned,stale,maps:candidates(true)?,models:candidates(false)?,originals})
        })
    }
    fn pin(&self, key: &str, a: Option<&Asset>, expected: u64, op: &str) -> Result<()> {
        self.write(|tx|{
            let (id,source)=resolve(tx,key)?;
            let item=a.map(|v|&v.id.0);
            let rev=a.map(|v|v.rev.0);
            let previous=tx.query_row("SELECT pack_id=? AND asset_id IS ? AND expected=? AND asset_revision IS ?
                FROM album_pins WHERE operation=?",params![id,item,expected,rev,op],|r|r.get::<_,bool>(0)).optional().map_err(db)?;
            if let Some(same)=previous{return if same{Ok(())}else{Err(Error::OperationMismatch)}}
            let current=tx.query_row("SELECT revision FROM album_covers WHERE pack_id=?", [&id],|r|r.get::<_,u64>(0))
                .optional().map_err(db)?.unwrap_or(0);
            if expected!=current{return Err(Error::RevisionConflict)}
            if let Some(asset)=a && (asset.source!=source || detail(tx,&asset.id)?!=*asset ||
                !tx.query_row("SELECT EXISTS(SELECT 1 FROM album_members WHERE asset_id=? AND pack_id=?)",
                   params![asset.id.0,id],|r|r.get::<_,bool>(0)).map_err(db)?){return Err(Error::RevisionConflict)}
            tx.execute("INSERT OR REPLACE INTO album_covers VALUES(?,?,?,?)",
                params![id,item,a.map(|v|&v.evidence),current+1]).map_err(db)?;
            tx.execute("INSERT INTO album_pins VALUES(?,?,?,?,?)",params![op,id,item,expected,rev]).map_err(db)?;
            changed(tx,false)
        })
    }
}

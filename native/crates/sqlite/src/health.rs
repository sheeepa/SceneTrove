//! One consistent read at a given scope. Never load image bytes just to count them.
use super::*;
use shijing_application::{
    health::{Health, HealthRead},
    media::GENERATOR,
    packages::PARSER,
};
use std::collections::{HashMap, HashSet};
impl HealthRead for Database {
    fn health(&self, id: &SourceId) -> Result<(u64, u64, Health)> {
        self.read(|tx|{
            let v=version(tx)?;
            if !tx.query_row("SELECT EXISTS(SELECT 1 FROM sources WHERE id=? AND state='active')",[&id.0],
                |r|r.get::<_,bool>(0)).map_err(db)?{return Err(Error::NotVisible)}
            let mut stats=Health::default();
            let mut problems=tx.prepare("SELECT problem,count(*) FROM discovered WHERE source_id=? AND problem IS NOT NULL GROUP BY problem").map_err(db)?;
            for row in problems.query_map([&id.0],|r|Ok((r.get::<_,String>(0)?,r.get::<_,usize>(1)?))).map_err(db)?{
                let (why,n)=row.map_err(db)?;
                if why=="missing" {stats.absent+=n;}
                else if matches!(why.as_str(),"blockedFile"|"badHeader"){stats.discovered+=n;stats.unknown+=n;}
                else {stats.skipped+=n;}
                stats.reasons.insert(why,n);
            }
            let mut entries=tx.prepare("SELECT a.object_key,a.kind,coalesce(p.status,f.status),coalesce(p.engine,f.format),p.candidate,p.mount,d.reason,d.png_digest IS NOT NULL,m.physical
                FROM readable a LEFT JOIN album_members m ON m.asset_id=a.id LEFT JOIN packages p ON p.asset_id=a.id AND p.evidence=a.evidence AND p.revision=a.revision AND p.parser=?
                LEFT JOIN exchange f ON f.asset_id=a.id AND f.revision=a.revision
                LEFT JOIN derivations d ON d.asset_id=a.id AND d.evidence=a.evidence AND d.revision=a.revision AND d.generator=?
                WHERE a.source_id=?").map_err(db)?;
            let mut iter=entries.query(params![PARSER,GENERATOR,id.0]).map_err(db)?;
            let mut mounts=HashMap::new();
            while let Some(row)=iter.next().map_err(db)?{
                let value=|i:usize|row.get::<_,Option<String>>(i).map_err(db).map(|v|v.unwrap_or_default());
                let (key,kind,status,engine,target,mount,reason)=(value(0)?,value(1)?,value(2)?,value(3)?,value(4)?,value(5)?,value(6)?);
                let preview=row.get::<_,bool>(7).map_err(db)?;
                let selectable=selection_item(&key,&kind);
                stats.visible+=1;stats.discovered+=1;
                stats.previews+=usize::from(preview);
                stats.selectable+=usize::from(selectable);
                stats.pending+=usize::from(status.is_empty()||reason.is_empty());
                match status.as_str(){
                    "matched"|"ready"=>stats.matched+=1,
                    "levelOwned"=>stats.level_owned+=1,
                    ""=>(),
                    _=>{stats.unknown+=1;*stats.reasons.entry(status).or_default()+=1}
                }
                if !preview && !reason.is_empty(){*stats.reasons.entry(reason).or_default()+=1}
                if mount=="conflict"{stats.conflict+=1;}
                else if shijing_domain::representation::Format::candidate(&key)==Some(shijing_domain::representation::Format::Unreal) && !matches!(mount.as_str(),"matched"|"relative"){stats.uncertain_mount+=1;}
                if !target.is_empty(){*mounts.entry((value(8)?,target.to_lowercase())).or_insert(0usize)+=1;}
                let g=stats.groups.entry((engine,kind)).or_default();
                g.files+=1;g.previews+=usize::from(preview);g.selectable+=usize::from(selectable);
            }
            stats.conflict+=mounts.values().filter(|&&n|n>1).sum::<usize>();
            let mut unresolved=HashSet::new();
            let mut edges=tx.prepare("SELECT e.asset_id,e.path,coalesce(m.physical,'') FROM package_edges e LEFT JOIN album_members m ON m.asset_id=e.asset_id JOIN packages p ON p.asset_id=e.asset_id
                JOIN readable a ON a.id=p.asset_id AND a.evidence=p.evidence AND a.revision=p.revision
                WHERE a.source_id=? AND p.parser=? AND e.soft=0 AND e.path LIKE '/Game/%'").map_err(db)?;
            for edge in edges.query_map(params![id.0,PARSER],|r|Ok((r.get::<_,String>(0)?,r.get::<_,String>(1)?,r.get::<_,String>(2)?))).map_err(db)?{
                let (item,path,physical)=edge.map_err(db)?;
                if mounts.get(&(physical,path.to_lowercase()))!=Some(&1){unresolved.insert(item);}
            }
            stats.unresolved=unresolved.len();
            stats.stale=tx.query_row("SELECT count(*) FROM corrections c JOIN assets a ON a.id=c.asset_id
                WHERE a.source_id=? AND a.hidden=0 AND c.note IS NOT NULL AND
                c.seq=(SELECT max(x.seq) FROM corrections x WHERE x.asset_id=c.asset_id) AND
                (a.evidence!=c.evidence OR a.state!='available')",[&id.0],|r|r.get(0)).map_err(db)?;
            Ok((v.scope,v.catalog,stats))
        })
    }
}

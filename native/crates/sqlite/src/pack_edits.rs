use super::*;
use shijing_application::pack_edits::{Effect, Limits, Management, Panel, Request, Rule};
use shijing_domain::pack_tree::{Root, enclosing, leaf, parent};
use std::collections::{BTreeMap, BTreeSet};

fn policy(tx: &Connection, src: &str) -> Result<(String, bool, u64, String)> {
    tx.query_row(
        "SELECT p.head,p.watch,s.revision,l.phase FROM sources s JOIN links l ON s.id=l.source_id
         JOIN pack_policy p ON p.source_id=s.id WHERE s.id=? AND s.state='active'",
        [src],
        |r| Ok((r.get(0)?, r.get(1)?, r.get(2)?, r.get(3)?)),
    )
    .optional()
    .map_err(db)?
    .ok_or(Error::NotVisible)
}

pub(super) fn rules(tx: &Connection, src: &str) -> Result<Vec<Rule>> {
    tx.prepare("SELECT action,path,value,anchor,peer FROM pack_rules WHERE op=(SELECT head FROM pack_policy WHERE source_id=?)
        ORDER BY action,path").map_err(db)?.query_map([src],|r|Ok(Rule{
            action:r.get(0)?,path:r.get(1)?,value:r.get(2)?,anchor:r.get(3)?,peer:r.get(4)?,
        })).map_err(db)?.collect::<rusqlite::Result<_>>().map_err(db)
}

pub(super) fn limits(tx: &Connection, src: &str) -> Result<Limits> {
    let mut out = Limits {
        watch: tx
            .query_row(
                "SELECT watch FROM pack_policy WHERE source_id=?",
                [src],
                |r| r.get(0),
            )
            .optional()
            .map_err(db)?
            .unwrap_or(false),
        ..Default::default()
    };
    for rule in rules(tx, src)? {
        match rule.action.as_str() {
            "pause" => out.held.push(rule.path),
            "exclude" => out.excluded.push(rule.path),
            _ => {}
        }
    }
    Ok(out)
}

pub(super) struct Overlay {
    values: BTreeMap<String, BTreeMap<String, String>>,
    stale: BTreeSet<String>,
    source: String,
}

impl Overlay {
    pub(super) fn new(rules: Vec<Rule>, anchors: &BTreeMap<String, Vec<u8>>, source: &str) -> Self {
        let mut view = Self {
            values: BTreeMap::new(),
            stale: BTreeSet::new(),
            source: source.into(),
        };
        let by_identity = anchors
            .iter()
            .map(|(k, v)| (v, k))
            .collect::<BTreeMap<_, _>>();
        for mut r in rules {
            // Presentation decisions follow an identified directory through a rename.
            // Pauses and exclusions remain conservative path constraints.
            if !matches!(r.action.as_str(), "pause" | "exclude" | "single") {
                if let Some(actual) = by_identity.get(&r.anchor) {
                    r.path = (*actual).clone();
                }
                if r.action == "merge"
                    && let Some(actual) = by_identity.get(&r.peer)
                {
                    r.value = (*actual).clone();
                }
            }
            if !matches!(r.action.as_str(), "pause" | "exclude" | "single")
                && (anchors.get(&r.path) != Some(&r.anchor)
                    || (r.action == "merge" && anchors.get(&r.value) != Some(&r.peer)))
            {
                view.stale.insert(r.path);
                continue;
            }
            view.values
                .entry(r.action)
                .or_default()
                .insert(r.path, r.value);
        }
        view
    }
    pub(super) fn get(&self, action: &str, path: &str) -> Option<&str> {
        self.values.get(action)?.get(path).map(String::as_str)
    }
    pub(super) fn apply(&self, key: &str, mut r: Root) -> Root {
        let mut display = r.prefix.as_str();
        let mut dir = parent(key);
        loop {
            if self.get("root", dir).is_some()
                || (self.get("split", dir).is_some() && dir.len() >= r.prefix.len())
            {
                display = dir;
                break;
            }
            if dir.is_empty() {
                break;
            }
            dir = enclosing(dir);
        }
        if self.get("single", "").is_some() {
            display = "";
        } else {
            let mut seen = BTreeSet::new();
            while let Some(next) = self.get("merge", display) {
                if !seen.insert(display) {
                    r.uncertain = true;
                    break;
                }
                display = next;
            }
        }
        if display != r.prefix
            || self.get("single", "").is_some()
            || self.get("root", display).is_some()
        {
            r.reason = "manual";
            let name = if leaf(display).eq_ignore_ascii_case("Content") {
                leaf(enclosing(display))
            } else {
                leaf(display)
            };
            r.label = if name.is_empty() {
                self.source.clone()
            } else {
                name.to_owned()
            };
        }
        if let Some(name) = self.get("rename", display) {
            r.label = name.to_owned();
        }
        r.uncertain |= self.stale.contains(display);
        r.prefix = display.to_owned();
        r
    }
}

fn count(tx: &Connection, src: &str) -> Result<u64> {
    tx.query_row(
        "SELECT count(*) FROM albums WHERE source_id=? AND live=1",
        [src],
        |r| r.get(0),
    )
    .map_err(db)
}
fn directory(tx: &Connection, src: &str, path: &str) -> Result<Vec<u8>> {
    tx.query_row(
        "SELECT identity FROM scan_markers WHERE source_id=? AND path=? AND kind='dir'",
        params![src, path],
        |r| r.get(0),
    )
    .optional()
    .map_err(db)?
    .ok_or(Error::RevisionConflict)
}

fn modify(tx: &Connection, q: &Request, op: &str, old: &str) -> Result<bool> {
    let src = &q.source.0;
    let mut current = rules(tx, src)?;
    let action = q.action.as_str();
    let was_excluded = current
        .iter()
        .filter(|r| r.action == "exclude")
        .map(|r| r.path.clone())
        .collect::<BTreeSet<_>>();
    if action == "undo" {
        let previous: String = tx
            .query_row(
                "SELECT previous FROM pack_edits WHERE source_id=? AND op=?",
                params![src, old],
                |r| r.get(0),
            )
            .optional()
            .map_err(db)?
            .ok_or(Error::RevisionConflict)?;
        tx.execute(
            "UPDATE pack_policy SET head=? WHERE source_id=?",
            params![previous, src],
        )
        .map_err(db)?;
    } else if action == "watch" || action == "manual" {
        tx.execute(
            "UPDATE pack_policy SET watch=? WHERE source_id=?",
            params![action == "watch", src],
        )
        .map_err(db)?;
    } else {
        let remove = match action {
            "resume" => Some("pause"),
            "show" => Some("hide"),
            "restore" => Some("exclude"),
            "type" if q.value.is_empty() => Some("type"),
            _ => None,
        };
        if action == "automatic" || action == "single" {
            current.retain(|r| matches!(r.action.as_str(), "exclude" | "pause"));
        } else if matches!(action, "split" | "root") {
            current.retain(|r| r.action != "single");
        }
        let previous = current.len();
        current.retain(|r| r.action != remove.unwrap_or(action) || r.path != q.path);
        if remove.is_some() && current.len() == previous && action != "type" {
            return Err(Error::RevisionConflict);
        }
        if action != "automatic" && remove.is_none() {
            let anchor = if action == "single" {
                vec![]
            } else {
                directory(tx, src, &q.path)?
            };
            let mut peer = vec![];
            if action == "merge" {
                for key in [&q.path, &q.value] {
                    if !tx.query_row("SELECT EXISTS(SELECT 1 FROM albums WHERE source_id=? AND path=? AND live=1)",
                        params![src,key],|r|r.get::<_,bool>(0)).map_err(db)?{return Err(Error::RevisionConflict)}
                }
                peer = directory(tx, src, &q.value)?;
            }
            if current.len() >= 1024 {
                return Err(Error::Blocked);
            }
            current.push(Rule {
                action: action.into(),
                path: q.path.clone(),
                value: q.value.clone(),
                anchor,
                peer,
            });
        }
        let mut put = tx
            .prepare("INSERT INTO pack_rules VALUES(?,?,?,?,?,?)")
            .map_err(db)?;
        for rule in &current {
            put.execute(params![
                op,
                rule.action,
                rule.path,
                rule.value,
                rule.anchor,
                rule.peer
            ])
            .map_err(db)?;
        }
        tx.execute(
            "UPDATE pack_policy SET head=? WHERE source_id=?",
            params![op, src],
        )
        .map_err(db)?;
    }
    let new = rules(tx, src)?;
    let excluded = new
        .iter()
        .filter(|r| r.action == "exclude")
        .map(|r| r.path.clone())
        .collect::<BTreeSet<_>>();
    for path in excluded.difference(&was_excluded) {
        // A restored directory must be read again before its files become visible.
        tx.execute("UPDATE assets SET state='review',revision=revision+1 WHERE source_id=?1 AND state='available'
            AND substr(object_key,1,length(?2))=?2",params![src,path]).map_err(db)?;
    }
    let recheck = action == "resume" || action == "undo" || excluded != was_excluded;
    Ok(recheck)
}

fn apply(tx: &Connection, q: &Request, op: &str, body: &[u8]) -> Result<Effect> {
    let src = &q.source.0;
    let (head, _, revision, phase) = policy(tx, src)?;
    if let Some((same,receipt))=tx.query_row("SELECT request=?2,before_count,after_count,affected,plans,recheck FROM pack_edits WHERE op=?1",
        params![op,body],|r|Ok((r.get::<_,bool>(0)?,Effect{before:r.get(1)?,after:r.get(2)?,affected:r.get(3)?,plans:r.get(4)?,recheck:r.get(5)?})))
        .optional().map_err(db)?{return if same{Ok(receipt)}else{Err(Error::OperationMismatch)}}
    if phase == "scanning" {
        return Err(Error::Busy);
    }
    if revision != q.revision || version(tx)?.catalog != q.catalog {
        return Err(Error::RevisionConflict);
    }
    if phase != "complete"
        && !matches!(
            q.action.as_str(),
            "single" | "manual" | "watch" | "automatic" | "restore" | "resume" | "undo"
        )
    {
        return Err(Error::Blocked);
    }
    let before = count(tx, src)?;
    let (affected,plans)=tx.query_row("SELECT count(DISTINCT a.id),count(DISTINCT e.scene_id)
        FROM readable a LEFT JOIN entries e ON e.asset_id=a.id
        WHERE a.source_id=?1 AND (substr(a.object_key,1,length(?2))=?2 OR (?3='merge' AND substr(a.object_key,1,length(?4))=?4))",
        params![src,q.path,q.action,q.value],|r|Ok((r.get(0)?,r.get(1)?))).map_err(db)?;
    tx.execute(
        "INSERT INTO pack_edits(op,source_id,previous,request) VALUES(?,?,?,?)",
        params![op, src, head, body],
    )
    .map_err(db)?;
    let recheck = modify(tx, q, op, &head)?;
    if !matches!(q.action.as_str(), "watch" | "manual") {
        super::exchange::invalidate(tx, src)?;
        super::exchange::unbound(tx, src)?;
        super::albums::publish(tx, src)?;
    }
    let after = count(tx, src)?;
    tx.execute("UPDATE pack_edits SET before_count=?,after_count=?,affected=?,plans=?,recheck=? WHERE op=?",
        params![before,after,affected,plans,recheck,op]).map_err(db)?;
    tx.execute("UPDATE sources SET revision=revision+1 WHERE id=?", [src])
        .map_err(db)?;
    changed(tx, recheck)?;
    Ok(Effect {
        before,
        after,
        affected,
        plans,
        recheck,
    })
}

impl Management for Database {
    fn panel(&self, source: &SourceId) -> Result<Panel> {
        self.read(|tx|{
            let src=&source.0;
            let (head,watch,revision,_)=policy(tx,src)?;
            let folders=tx.prepare("SELECT path FROM scan_markers WHERE source_id=? AND kind='dir' ORDER BY path LIMIT 4096")
                .map_err(db)?.query_map([src],|r|r.get(0)).map_err(db)?.collect::<rusqlite::Result<_>>().map_err(db)?;
            let missing=tx.prepare("SELECT path FROM albums WHERE source_id=? AND live=0 AND path NOT IN
                (SELECT path FROM scan_markers WHERE source_id=? AND kind='dir') ORDER BY path LIMIT 256")
                .map_err(db)?.query_map([src,src],|r|r.get(0)).map_err(db)?.collect::<rusqlite::Result<_>>().map_err(db)?;
            Ok(Panel{source:source.clone(),revision,catalog:version(tx)?.catalog,watch,can_undo:!head.is_empty(),
                rules:rules(tx,src)?,folders,missing})
        })
    }
    fn change(&self, req: &Request, op: &str, body: &[u8], preview: bool) -> Result<Effect> {
        req.validate()?;
        if body.len() > 16384 {
            return Err(Error::Blocked);
        }
        self.write(|tx| {
            if preview {
                tx.execute_batch("SAVEPOINT pack_preview").map_err(db)?;
            }
            let result = apply(tx, req, op, body)?;
            if preview {
                tx.execute_batch("ROLLBACK TO pack_preview; RELEASE pack_preview;")
                    .map_err(db)?;
            }
            Ok(result)
        })
    }
}

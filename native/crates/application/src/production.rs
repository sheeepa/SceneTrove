//! Source-local inspection and per-project policy. This pass never prepares engine writes.
use crate::{
    media::Access, packages::PackageStore, provenance::Register, relations::Relationships,
};
use shijing_domain::{
    Error, Result,
    production::*,
    provenance::Stamp,
    representation::{Facts, Format},
};
use std::{
    collections::{HashMap, HashSet},
    sync::Arc,
};

pub trait Recipes: PackageStore + Register + Relationships {
    fn settings(&self) -> Result<(Stamp, Vec<Preset>)>;
    fn recipe(&self, id: &str, version: u64) -> Result<Preset>;
    fn save_recipe(&self, op: &str, from: &Preset) -> Result<u64>;
    fn recheck(&self, ctx: &Context) -> Result<()>;
}
pub struct Studio {
    pub store: Arc<dyn Recipes>,
    pub disk: Arc<dyn Access>,
    pub normalize: fn(&str) -> Result<String>,
}
impl Studio {
    pub fn assess(&self, ctx: &Context, policy: &Recipe) -> Result<Vec<Check>> {
        ctx.validate()?;
        policy.validate()?;
        self.store.recheck(ctx)?;
        let roots = self.store.list()?.1;
        let mut rows = Vec::new();
        let mut names = HashMap::new();
        let mut clashes = HashSet::new();
        let mut originals = HashMap::new();
        let mut proposals = vec![];
        for (index, p) in ctx.picks.iter().enumerate() {
            let a = self.store.detail(&p.id)?;
            if a.rev.0 != p.revision {
                return Err(Error::RevisionConflict);
            }
            let f = Format::candidate(&a.key).ok_or(Error::Blocked)?;
            let src = roots
                .iter()
                .find(|l| l.id == a.source && l.state == "active" && l.phase == "complete")
                .ok_or(Error::NotVisible)?;
            let grouping = self.store.related(&a.id)?;
            let rights = self.store.rights(&a.id)?;
            let stem = proposed(&a, p, index, policy);
            let mut row = Check {
                asset: a.clone(),
                format: f.name().into(),
                version: String::new(),
                stem,
                role: p.usage.clone(),
                role_source: "manual",
                facts: Facts::default(),
                notes: vec![],
                materials: vec![],
                instances: vec![],
                uses: grouping.uses.len(),
                producer: false,
                dependencies: 0,
                skipped: p.skip,
            };
            if p.skip {
                rows.push(row);
                continue;
            }
            let _held = self.disk.open(src, &a)?;
            if let Some((facts, refs)) = self.store.exchange(&a)? {
                if row.role.is_empty() {
                    let mut explicit = facts
                        .parts
                        .iter()
                        .filter(|(k, _)| k == "usage")
                        .map(|(_, v)| v.as_str())
                        .collect::<Vec<_>>();
                    explicit.sort_unstable();
                    explicit.dedup();
                    if let [known] = explicit.as_slice() {
                        row.role = (*known).into();
                        row.role_source = "binding";
                    } else if explicit.len() > 1 {
                        row.mark("warning", "ambiguous", explicit.len())
                    } else if f.picture()
                        && let Some(suffix) = hint(&a.name)
                    {
                        row.role = suffix.into();
                        row.role_source = "filename";
                        row.mark("suggest", "hint", suffix)
                    } else {
                        row.role_source = "unknown";
                    }
                }
                row.materials = facts
                    .parts
                    .iter()
                    .filter(|(role, _)| role == "material")
                    .map(|v| v.1.clone())
                    .take(64)
                    .collect();
                row.version = facts.version.clone();
                row.dependencies = refs.len();
                let mut bytes = 0u64;
                for part in &refs {
                    let Some(expected) = &part.stamp else {
                        row.mark("block", "missing", part.role.clone());
                        continue;
                    };
                    match self.disk.relative(src, &part.path, expected) {
                        Ok(file) if Some(file.size()) == part.bytes => {
                            bytes = bytes.saturating_add(file.size())
                        }
                        _ => row.mark("block", "stale", part.role.clone()),
                    }
                }
                if bytes > MAX_BYTES {
                    row.mark("block", "budget", bytes)
                }
                if !refs.is_empty() && matches!(f, Format::Fbx | Format::Glb) {
                    row.mark("warning", "adviceOnly", "")
                }
                row.facts = facts;
            } else if let Some(m) = self.store.metadata(&a)? {
                let g = m.geometry();
                row.dependencies = m.hard.len() + m.soft.len();
                row.version = m.engine.clone();
                row.facts = Facts {
                    axes: g.axes,
                    slots: g.slots,
                    triangles: g.triangles,
                    status: m.status.clone(),
                    ..Default::default()
                };
                if m.mount == "conflict" {
                    row.mark("block", "mount", "")
                } else if !matches!(m.mount.as_str(), "matched" | "relative") {
                    row.mark("unknown", "mount", "")
                }
                if m.scripts {
                    row.mark("warning", "scripted", "")
                }
                if !m.soft.is_empty() {
                    row.mark("unknown", "soft", m.soft.len())
                }
                if g.lods.is_none() {
                    row.mark("unknown", "lod", "")
                }
                if m.exported == "StaticMesh" && g.slots.is_none() {
                    row.mark("unknown", "slotMapping", "")
                }
            } else {
                row.mark("block", "pending", "")
            }
            if grouping.truncated {
                row.mark("unknown", "partial", "")
            }
            for edge in grouping.items.iter().filter(|e| e.kind == "unresolved") {
                row.mark(
                    if edge.role == "hard" {
                        "block"
                    } else {
                        "unknown"
                    },
                    "missing",
                    edge.role.clone(),
                );
            }
            if rights.stamp != ctx.stamp || grouping.stamp != ctx.stamp {
                return Err(Error::RevisionConflict);
            }
            row.analyze(policy, &rights.rights);
            if grouping.truncated && row.dependencies != 0 {
                row.mark("block", "partial", "")
            }
            for edge in grouping.items.iter().filter(|v| v.kind == "input") {
                if let Some(other) = edge.other.as_ref() {
                    let linked = self.store.rights(&other.id)?;
                    if linked.stamp != ctx.stamp {
                        return Err(Error::RevisionConflict);
                    }
                    if linked.rights.conflicts()
                        || linked
                            .rights
                            .current()
                            .is_some_and(|r| r.uses.as_bytes()[1] == b'-')
                    {
                        row.mark("block", "linkedRights", edge.role.clone());
                    }
                }
            }
            if !(self.normalize)(&row.stem).is_ok_and(|name| safe_stem(&name)) {
                row.mark("block", "name", row.stem.clone())
            }
            let ext = a
                .key
                .rsplit_once('.')
                .ok_or(Error::Blocked)?
                .1
                .to_ascii_lowercase();
            let output = (self.normalize)(&format!("{}.{ext}", row.stem))?;
            let old = (self.normalize)(&format!("{}.{ext}", a.name))?;
            if let Some(other) = names.insert(output.clone(), index) {
                clashes.extend([index, other]);
            }
            originals.entry(old).or_insert(index);
            proposals.push((index, output));
            rows.push(row)
        }
        for (i, name) in proposals {
            if let Some(j) = originals.get(&name)
                && *j != i
            {
                rows[i].mark("warning", "interchange", j + 1);
            }
        }
        for i in clashes {
            rows[i].mark("block", "conflict", "");
        }
        self.store.recheck(ctx)?;
        Ok(rows)
    }
}

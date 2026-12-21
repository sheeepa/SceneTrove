//! No filesystem or engine authority. Review only closed, source-local reference graphs.
use crate::{AssetId, Error, Result};
use std::collections::{BTreeMap, BTreeSet, VecDeque};

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Part {
    pub bytes: u64,
    pub digest: [u8; 32],
}
pub type Parts = BTreeMap<String, Part>;

#[derive(Clone, Debug, PartialEq, Eq)]
pub enum Class {
    StaticMesh,
    Texture,
    Material,
    Actor {
        generated: String,
        parent: Option<String>,
        base: String,
    },
    Standalone {
        registered: bool,
    },
    Unknown,
}
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Edge {
    Hard,
    Soft,
}
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Package {
    pub tag: String,
    pub class: Class,
    pub parts: Parts,
    pub complete: bool,
    pub edges: Vec<(Edge, String)>,
    pub modules: Vec<String>,
    pub engine: (u8, u8),
}
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct SourceGraph {
    pub asset: AssetId,
    pub identity: String,
    pub revision: u64,
    pub entry: String,
    pub packages: BTreeMap<String, Package>,
}
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Target {
    pub identity: String,
    pub descriptor: [u8; 32],
    pub engine: (u8, u8),
    pub content_id: String,
    pub existing: BTreeMap<String, Parts>,
    pub closed: bool,
}
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Input {
    pub target: Target,
    pub sources: Vec<SourceGraph>,
    pub scene: String,
    pub revision: u64,
}
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum Reason {
    Identity,
    WrongVersion,
    UnknownModule,
    UnknownClass,
    Parent,
    ParentCycle,
    InvalidPath,
    MissingHard,
    MissingSoft,
    Truncated,
    Part,
    Conflict,
    Overflow,
    TargetOpen,
}
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Issue {
    pub reason: Reason,
    pub chain: Vec<String>,
}
#[derive(Clone)]
pub struct CheckedPlan {
    facts: Input,
    additions: BTreeMap<String, Parts>,
    reused: BTreeSet<String>,
    pub traces: BTreeMap<String, Vec<String>>,
    validation: BTreeSet<String>,
    pub costs: BTreeMap<Vec<AssetId>, u64>,
    total: u64,
}
impl CheckedPlan {
    pub fn validation(&self) -> &BTreeSet<String> {
        &self.validation
    }
    pub fn bytes(&self) -> u64 {
        self.total
    }
    pub fn files(&self) -> usize {
        self.additions.values().map(|v| v.len()).sum()
    }
    pub fn additions(&self) -> &BTreeMap<String, Parts> {
        &self.additions
    }
    pub fn reused(&self) -> &BTreeSet<String> {
        &self.reused
    }
    pub fn compare(&self, now: &Input) -> Result<()> {
        if &self.facts != now {
            return Err(Error::RevisionConflict);
        }
        Ok(())
    }
    pub fn static_only(&self, now: &Input) -> Result<()> {
        self.compare(now)?;
        if !self.validation.is_empty() {
            return Err(Error::Blocked);
        }
        Ok(())
    }
}
fn valid(path: &str) -> bool {
    path.starts_with("/Game/")
        && path.len() <= 512
        && path[6..]
            .split('/')
            .all(|s| !s.is_empty() && s.chars().all(|c| c.is_alphanumeric() || c == '_'))
}
pub fn known_module(s: &str) -> bool {
    matches!(s, "Engine" | "CoreUObject")
}
fn actor<'a>(graph: &'a SourceGraph, key: &'a str) -> std::result::Result<(), Reason> {
    let mut seen = BTreeSet::new();
    let mut name = key;
    let mut expected = None;
    loop {
        if !seen.insert(name) {
            return Err(Reason::ParentCycle);
        }
        let p = graph.packages.get(name).ok_or(Reason::Parent)?;
        let Class::Actor {
            generated,
            parent,
            base,
        } = &p.class
        else {
            return Err(Reason::Parent);
        };
        let object = name.rsplit('/').next().ok_or(Reason::Parent)?;
        if !matches!(base.as_str(), "Actor" | "StaticMeshActor")
            || expected.is_some_and(|e| e != base)
            || generated != &format!("{name}.{object}_C")
        {
            return Err(Reason::Parent);
        }
        let Some(next) = parent else { break };
        if !p
            .edges
            .iter()
            .any(|(kind, to)| *kind == Edge::Hard && to == next)
        {
            return Err(Reason::Parent);
        }
        name = next;
        expected = Some(base);
    }
    Ok(())
}

/// Facts-only projection. A descriptor cannot prove whether a project is open.
pub struct StaticCost {
    pub bytes: u64,
    pub files: usize,
    pub reused: usize,
    pub validation: Vec<String>,
    pub shared: u64,
}
pub fn inspect(input: Input) -> std::result::Result<StaticCost, Issue> {
    let result = evaluate(input, true, false)?;
    Ok(StaticCost {
        bytes: result.bytes(),
        files: result.files(),
        reused: result.reused().len(),
        validation: result.validation().iter().cloned().collect(),
        shared: result
            .costs
            .iter()
            .filter(|(ids, _)| ids.len() > 1)
            .map(|(_, bytes)| bytes)
            .sum(),
    })
}
pub fn check(input: Input) -> std::result::Result<CheckedPlan, Issue> {
    evaluate(input, false, false)
}
/// Assess eligibility for a bounded verification only. Existing static and publication
/// callers retain their strict module and version checks.
pub fn proposal(input: Input) -> std::result::Result<CheckedPlan, Issue> {
    evaluate(input, false, true)
}
pub fn verifiable_module(name: &str) -> bool {
    known_module(name)
        || matches!(
            name,
            "UnrealEd"
                | "NavigationSystem"
                | "Landscape"
                | "BlueprintGraph"
                | "ClothingSystemRuntime"
                | "ClothingSystemRuntimeNv"
                | "ClothingSystemRuntimeCommon"
        )
}
fn evaluate(
    input: Input,
    read_only: bool,
    proposal: bool,
) -> std::result::Result<CheckedPlan, Issue> {
    let fail = |reason| Issue {
        reason,
        chain: vec![],
    };
    let t = &input.target;
    if !read_only && !t.closed {
        return Err(fail(Reason::TargetOpen));
    }
    if t.identity.is_empty()
        || t.content_id.is_empty()
        || t.descriptor == [0; 32]
        || input.scene.is_empty()
        || input.revision == 0
        || input.sources.is_empty()
    {
        return Err(fail(Reason::Identity));
    }
    if (!read_only && t.engine != (5, 9)) || (read_only && !matches!(t.engine, (5, 0..=9))) {
        return Err(fail(Reason::WrongVersion));
    }
    let mut additions = BTreeMap::new();
    let mut reused = BTreeSet::new();
    let mut owners: BTreeMap<String, Vec<AssetId>> = BTreeMap::new();
    let mut traces = BTreeMap::new();
    let mut validation = BTreeSet::new();
    let mut ids = BTreeSet::new();
    let mut names = BTreeMap::new();
    for g in &input.sources {
        if !ids.insert(&g.asset) || g.identity.is_empty() || g.revision == 0 {
            return Err(fail(Reason::Identity));
        }
        let mut seen = BTreeSet::new();
        let mut todo = VecDeque::from([(Edge::Hard, vec![g.entry.clone()])]);
        while let Some((kind, chain)) = todo.pop_front() {
            let issue = |reason| Issue {
                reason,
                chain: chain.clone(),
            };
            if chain.len() > 128 || seen.len() > 16_384 {
                return Err(issue(Reason::Truncated));
            }
            let path = chain.last().expect("nonempty path");
            if !valid(path) {
                return Err(issue(Reason::InvalidPath));
            }
            let Some(p) = g.packages.get(path) else {
                if proposal && kind == Edge::Soft {
                    return Err(issue(Reason::MissingSoft));
                }
                if kind == Edge::Soft {
                    validation.insert(format!("软引用末端 {path}"));
                    continue;
                }
                return Err(issue(Reason::MissingHard));
            };
            if !seen.insert(path.clone()) {
                continue;
            }
            if let Some(old) = names.insert(path.to_lowercase(), path.clone())
                && old != *path
            {
                return Err(issue(Reason::Conflict));
            }
            if p.tag != *path {
                return Err(issue(Reason::Identity));
            }
            if !p.complete {
                return Err(issue(Reason::Truncated));
            }
            if proposal && matches!(p.engine, (4, 21..=27)) {
                validation.insert(format!("需验证跨代加载 {path}"));
            } else if p.engine > t.engine || p.engine.0 != 5 {
                return Err(issue(Reason::WrongVersion));
            }
            if p.modules.is_empty() {
                return Err(issue(Reason::UnknownModule));
            }
            for m in &p.modules {
                if !known_module(m) {
                    if !proposal || !verifiable_module(m) {
                        return Err(issue(Reason::UnknownModule));
                    }
                    validation.insert(format!("需核实本机模块 {m}"));
                }
            }
            match &p.class {
                Class::Unknown | Class::Standalone { registered: false } => {
                    return Err(issue(Reason::UnknownClass));
                }
                Class::Actor { .. } => {
                    actor(g, path).map_err(issue)?;
                    validation.insert(format!("组合蓝图 {path}"));
                }
                Class::StaticMesh => (),
                _ if *path == g.entry => {
                    validation.insert(format!("独立类型 {path}"));
                }
                _ => (),
            }
            if !p.parts.contains_key("uasset")
                || p.parts.iter().any(|(ext, f)| {
                    !matches!(
                        ext.as_str(),
                        "uasset" | "uexp" | "ubulk" | "uptnl" | "upayload"
                    ) || f.bytes == 0
                        || f.digest == [0; 32]
                })
            {
                return Err(issue(Reason::Part));
            }
            if t.existing
                .keys()
                .any(|k| k != path && k.to_lowercase() == path.to_lowercase())
            {
                return Err(issue(Reason::Conflict));
            }
            if let Some(existing) = t.existing.get(path) {
                if existing != &p.parts {
                    return Err(issue(Reason::Conflict));
                }
                reused.insert(path.clone());
            } else {
                if let Some(old) = additions.insert(path.clone(), p.parts.clone())
                    && old != p.parts
                {
                    return Err(issue(Reason::Conflict));
                }
                owners
                    .entry(path.clone())
                    .or_default()
                    .push(g.asset.clone());
            }
            traces.entry(path.clone()).or_insert_with(|| chain.clone());
            for (edge, next) in &p.edges {
                if todo.len() > 32768 {
                    return Err(issue(Reason::Truncated));
                }
                let mut child = chain.clone();
                child.push(next.clone());
                todo.push_back((*edge, child));
            }
        }
    }
    let mut total = 0u64;
    let mut costs = BTreeMap::new();
    for (key, parts) in &additions {
        for part in parts.values() {
            total = total
                .checked_add(part.bytes)
                .ok_or_else(|| fail(Reason::Overflow))?;
            *costs.entry(owners[key].clone()).or_insert(0) += part.bytes;
        }
    }
    Ok(CheckedPlan {
        facts: input,
        additions,
        reused,
        traces,
        validation,
        costs,
        total,
    })
}

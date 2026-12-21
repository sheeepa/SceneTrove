//! One dependency graph shared with inspection. Prospects, including successful ones, grant no writes.
use crate::{
    encoding::Fingerprint,
    inspection::{Evidence, ReadOnly, why},
    selection::Selection,
    targets::{Project, Targets},
};
use shijing_domain::{
    Error, Result,
    binding::Digest,
    transfer::{self, CheckedPlan, Parts},
};
use std::sync::Arc;

pub struct Planner {
    pub targets: Arc<Targets>,
    pub hash: Fingerprint,
    pub gate: crate::qualification::Gate,
    pub checks: crate::verification::Checks,
}
pub struct Draft {
    pub target: Project,
    pub evidence: Evidence,
    pub seal: Digest,
    pub plan: Option<CheckedPlan>,
    pub issues: Vec<String>,
    pub needs: Vec<String>,
    pub peak: u64,
    pub shared: u64,
    pub qualification: Option<crate::qualification::Qualification>,
    pub receipt: Option<crate::verification::Observed>,
}

struct Fields(Vec<u8>);
impl Fields {
    fn value(&mut self, data: impl AsRef<[u8]>) {
        let raw = data.as_ref();
        self.0.extend((raw.len() as u64).to_le_bytes());
        self.0.extend(raw);
    }
    fn number(&mut self, n: u64) {
        self.value(n.to_le_bytes());
    }
    fn group(&mut self, values: &[String]) {
        self.number(values.len() as u64);
        for v in values {
            self.value(v);
        }
    }
    fn parts(&mut self, parts: &Parts) {
        self.number(parts.len() as u64);
        for (ext, part) in parts {
            self.value(ext);
            self.number(part.bytes);
            self.value(part.digest);
        }
    }
}

fn signature(target: &Project, c: &Evidence, hash: Fingerprint) -> Result<Digest> {
    let mut buf = Fields(Vec::new());
    buf.value("isolated-import-1");
    buf.value(&target.id);
    buf.value(&target.identity);
    buf.value(target.activity);
    buf.value(&target.descriptor);
    buf.value(target.facts.digest);
    buf.value(&target.facts.origin.chain);
    buf.value(&target.facts.content);
    buf.value(&c.input.scene);
    buf.number(c.input.revision);
    buf.number(c.version.catalog);
    buf.number(c.version.scope);
    buf.number(c.input.sources.len() as u64);
    for graph in &c.input.sources {
        buf.value(&graph.asset.0);
        buf.value(&graph.identity);
        buf.number(graph.revision);
        buf.value(&graph.entry);
        let link = c
            .links
            .iter()
            .find(|l| l.id.0 == graph.identity)
            .ok_or(Error::NotVisible)?;
        buf.value(&link.origin.chain);
        buf.value(&link.root);
    }
    buf.number(c.ledger.len() as u64);
    for f in &c.ledger {
        buf.value(&f.asset.id.0);
        buf.value(&f.asset.evidence);
        buf.number(f.asset.rev.0);
        for key in [
            &f.source.0,
            &f.key,
            &f.package,
            &f.class,
            &f.engine,
            &f.mount,
            &f.metadata.registered,
        ] {
            buf.value(key);
        }
        buf.group(&f.warnings);
        buf.group(&f.hard);
        buf.group(&f.soft);
        buf.number(f.metadata.tags.len() as u64);
        for (key, value) in &f.metadata.tags {
            buf.value(key);
            buf.value(value);
        }
        buf.parts(&f.source_files);
        buf.parts(&f.target_files);
    }
    buf.group(&c.issues);
    hash(&buf.0)
}

impl Planner {
    pub fn plan(
        &self,
        reader: &ReadOnly,
        select: &Selection,
        id: &str,
        scene: &str,
        rev: u64,
    ) -> Result<Draft> {
        let target = self.targets.closed(id)?;
        let mut evidence = reader.gather(select, scene, rev, &target.descriptor)?;
        let current = self.targets.closed(id)?;
        if target.identity != current.identity
            || target.activity != current.activity
            || target.facts != evidence.info
        {
            return Err(Error::RevisionConflict);
        }
        evidence.input.target.closed = true;
        evidence.input.target.identity = target.identity.clone();
        let mut seal = signature(&target, &evidence, self.hash)?;
        let mut issues = evidence.issues.clone();
        let mut needs = Vec::new();
        let mut peak = 0;
        let mut shared = 0;
        let plan = match transfer::proposal(evidence.input.clone()) {
            Ok(p) => {
                // Staging uses a subsequent same-volume rename. Size for two copies plus receipts.
                peak = p
                    .bytes()
                    .checked_mul(2)
                    .and_then(|v| v.checked_add(16 << 20))
                    .ok_or(Error::Blocked)?;
                shared = p
                    .costs
                    .iter()
                    .filter(|(owners, _)| owners.len() > 1)
                    .map(|(_, v)| v)
                    .sum();
                needs.extend(p.validation().iter().cloned());
                Some(p)
            }
            Err(e) => {
                issues.push(why(e.reason).into());
                if !e.chain.is_empty() {
                    issues.push(e.chain.join(" → "));
                }
                None
            }
        };
        let mut qualification = None;
        if plan.is_some() && issues.is_empty() {
            match self.gate.assess(&evidence) {
                Ok(measured) => {
                    needs.clear();
                    if measured.verify {
                        needs.push("还需对本次清单进行隔离引擎加载验证。".to_string());
                    }
                    seal = (self.hash)(&[seal, measured.runtime].concat())?;
                    qualification = Some(measured);
                }
                Err(Error::RevisionConflict) => return Err(Error::RevisionConflict),
                Err(_) => issues.push(
                    "未能核对 UE 5.9.0 构建 61469031 的模块、引擎依赖或源包登记类型。".to_string(),
                ),
            }
        }
        let mut draft = Draft {
            receipt: None,
            qualification,
            target,
            evidence,
            seal,
            issues,
            needs,
            plan,
            peak,
            shared,
        };
        if draft.qualification.is_some() && draft.issues.is_empty() {
            let bindings = self.checks.bind(&draft)?;
            draft.seal = (self.hash)(&[seal, bindings].concat())?;
            draft.receipt = self.checks.receipt(&draft.seal)?;
            if draft.receipt.is_some() {
                draft.needs.clear();
            }
        }
        Ok(draft)
    }
}

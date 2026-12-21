//! One-use, session-bound copy plans. All file operations pass through the dedicated sandbox port.
use crate::{
    library::Link, media::ImageDecoder, processing::Processor, production::Studio, work::BulkWork,
};
use shijing_domain::{Error, Result, outputs::*, production::*};
use std::{
    collections::{BTreeMap, HashSet},
    sync::{Arc, Mutex},
};

#[derive(Clone)]
pub struct FileRecord {
    pub item: Artifact,
    pub evidence: Option<Vec<u8>>,
}
#[derive(Clone)]
pub struct Run {
    pub id: String,
    pub ticket: String,
    pub label: String,
    pub request: String,
    pub plan: Digest,
    pub stage: Vec<u8>,
    pub seal: Vec<u8>,
    pub phase: String,
    pub created: u64,
    pub touched: u64,
    pub step: u64,
    pub rows: Vec<FileRecord>,
}
impl Run {
    pub fn done(&self) -> usize {
        self.rows
            .iter()
            .take_while(|r| r.evidence.is_some())
            .count()
    }
    pub fn proof(&self) -> Result<Vec<u8>> {
        let mut summary = self.plan.to_vec();
        for item in [&self.id, &self.label, &self.ticket] {
            summary.extend((item.len() as u64).to_le_bytes());
            summary.extend(item.as_bytes())
        }
        summary.extend((self.rows.len() as u64).to_le_bytes());
        for row in &self.rows {
            summary.extend((row.item.name.len() as u64).to_le_bytes());
            summary.extend(row.item.name.as_bytes());
            summary.extend(row.item.digest);
            summary.extend(row.item.bytes.to_le_bytes());
            let evidence = row.evidence.as_ref().ok_or(Error::Blocked)?;
            summary.extend((evidence.len() as u64).to_le_bytes());
            summary.extend(evidence);
        }
        Ok(summary)
    }
}

pub trait Journal: Send + Sync {
    fn runs(&self) -> Result<Vec<Run>>;
    fn run(&self, id: &str) -> Result<Option<Run>>;
    fn reserve(&self, run: &Run, ctx: &Context) -> Result<()>;
    fn advance(
        &self,
        old: &Run,
        phase: &str,
        now: u64,
        value: &[u8],
        ctx: Option<&Context>,
    ) -> Result<Run>;
}
#[derive(Clone, Copy, Eq, PartialEq, Debug)]
pub enum Location {
    Preparing,
    Released,
    Held,
}
pub trait Destination: Send + Sync {
    fn inspect(&self, label: &str, bytes: u64, sources: &[Link]) -> Result<Vec<u8>>;
    fn create(&self, r: &Run, sources: &[Link], target: &[u8]) -> Result<Vec<u8>>;
    fn resume(&self, r: &Run, sources: &[Link]) -> Result<()>;
    fn write(&self, r: &Run, row: &Output, sources: &[Link]) -> Result<Vec<u8>>;
    fn seal(&self, r: &Run, sources: &[Link]) -> Result<Vec<u8>>;
    fn locate(&self, r: &Run, sources: &[Link]) -> Result<Location>;
    fn relocate(&self, r: &Run, sources: &[Link], from: Location, to: Location) -> Result<()>;
}
#[derive(Clone)]
pub struct Proposal {
    pub scope: Context,
    pub policy: Recipe,
    pub steps: Steps,
    pub request: String,
}
pub struct Preview {
    pub assessment: Vec<Check>,
    pub files: Vec<Artifact>,
    pub skipped: Vec<usize>,
    pub before: Vec<u8>,
    pub after: Vec<u8>,
    pub ticket: Option<String>,
    pub reason: &'static str,
    pub total: u64,
}
struct Pending {
    data: Proposal,
    target: Vec<u8>,
    expires: u64,
    plan: Digest,
    existing: Option<String>,
}
struct Active {
    run: String,
    scope: Context,
    bytes: Vec<Output>,
}
pub struct Bench {
    pub store: Arc<dyn Journal>,
    pub disk: Arc<dyn Destination>,
    pub processor: Arc<dyn Processor>,
    pub decoder: Arc<dyn ImageDecoder>,
    pub work: Arc<BulkWork>,
    pub now: fn() -> u64,
    tickets: Mutex<BTreeMap<String, Pending>>,
    current: Mutex<Option<Active>>,
}
impl Bench {
    pub fn new(
        store: Arc<dyn Journal>,
        disk: Arc<dyn Destination>,
        processor: Arc<dyn Processor>,
        decoder: Arc<dyn ImageDecoder>,
        work: Arc<BulkWork>,
        now: fn() -> u64,
    ) -> Self {
        Self {
            store,
            disk,
            processor,
            decoder,
            work,
            now,
            tickets: Mutex::new(BTreeMap::new()),
            current: Mutex::new(None),
        }
    }
    fn plan_digest(
        studio: &Studio,
        p: &Proposal,
        items: &[Input],
        bundle: &Bundle,
    ) -> Result<Digest> {
        let mut bytes = PROCESSOR.to_le_bytes().to_vec();
        bytes.extend(studio.disk.digest(p.request.as_bytes())?);
        for i in items {
            bytes.extend(i.asset.id.0.as_bytes());
            bytes.extend(i.asset.rev.0.to_le_bytes());
            bytes.extend(&i.asset.evidence);
            for part in std::iter::once(&i.original).chain(&i.dependencies) {
                bytes.extend(studio.disk.digest(part.key.as_bytes())?);
                bytes.extend(part.digest);
            }
        }
        for f in &bundle.files {
            bytes.extend(studio.disk.digest(f.item.name.as_bytes())?);
            bytes.extend(f.item.digest);
        }
        studio.disk.digest(&bytes)
    }
    fn prepare(
        &self,
        studio: &Studio,
        p: &Proposal,
        rows: &[Check],
    ) -> std::result::Result<(Bundle, Digest), &'static str> {
        p.steps.validate().map_err(|_| "options")?;
        if rows.iter().any(Check::blocked) {
            return Err("blockedItems");
        }
        let set = studio
            .read_set(&p.scope, rows)
            .map_err(|_| "inputsChanged")?;
        let mut data =
            self.processor
                .prepare(&set.items, &p.policy, &p.steps, self.decoder.as_ref())?;
        data.skipped.extend(
            rows.iter()
                .enumerate()
                .filter_map(|(i, r)| (r.format == "ue" && !r.skipped).then_some(i)),
        );
        if data.files.is_empty() {
            return Err("noOutput");
        }
        let mut names = HashSet::new();
        for out in &data.files {
            let key = (studio.normalize)(&out.item.name).map_err(|_| "name")?;
            if !safe_filename(&out.item.name)
                || out
                    .item
                    .needs
                    .iter()
                    .any(|n| !(studio.normalize)(n).is_ok_and(|s| names.contains(&s)))
                || !names.insert(key)
            {
                return Err("conflict");
            }
            if studio.disk.digest(&out.data).map_err(|_| "invalidOutput")? != out.item.digest {
                return Err("invalidOutput");
            }
        }
        let stamp = Self::plan_digest(studio, p, &set.items, &data).map_err(|_| "invalidOutput")?;
        Ok((data, stamp))
    }
    pub fn preview(
        &self,
        studio: &Studio,
        p: Proposal,
        ticket: &str,
        existing: Option<Run>,
    ) -> Result<Preview> {
        let _permit = self.work.try_begin()?;
        let rows = studio.assess(&p.scope, &p.policy)?;
        let mut out = Preview {
            assessment: rows,
            files: vec![],
            skipped: vec![],
            before: vec![],
            after: vec![],
            ticket: None,
            reason: "",
            total: 0,
        };
        let (data, plan) = match self.prepare(studio, &p, &out.assessment) {
            Ok(v) => v,
            Err(why) => {
                out.reason = why;
                return Ok(out);
            }
        };
        out.total = data.total;
        out.before = data.before;
        out.after = data.after;
        out.skipped = data.skipped;
        out.files = data.files.into_iter().map(|o| o.item).collect();
        let sources = studio.store.list()?.1;
        let (binding, resume) = if let Some(r) = existing {
            if r.plan != plan
                || r.phase != "paused" && r.phase != "preparing"
                || r.label != p.steps.label
                || r.request != p.request
                || r.rows.iter().map(|v| &v.item).ne(out.files.iter())
            {
                return Err(Error::RevisionConflict);
            }
            self.disk.resume(&r, &sources)?;
            (r.stage, Some(r.id))
        } else {
            match self.disk.inspect(&p.steps.label, out.total, &sources) {
                Ok(target) => (target, None),
                Err(e) => {
                    out.reason = if e == Error::Busy {
                        "space"
                    } else {
                        "targetConflict"
                    };
                    return Ok(out);
                }
            }
        };
        studio.store.recheck(&p.scope)?;
        let now = (self.now)();
        let mut tickets = self.tickets.lock().map_err(|_| Error::Busy)?;
        tickets.retain(|_, v| v.expires > now);
        if tickets.len() >= 16 {
            tickets.pop_first();
        }
        if tickets.contains_key(ticket) {
            return Err(Error::OperationMismatch);
        }
        tickets.insert(
            ticket.into(),
            Pending {
                data: p,
                target: binding,
                expires: now.saturating_add(600),
                plan,
                existing: resume,
            },
        );
        out.ticket = Some(ticket.into());
        Ok(out)
    }
}

fn protect(
    studio: &Studio,
    ctx: &Context,
    roots: &[Link],
) -> Result<Vec<Box<dyn crate::media::Package>>> {
    studio.store.recheck(ctx)?;
    let mut guards = vec![];
    for p in ctx.picks.iter().filter(|p| !p.skip) {
        let a = studio.store.detail(&p.id)?;
        let root = roots
            .iter()
            .find(|l| l.id == a.source && l.state == "active" && l.phase == "complete")
            .ok_or(Error::NotVisible)?;
        guards.push(studio.disk.open(root, &a)?);
        if let Some((_, parts)) = studio.store.exchange(&a)? {
            for part in parts {
                if guards.len() >= 256 {
                    return Err(Error::Blocked);
                }
                guards.push(studio.disk.relative(
                    root,
                    &part.path,
                    part.stamp.as_deref().ok_or(Error::Blocked)?,
                )?);
            }
        }
    }
    Ok(guards)
}
impl Bench {
    pub fn accept(&self, studio: &Studio, ticket: &str, id: &str, confirmed: bool) -> Result<Run> {
        if !confirmed || id.len() != 32 || !id.bytes().all(|b| b.is_ascii_hexdigit()) {
            return Err(Error::InvalidInput);
        }
        let _permit = self.work.try_begin()?;
        let mut active = self.current.lock().map_err(|_| Error::Busy)?;
        let old = self.store.run(id)?;
        if let Some(r) = old.as_ref().filter(|r| r.ticket == ticket) {
            if r.phase == "complete"
                && self.disk.locate(r, &studio.store.list()?.1)? != Location::Released
            {
                return Err(Error::Blocked);
            }
            return Ok(r.clone());
        }
        if active.is_some() {
            return Err(Error::Busy);
        }
        let pending = self
            .tickets
            .lock()
            .map_err(|_| Error::Busy)?
            .remove(ticket)
            .ok_or(Error::ListExpired)?;
        if (self.now)() >= pending.expires
            || pending.existing.as_deref() != old.as_ref().map(|v| v.id.as_str())
        {
            return Err(Error::RevisionConflict);
        }
        let p = pending.data;
        let checks = studio.assess(&p.scope, &p.policy)?;
        let (data, plan) = self
            .prepare(studio, &p, &checks)
            .map_err(|_| Error::Blocked)?;
        if plan != pending.plan {
            return Err(Error::RevisionConflict);
        }
        let sources = studio.store.list()?.1;
        let _guards = protect(studio, &p.scope, &sources)?;
        let now = (self.now)();
        let run = if let Some(r) = old {
            if r.plan != plan
                || r.stage != pending.target
                || !matches!(r.phase.as_str(), "paused" | "preparing")
                || r.rows
                    .iter()
                    .map(|v| &v.item)
                    .ne(data.files.iter().map(|v| &v.item))
            {
                return Err(Error::RevisionConflict);
            }
            self.disk.resume(&r, &sources)?;
            self.store
                .advance(&r, "preparing", now, &[], Some(&p.scope))?
        } else {
            let target = self.disk.inspect(&p.steps.label, data.total, &sources)?;
            if target != pending.target {
                return Err(Error::RevisionConflict);
            }
            let r = Run {
                id: id.into(),
                ticket: ticket.into(),
                label: p.steps.label,
                request: p.request,
                plan,
                stage: vec![],
                seal: vec![],
                phase: "accepted".into(),
                created: now,
                touched: now,
                step: 0,
                rows: data
                    .files
                    .iter()
                    .map(|v| FileRecord {
                        item: v.item.clone(),
                        evidence: None,
                    })
                    .collect(),
            };
            self.store.reserve(&r, &p.scope)?;
            let folder = self.disk.create(&r, &sources, &target)?;
            self.store
                .advance(&r, "preparing", now, &folder, Some(&p.scope))?
        };
        *active = Some(Active {
            run: id.into(),
            scope: p.scope,
            bytes: data.files,
        });
        Ok(run)
    }
    pub fn step(&self, studio: &Studio, id: &str, expected: u64, pause: bool) -> Result<Run> {
        let _permit = self.work.try_begin()?;
        let mut active = self.current.lock().map_err(|_| Error::Busy)?;
        let r = self.store.run(id)?.ok_or(Error::NotVisible)?;
        if r.step > expected {
            return Ok(r);
        }
        if r.step != expected || r.phase != "preparing" {
            return Err(Error::RevisionConflict);
        }
        if pause {
            if active.as_ref().is_some_and(|v| v.run == id) {
                *active = None
            }
            return self.store.advance(&r, "paused", (self.now)(), &[], None);
        }
        let operation = active
            .as_ref()
            .filter(|v| v.run == id)
            .ok_or(Error::ListExpired)?;
        let run = || -> Result<Run> {
            let scope = &operation.scope;
            let roots = studio.store.list()?.1;
            let _guards = protect(studio, scope, &roots)?;
            let apply = |r: &Run, state: &str, proof: &[u8]| {
                self.store
                    .advance(r, state, (self.now)(), proof, Some(scope))
            };
            let i = r.done();
            if let Some(file) = operation.bytes.get(i) {
                if r.rows.get(i).map(|x| &x.item) != Some(&file.item) {
                    return Err(Error::RevisionConflict);
                }
                let intent = apply(&r, "writing", &[])?;
                let proof = self.disk.write(&intent, file, &roots)?;
                return apply(&intent, "preparing", &proof);
            }
            let seal = self.disk.seal(&r, &roots)?;
            let checked = apply(&r, "prepared", &seal)?;
            let moving = apply(&checked, "publishing", &[])?;
            self.disk
                .relocate(&moving, &roots, Location::Preparing, Location::Released)?;
            self.store
                .advance(&moving, "complete", (self.now)(), &[], None)
        };
        let next = run();
        if !next.as_ref().is_ok_and(|r| r.phase == "preparing") {
            *active = None
        }
        next
    }
    pub fn maintain(&self, studio: &Studio, id: &str, action: &str, expected: u64) -> Result<Run> {
        let _permit = self.work.try_begin()?;
        let r = self.store.run(id)?.ok_or(Error::NotVisible)?;
        if r.step != expected {
            return Err(Error::RevisionConflict);
        }
        let roots = studio.store.list()?.1;
        let apply = |v: &Run, phase: &str| self.store.advance(v, phase, (self.now)(), &[], None);
        if action == "check" && matches!(r.phase.as_str(), "preparing" | "writing" | "paused") {
            self.disk.resume(&r, &roots)?;
            if r.phase == "paused" {
                return Ok(r);
            }
            let mut active = self.current.lock().map_err(|_| Error::Busy)?;
            if active.as_ref().is_some_and(|v| v.run == id) {
                *active = None
            }
            return apply(&r, "paused");
        }
        let site = self.disk.locate(&r, &roots)?;
        match (action, r.phase.as_str(), site) {
            ("park", "complete", Location::Released) | ("restore", "held", Location::Held) => {
                let (phase, to, done) = if action == "park" {
                    ("parking", Location::Held, "held")
                } else {
                    ("restoring", Location::Released, "complete")
                };
                let intent = apply(&r, phase)?;
                self.disk.relocate(&intent, &roots, site, to)?;
                apply(&intent, done)
            }
            ("check", "complete", Location::Released) | ("check", "held", Location::Held) => Ok(r),
            ("check", "prepared" | "publishing", Location::Preparing) => apply(&r, "paused"),
            ("check", "publishing" | "parking" | "restoring", Location::Released) => {
                apply(&r, "complete")
            }
            ("check", "parking" | "restoring", Location::Held) => apply(&r, "held"),
            _ => Err(Error::Blocked),
        }
    }
}

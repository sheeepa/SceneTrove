//! Single-use UI confirmations. Ownership on disk is checked separately at every transition.
use crate::{
    inspection::ReadOnly,
    publish::{self, History, Point, Publisher, Run, State},
    selection::Selection,
    shipment::{Draft, Planner},
    targets::Project,
    verification::Materials,
};
use shijing_domain::{Error, Result, binding::Digest, transfer::Input};
use std::{
    collections::HashMap,
    sync::{Arc, Mutex},
};

pub trait Archive: History + Send + Sync {
    fn runs(&self) -> Result<Vec<Run>>;
}
pub struct Batch {
    pub target: Project,
    pub seal: Digest,
    pub proof: Digest,
    pub input: Input,
    pub materials: Materials,
    pub peak: u64,
}
pub trait Destination: Send + Sync {
    fn open(&self, batch: Batch, run: &str) -> Result<Box<dyn Publisher>>;
    fn previous(&self, run: &Run) -> Result<Box<dyn Publisher>>;
    fn overview(&self, run: &Run) -> Result<Report>;
    fn fresh(&self) -> Result<String>;
    fn committed(&self, run: &Run) -> Result<Materials>;
}
#[derive(Clone, Debug)]
pub struct Report {
    pub target: String,
    pub scene: String,
    pub revision: u64,
    pub count: usize,
    pub bytes: u64,
    pub reuse: usize,
    pub items: Vec<String>,
}
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Action {
    Commit,
    Undo,
    Repair,
}
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Intent {
    pub target: String,
    pub scene: String,
    pub rev: u64,
    pub seal: Digest,
    pub action: Action,
    pub original: Option<String>,
    pub load_proof: Option<Digest>,
}
struct Permit {
    activity: Digest,
    intent: Intent,
    ticket: String,
    issued: u64,
}
pub struct Review {
    pub run: Run,
    pub report: Option<Report>,
    pub state: State,
}
pub struct Job<'a> {
    pub request: Intent,
    pub ticket: &'a str,
    pub op: &'a str,
    pub yes: bool,
}
pub struct Context<'a> {
    pub planner: &'a Planner,
    pub inspector: &'a ReadOnly,
    pub selection: &'a Selection,
}
impl Context<'_> {
    fn recheck(&self, q: &Intent) -> Result<Draft> {
        let draft =
            self.planner
                .plan(self.inspector, self.selection, &q.target, &q.scene, q.rev)?;
        if draft.seal != q.seal || draft.receipt.as_ref().map(|v| v.proof) != q.load_proof {
            return Err(Error::RevisionConflict);
        }
        if !draft.issues.is_empty()
            || !draft.needs.is_empty()
            || draft.qualification.is_none()
            || draft.plan.as_ref().is_none_or(|p| p.files() == 0)
        {
            return Err(Error::Blocked);
        }
        Ok(draft)
    }
}
#[derive(Clone, Debug, Default)]
pub struct Progress {
    pub op: String,
    pub done: usize,
    pub total: usize,
    pub phase: &'static str,
}
struct ReadPermit {
    seal: Digest,
    handle: String,
    proof: Digest,
    issued: u64,
}
pub struct Imports {
    loaded: Mutex<HashMap<String, ReadPermit>>,
    archive: Arc<dyn Archive>,
    disk: Arc<dyn Destination>,
    session: String,
    clock: fn() -> u64,
    pending: Mutex<HashMap<String, Permit>>,
    slot: Mutex<()>,
    progress: Mutex<Progress>,
}

fn valid_op(id: &str) -> bool {
    id.len() == 32 && id.bytes().all(|b| b.is_ascii_hexdigit())
}
fn matches(r: &Run, q: &Intent) -> bool {
    r.hash == q.seal && r.id.starts_with(&format!("{}-", q.target))
}

impl Imports {
    pub fn new(
        archive: Arc<dyn Archive>,
        disk: Arc<dyn Destination>,
        session: String,
        clock: fn() -> u64,
    ) -> Self {
        Self {
            archive,
            disk,
            session,
            clock,
            pending: Mutex::new(HashMap::new()),
            slot: Mutex::new(()),
            progress: Mutex::new(Progress::default()),
            loaded: Mutex::new(HashMap::new()),
        }
    }
    fn row(&self, run: Run) -> Review {
        let report = self.disk.overview(&run).ok();
        let state = if report.is_some() {
            run.state
        } else {
            State::NeedsReview
        };
        Review { run, report, state }
    }
    pub fn history(&self) -> Result<Vec<Review>> {
        Ok(self
            .archive
            .runs()?
            .into_iter()
            .map(|r| self.row(r))
            .collect())
    }
    pub fn observe(
        &self,
        ctx: &Context<'_>,
        observer: &crate::observer::Observer,
        op: &str,
        handle: &str,
    ) -> Result<crate::verification::Observed> {
        let _guard = self.slot.try_lock().map_err(|_| Error::Busy)?;
        let run = self.archive.lookup(op)?.ok_or(Error::NotVisible)?;
        if run.state != State::Committed {
            return Err(Error::Blocked);
        }
        let row = self.disk.overview(&run)?;
        let material = self.disk.committed(&run)?;
        let packages = material.objects.keys().cloned().collect::<Vec<_>>();
        let response = observer.request(
            &row.target,
            handle,
            crate::observer::Verb::Verify,
            &packages,
        )?;
        let proof = crate::verification::compare(&material, &response, ctx.planner.hash)?;
        self.disk.committed(&run)?;
        let issued = (self.clock)();
        let mut verified = self.loaded.lock().map_err(|_| Error::Busy)?;
        verified.retain(|_, p| issued >= p.issued && issued - p.issued < 120);
        verified.insert(
            op.to_string(),
            ReadPermit {
                seal: run.hash,
                handle: handle.to_string(),
                proof: proof.proof,
                issued,
            },
        );
        Ok(proof)
    }
    pub fn locate(
        &self,
        ctx: &Context<'_>,
        observer: &crate::observer::Observer,
        op: &str,
        handle: &str,
        proof: Digest,
    ) -> Result<Vec<String>> {
        let _guard = self.slot.try_lock().map_err(|_| Error::Busy)?;
        let run = self.archive.lookup(op)?.ok_or(Error::NotVisible)?;
        if run.state != State::Committed {
            return Err(Error::Blocked);
        }
        let now = (self.clock)();
        let fresh = self
            .loaded
            .lock()
            .map_err(|_| Error::Busy)?
            .get(op)
            .is_some_and(|r| {
                r.seal == run.hash
                    && r.proof == proof
                    && r.handle == handle
                    && now >= r.issued
                    && now - r.issued < 120
            });
        if !fresh {
            return Err(Error::CapabilityDenied);
        }
        let row = self.disk.overview(&run)?;
        let mut material = self.disk.committed(&run)?;
        material
            .objects
            .retain(|key, _| material.entries.contains(key));
        let names = material.objects.keys().cloned().collect::<Vec<_>>();
        if names.is_empty() || names.len() != material.entries.len() {
            return Err(Error::Blocked);
        }
        let response =
            observer.request(&row.target, handle, crate::observer::Verb::Locate, &names)?;
        crate::verification::compare(&material, &response, ctx.planner.hash)?;
        crate::verification::selected_paths(&names, &response.selected)?;
        self.disk.committed(&run)?;
        Ok(response.selected)
    }
    pub fn progress(&self) -> Result<Progress> {
        Ok(self.progress.lock().map_err(|_| Error::Busy)?.clone())
    }
    fn known(&self, op: &str, q: &Intent) -> Result<Run> {
        let run = self.archive.lookup(op)?.ok_or(Error::NotVisible)?;
        if !matches(&run, q) {
            return Err(Error::OperationMismatch);
        }
        let record = self.disk.overview(&run)?;
        if record.scene != q.scene || record.revision != q.rev {
            return Err(Error::OperationMismatch);
        }
        Ok(run)
    }

    fn work(&self, ctx: &Context<'_>, q: &Intent, op: &str) -> Result<Box<dyn Publisher>> {
        if self
            .archive
            .runs()?
            .iter()
            .any(|r| r.id.starts_with(&format!("{}-", q.target)) && r.state == State::Accepted)
        {
            return Err(Error::Blocked);
        }
        let draft = ctx.recheck(q)?;
        let materials = Materials::of(&draft)?;
        let proof = if let Some(proof) = &draft.receipt {
            proof.proof
        } else {
            let gate = draft.qualification.as_ref().ok_or(Error::Blocked)?;
            if gate.verify {
                return Err(Error::Blocked);
            }
            gate.runtime
        };
        let job = Batch {
            target: draft.target,
            seal: draft.seal,
            proof,
            input: draft.evidence.input,
            materials,
            peak: draft.peak,
        };
        self.disk.open(job, &format!("{}-{op}", q.target))
    }
    pub fn arm(&self, ctx: &Context<'_>, request: Intent, op: &str) -> Result<String> {
        if !valid_op(op) {
            return Err(Error::InvalidInput);
        }
        let _guard = self.slot.try_lock().map_err(|_| Error::Busy)?;
        let _lease = ctx.planner.checks.work.try_begin()?;
        if self.archive.lookup(op)?.is_some() {
            return Err(Error::OperationMismatch);
        }
        let now = (self.clock)();
        let activity = ctx.planner.targets.closed(&request.target)?.activity;
        match (request.action, request.original.as_deref()) {
            (Action::Commit, None) => {
                let _prepared = self.work(ctx, &request, op)?;
            }
            (action @ (Action::Undo | Action::Repair), Some(original)) if valid_op(original) => {
                ctx.planner.targets.closed(&request.target)?;
                let run = self.known(original, &request)?;
                let disk = self.disk.previous(&run)?;
                let state = publish::reconcile(disk.as_ref(), self.archive.as_ref(), original)
                    .map_err(|_| Error::Blocked)?;
                if !matches!(
                    (action, state),
                    (Action::Undo, State::Committed)
                        | (Action::Repair, State::Undoing | State::Restoring)
                ) {
                    return Err(Error::Blocked);
                }
            }
            _ => return Err(Error::InvalidInput),
        }
        if ctx.planner.targets.closed(&request.target)?.activity != activity {
            return Err(Error::RevisionConflict);
        }
        let mut pending = self.pending.lock().map_err(|_| Error::Busy)?;
        pending.retain(|_, v| v.issued <= now && now - v.issued < 900);
        if let Some(p) = pending.get(op) {
            return if p.activity != activity {
                Err(Error::RevisionConflict)
            } else if p.intent == request {
                Ok(p.ticket.clone())
            } else {
                Err(Error::OperationMismatch)
            };
        }
        if pending.len() >= 32 {
            return Err(Error::Busy);
        }
        let ticket = self.disk.fresh()?;
        pending.insert(
            op.into(),
            Permit {
                intent: request,
                activity,
                ticket: ticket.clone(),
                issued: now,
            },
        );
        Ok(ticket)
    }
    pub fn cancel(&self, op: &str) {
        if let Ok(mut p) = self.pending.lock() {
            p.remove(op);
        }
    }
    pub fn check(&self, op: &str) -> Result<Review> {
        if !valid_op(op) {
            return Err(Error::InvalidInput);
        }
        let _guard = self.slot.try_lock().map_err(|_| Error::Busy)?;
        let r = self.archive.lookup(op)?.ok_or(Error::NotVisible)?;
        let mut view = self.row(r);
        view.state = self
            .disk
            .previous(&view.run)
            .and_then(|f| publish::reconcile(f.as_ref(), self.archive.as_ref(), op))
            .unwrap_or(State::NeedsReview);
        Ok(view)
    }

    fn step(&self, p: Point) -> Result<()> {
        let mut status = self.progress.lock().map_err(|_| Error::Busy)?;
        let pair = match p {
            Point::Staged(i) => ("staging", i + 1),
            Point::Recorded(i) => ("publishing", i + 1),
            Point::Withdrawn(i) => ("withdrawing", i + 1),
            Point::Restored(i) => ("restoring", i + 1),
            Point::Prepared => ("prepared", 0),
            Point::Committed => ("committed", status.total),
            Point::Undone => ("undone", status.total),
            Point::RepairReceipt => ("restored", status.total),
            _ => return Ok(()),
        };
        status.phase = pair.0;
        status.done = pair.1;
        Ok(())
    }
    pub fn perform(&self, ctx: &Context<'_>, job: Job<'_>) -> Result<Review> {
        let _guard = self.slot.try_lock().map_err(|_| Error::Busy)?;
        let q = &job.request;
        if !valid_op(job.op) || !job.yes {
            return Err(Error::CapabilityDenied);
        }
        if q.action == Action::Commit && self.archive.lookup(job.op)?.is_some() {
            return Ok(self.row(self.known(job.op, q)?));
        }
        let _lease = ctx.planner.checks.work.try_begin()?;
        let p = self
            .pending
            .lock()
            .map_err(|_| Error::Busy)?
            .remove(job.op)
            .ok_or(Error::CapabilityDenied)?;
        let now = (self.clock)();
        if p.ticket != job.ticket || &p.intent != q || p.issued > now || now - p.issued >= 900 {
            return Err(Error::CapabilityDenied);
        }
        if ctx.planner.targets.closed(&q.target)?.activity != p.activity {
            return Err(Error::RevisionConflict);
        }
        let original = q.original.as_deref().unwrap_or(job.op);
        let history = self.archive.as_ref();
        match q.action {
            Action::Commit => {
                let work = self.work(ctx, q, job.op)?;
                let plan = publish::certified(work.as_ref(), &self.session, p.issued)?;
                *self.progress.lock().map_err(|_| Error::Busy)? = Progress {
                    op: job.op.into(),
                    done: 0,
                    total: plan.files(),
                    phase: "accepted",
                };
                let authorization = plan.confirm(job.op, &self.session, (self.clock)(), true)?;
                publish::apply(
                    work.as_ref(),
                    history,
                    authorization,
                    &self.session,
                    (self.clock)(),
                    |point| {
                        self.step(point)?;
                        if matches!(point, Point::Accepted | Point::Prepared) {
                            ctx.recheck(q)?;
                            if point == Point::Prepared {
                                self.progress.lock().map_err(|_| Error::Busy)?.phase = "rechecked";
                            }
                        }
                        Ok(())
                    },
                )?;
            }
            action => {
                ctx.planner.targets.closed(&q.target)?;
                let run = self.known(original, q)?;
                let work = self.disk.previous(&run)?;
                *self.progress.lock().map_err(|_| Error::Busy)? = Progress {
                    op: job.op.into(),
                    done: 0,
                    total: self.disk.overview(&run)?.count,
                    phase: "checking",
                };
                if action == Action::Undo {
                    publish::undo(work.as_ref(), history, original, true, |p| self.step(p))?
                } else {
                    publish::restore_withdrawn(work.as_ref(), history, original, true, |p| {
                        self.step(p)
                    })?
                }
            }
        }
        Ok(self.row(self.known(original, q)?))
    }
}

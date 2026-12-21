use shijing_domain::{
    Error, Result,
    transfer::{CheckedPlan, Input, check},
};

#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum State {
    Accepted,
    Staging,
    Prepared,
    Publishing,
    Published,
    Committed,
    Undoing,
    Undone,
    Restoring,
    NeedsReview,
}
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Point {
    Accepted,
    Begin,
    Staged(usize),
    Prepared,
    Published(usize),
    Recorded(usize),
    Receipt,
    Committed,
    UndoBegin,
    Withdrawn(usize),
    UndoReceipt,
    Undone,
    RepairBegin,
    Restored(usize),
    RepairReceipt,
}
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Run {
    pub id: String,
    pub op: String,
    pub hash: [u8; 32],
    pub state: State,
}

pub trait History {
    fn lookup(&self, op: &str) -> Result<Option<Run>>;
    fn accept(&self, run: &Run) -> Result<()>;
    fn mark(&self, run: &Run, previous: State, next: State) -> Result<()>;
}
pub trait Publisher {
    /// A reviewed adapter must validate both the exact facts and their pre-registered engine receipt.
    fn load_proof(&self, _: &CheckedPlan) -> Result<[u8; 32]> {
        Err(Error::CapabilityDenied)
    }
    fn facts(&self) -> Result<Input>;
    fn job(&self) -> Result<(String, [u8; 32])>;
    fn begin(&self, run: &Run, plan: &CheckedPlan) -> Result<()>;
    fn stage(&self, run: &Run, index: usize) -> Result<()>;
    fn prepare(&self, run: &Run) -> Result<()>;
    fn move_in(&self, run: &Run, index: usize) -> Result<()>;
    fn progress(&self, run: &Run, index: usize) -> Result<()>;
    fn receipt(&self, run: &Run) -> Result<()>;
    fn inspect(&self, run: &Run) -> Result<State>;
    fn start_undo(&self, run: &Run) -> Result<usize>;
    fn withdraw(&self, run: &Run, index: usize) -> Result<()>;
    fn end_undo(&self, run: &Run) -> Result<()>;
    fn start_repair(&self, run: &Run) -> Result<usize>;
    fn restore(&self, run: &Run, index: usize) -> Result<()>;
    fn end_repair(&self, run: &Run) -> Result<()>;
}
pub struct VerifiedPlan {
    plan: CheckedPlan,
    proof: Option<[u8; 32]>,
    session: String,
    issued: u64,
    job: (String, [u8; 32]),
}
pub struct AuthorizedRun {
    verified: VerifiedPlan,
    op: String,
}
pub fn preview(files: &dyn Publisher, session: &str, now: u64) -> Result<VerifiedPlan> {
    if session.is_empty() {
        return Err(Error::CapabilityDenied);
    }
    let plan = check(files.facts()?).map_err(|_| Error::Blocked)?;
    if !plan.validation().is_empty() || plan.files() == 0 {
        return Err(Error::Blocked);
    }
    Ok(VerifiedPlan {
        plan,
        proof: None,
        session: session.into(),
        issued: now,
        job: files.job()?,
    })
}
pub fn reviewed(files: &dyn Publisher, session: &str, now: u64) -> Result<VerifiedPlan> {
    let plan = check(files.facts()?).map_err(|_| Error::Blocked)?;
    with_proof(files, session, now, plan)
}
pub(crate) fn certified(files: &dyn Publisher, session: &str, now: u64) -> Result<VerifiedPlan> {
    let plan = shijing_domain::transfer::proposal(files.facts()?).map_err(|_| Error::Blocked)?;
    with_proof(files, session, now, plan)
}
fn with_proof(
    files: &dyn Publisher,
    session: &str,
    now: u64,
    plan: CheckedPlan,
) -> Result<VerifiedPlan> {
    if session.is_empty() {
        return Err(Error::CapabilityDenied);
    }
    if plan.files() == 0 {
        return Err(Error::Blocked);
    }
    let proof = files.load_proof(&plan)?;
    if proof == [0; 32] {
        return Err(Error::Blocked);
    }
    Ok(VerifiedPlan {
        plan,
        proof: Some(proof),
        session: session.to_owned(),
        issued: now,
        job: files.job()?,
    })
}
impl VerifiedPlan {
    pub fn files(&self) -> usize {
        self.plan.files()
    }
    pub fn bytes(&self) -> u64 {
        self.plan.bytes()
    }
    pub fn reused(&self) -> usize {
        self.plan.reused().len()
    }
    fn recheck(&self, files: &dyn Publisher) -> Result<()> {
        if files.job()? != self.job {
            return Err(Error::RevisionConflict);
        }
        let fresh = files.facts()?;
        if let Some(proof) = self.proof {
            self.plan.compare(&fresh)?;
            if files.load_proof(&self.plan)? != proof {
                return Err(Error::RevisionConflict);
            }
            Ok(())
        } else {
            self.plan.static_only(&fresh)
        }
    }
    pub fn confirm(
        self,
        op: &str,
        session: &str,
        now: u64,
        confirmed: bool,
    ) -> Result<AuthorizedRun> {
        if !confirmed
            || op.is_empty()
            || op.len() > 96
            || self.session != session
            || now < self.issued
            || now - self.issued >= 900
        {
            return Err(Error::CapabilityDenied);
        }
        Ok(AuthorizedRun {
            verified: self,
            op: op.into(),
        })
    }
}
pub fn apply(
    files: &dyn Publisher,
    history: &dyn History,
    authorization: AuthorizedRun,
    session: &str,
    now: u64,
    mut step: impl FnMut(Point) -> Result<()>,
) -> Result<Run> {
    let AuthorizedRun { verified: v, op } = authorization;
    if let Some(prior) = history.lookup(&op)? {
        return if prior.hash == v.job.1 && prior.id == v.job.0 {
            Ok(prior)
        } else {
            Err(Error::OperationMismatch)
        };
    }
    if v.session != session || now < v.issued || now - v.issued >= 900 || files.job()? != v.job {
        return Err(Error::CapabilityDenied);
    }
    v.recheck(files)?;
    let count = v.plan.files();
    let mut run = Run {
        id: v.job.0.clone(),
        op,
        hash: v.job.1,
        state: State::Accepted,
    };
    history.accept(&run)?;
    step(Point::Accepted)?;
    files.begin(&run, &v.plan)?;
    step(Point::Begin)?;
    for i in 0..count {
        files.stage(&run, i)?;
        step(Point::Staged(i))?;
    }
    v.recheck(files)?;
    files.prepare(&run)?;
    step(Point::Prepared)?;
    for i in 0..count {
        files.move_in(&run, i)?;
        step(Point::Published(i))?;
        files.progress(&run, i)?;
        step(Point::Recorded(i))?;
    }
    files.receipt(&run)?;
    step(Point::Receipt)?;
    history.mark(&run, State::Accepted, State::Committed)?;
    step(Point::Committed)?;
    run.state = State::Committed;
    Ok(run)
}

pub fn reconcile(files: &dyn Publisher, history: &dyn History, op: &str) -> Result<State> {
    let r = history.lookup(op)?.ok_or(Error::NotVisible)?;
    let state = files.inspect(&r)?;
    match (r.state, state) {
        (State::Accepted, State::Committed) | (State::Committed, State::Undone) => {
            history.mark(&r, r.state, state)?
        }
        (
            State::Accepted,
            State::Accepted
            | State::Staging
            | State::Prepared
            | State::Publishing
            | State::Published,
        )
        | (State::Committed, State::Committed | State::Undoing | State::Restoring)
        | (State::Undone, State::Undone) => (),
        _ => return Ok(State::NeedsReview),
    }
    Ok(state)
}

pub fn undo(
    files: &dyn Publisher,
    history: &dyn History,
    op: &str,
    confirmed: bool,
    mut step: impl FnMut(Point) -> Result<()>,
) -> Result<()> {
    if !confirmed || reconcile(files, history, op)? != State::Committed {
        return Err(Error::Blocked);
    }
    let r = history.lookup(op)?.ok_or(Error::NotVisible)?;
    let count = files.start_undo(&r)?;
    step(Point::UndoBegin)?;
    for i in 0..count {
        files.withdraw(&r, i)?;
        step(Point::Withdrawn(i))?;
    }
    files.end_undo(&r)?;
    step(Point::UndoReceipt)?;
    history.mark(&r, State::Committed, State::Undone)?;
    step(Point::Undone)
}
pub fn restore_withdrawn(
    files: &dyn Publisher,
    history: &dyn History,
    op: &str,
    confirmed: bool,
    mut step: impl FnMut(Point) -> Result<()>,
) -> Result<()> {
    if !confirmed
        || !matches!(
            reconcile(files, history, op)?,
            State::Undoing | State::Restoring
        )
    {
        return Err(Error::Blocked);
    }
    let r = history.lookup(op)?.ok_or(Error::NotVisible)?;
    let count = files.start_repair(&r)?;
    step(Point::RepairBegin)?;
    for i in 0..count {
        files.restore(&r, i)?;
        step(Point::Restored(i))?;
    }
    files.end_repair(&r)?;
    step(Point::RepairReceipt)
}

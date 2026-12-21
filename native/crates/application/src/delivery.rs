//! One configured target and operation. The caller cannot choose a filename or assert verification.
use crate::publish::{self, History, Point, Publisher, State, VerifiedPlan};
use shijing_domain::{Error, Result};
use std::sync::Mutex;

#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum Action {
    Publish,
    Undo,
    Repair,
}
pub enum Request<'a> {
    Status,
    Prepare(Action),
    Cancel(&'a str),
    Confirm(Action, &'a str, &'a str),
}
#[derive(Clone, Debug)]
pub struct Summary {
    pub target: String,
    pub names: Vec<String>,
    pub bytes: u64,
    pub retained: usize,
    pub added: usize,
}
pub struct Reply {
    pub op: String,
    pub state: Option<State>,
    pub proof: [u8; 32],
    pub summary: Summary,
    pub ticket: Option<String>,
    pub action: Option<Action>,
}
pub trait Service: Send + Sync {
    fn send(&self, request: Request<'_>, instance: &str, id: &str, now: u64) -> Result<Reply>;
}
struct Intent {
    at: u64,
    action: Action,
    ticket: String,
    instance: String,
    plan: Option<VerifiedPlan>,
}
struct Tickets {
    pending: Option<Intent>,
    done: Option<(Action, String, String)>,
    serial: u64,
}
pub struct Delivery<F, H> {
    files: F,
    history: H,
    job: (String, [u8; 32]),
    summary: Summary,
    tickets: Mutex<Tickets>,
    hook: fn(Point) -> Result<()>,
}
impl<F: Publisher, H: History> Delivery<F, H> {
    pub fn new(
        files: F,
        history: H,
        summary: Summary,
        hook: fn(Point) -> Result<()>,
    ) -> Result<Self> {
        let job = files.job()?;
        if job.0.is_empty() || job.1 == [0; 32] || summary.added == 0 || summary.target.is_empty() {
            return Err(Error::Blocked);
        }
        Ok(Self {
            files,
            history,
            job,
            summary,
            tickets: Mutex::new(Tickets {
                pending: None,
                done: None,
                serial: 0,
            }),
            hook,
        })
    }
    fn current(&self) -> Result<Option<State>> {
        let (op, hash) = &self.job;
        if self.files.job()? != self.job {
            return Err(Error::OperationMismatch);
        }
        let Some(run) = self.history.lookup(op)? else {
            return Ok(None);
        };
        if run.hash != *hash || run.id != *op {
            return Err(Error::OperationMismatch);
        }
        publish::reconcile(&self.files, &self.history, op).map(Some)
    }
    fn legal(state: Option<State>, action: Action) -> Result<()> {
        if matches!(
            (state, action),
            (None, Action::Publish)
                | (Some(State::Committed), Action::Undo)
                | (Some(State::Undoing | State::Restoring), Action::Repair)
        ) {
            Ok(())
        } else {
            Err(Error::Blocked)
        }
    }
}
impl<F: Publisher + Send + Sync, H: History + Send + Sync> Service for Delivery<F, H> {
    fn send(&self, request: Request<'_>, instance: &str, id: &str, now: u64) -> Result<Reply> {
        if instance.is_empty() || id.is_empty() {
            return Err(Error::InvalidInput);
        }
        let mut tickets = self.tickets.try_lock().map_err(|_| Error::Busy)?;
        let result = |state, ticket, action| {
            Ok(Reply {
                op: self.job.0.clone(),
                state,
                summary: self.summary.clone(),
                proof: self.job.1,
                ticket,
                action,
            })
        };
        let before = self.current()?;
        match request {
            Request::Status => return result(before, None, None),
            Request::Cancel(key) => {
                if !tickets
                    .pending
                    .as_ref()
                    .is_some_and(|i| i.ticket == key && i.instance == instance)
                {
                    return Err(Error::CapabilityDenied);
                }
                tickets.pending = None;
            }
            Request::Prepare(action) => {
                tickets.pending = None;
                Self::legal(before, action)?;
                let plan = if action == Action::Publish {
                    let p = publish::reviewed(&self.files, instance, now)?;
                    if (p.files(), p.bytes(), p.reused())
                        != (
                            self.summary.added,
                            self.summary.bytes,
                            self.summary.retained,
                        )
                    {
                        return Err(Error::RevisionConflict);
                    }
                    Some(p)
                } else {
                    None
                };
                tickets.serial = tickets.serial.checked_add(1).ok_or(Error::Blocked)?;
                let key = format!("{instance}-{id}-{}", tickets.serial);
                tickets.pending = Some(Intent {
                    at: now,
                    instance: instance.into(),
                    ticket: key.clone(),
                    action,
                    plan,
                });
                return result(before, Some(key), Some(action));
            }
            Request::Confirm(action, key, op) => {
                if op != self.job.0 {
                    return Err(Error::OperationMismatch);
                }
                if tickets
                    .done
                    .as_ref()
                    .is_some_and(|(a, k, s)| *a == action && k == key && s == instance)
                {
                    return result(before, None, None);
                }
                let v = tickets.pending.take().ok_or(Error::CapabilityDenied)?;
                if v.action != action
                    || v.instance != instance
                    || v.ticket != key
                    || now < v.at
                    || now - v.at >= 900
                {
                    return Err(Error::CapabilityDenied);
                }
                Self::legal(before, action)?;
                match action {
                    Action::Publish => {
                        let valid = v
                            .plan
                            .ok_or(Error::Blocked)?
                            .confirm(op, instance, now, true)?;
                        publish::apply(
                            &self.files,
                            &self.history,
                            valid,
                            instance,
                            now,
                            self.hook,
                        )?;
                    }
                    Action::Undo => publish::undo(&self.files, &self.history, op, true, self.hook)?,
                    Action::Repair => {
                        publish::restore_withdrawn(&self.files, &self.history, op, true, self.hook)?
                    }
                }
                tickets.done = Some((action, key.into(), instance.into()));
            }
        }
        result(self.current()?, None, None)
    }
}

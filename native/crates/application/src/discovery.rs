//! Bounded, restartable discovery. A new pass rechecks each file stamp and keeps unchanged evidence.
use crate::library::{Link, LinkStore};
use crate::monitoring::{Listener, Ready, Tracker};
use crate::pack_edits::Limits;
use shijing_domain::{AssetId, Error, Result, SourceId};
use std::{
    collections::HashMap,
    sync::{Arc, Mutex},
};

pub const BATCH: usize = 64;
pub struct Entry {
    pub key: String,
    pub id: Option<AssetId>,
    pub stamp: Vec<u8>,
    pub size: u64,
    pub problem: Option<&'static str>,
}
pub struct Marker {
    pub path: String,
    pub kind: &'static str,
    pub identity: Vec<u8>,
}
pub struct Batch {
    pub markers: Vec<Marker>,
    pub artwork: Vec<String>,
    pub folders: Vec<String>,
    pub entries: Vec<Entry>,
    pub last: bool,
}
pub trait Walker: Send {
    fn next(&mut self) -> Result<Batch>;
}
pub trait Discovery: Send + Sync {
    fn subscribe(&self, _: &Link) -> Result<Box<dyn Listener>> {
        Err(Error::CapabilityDenied)
    }
    fn sample(&self, _: &Link, _: &std::collections::BTreeSet<String>) -> Result<Vec<u8>> {
        Err(Error::CapabilityDenied)
    }
    fn walk(&self, source: &Link, limits: Limits) -> Result<Box<dyn Walker>>;
}
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Progress {
    pub op: String,
    pub source: SourceId,
    pub revision: u64,
    pub step: u64,
    pub seen: usize,
    pub updated: usize,
    pub blocked: usize,
    pub phase: String,
}
pub trait ScanStore: Send + Sync {
    fn limits(&self, _: &SourceId) -> Result<Limits> {
        Ok(Limits::default())
    }
    fn progress(&self, op: &str) -> Result<Option<Progress>>;
    fn begin(&self, op: &str, source: &Link) -> Result<Progress>;
    fn begin_limited(&self, op: &str, source: &Link, _: &Limits) -> Result<Progress> {
        self.begin(op, source)
    }
    fn advance(&self, old: &Progress, batch: Batch) -> Result<Progress>;
    fn pause(&self, old: &Progress, failed: bool) -> Result<Progress>;
}
struct Active {
    walk: Box<dyn Walker>,
    state: Progress,
}
pub struct Scanner {
    sources: Arc<dyn LinkStore>,
    disk: Arc<dyn Discovery>,
    store: Arc<dyn ScanStore>,
    active: Mutex<HashMap<String, Active>>,
    tracker: Mutex<Tracker>,
}
impl Scanner {
    pub fn new(
        sources: Arc<dyn LinkStore>,
        disk: Arc<dyn Discovery>,
        store: Arc<dyn ScanStore>,
    ) -> Self {
        Self {
            sources,
            disk,
            store,
            active: Mutex::new(HashMap::new()),
            tracker: Mutex::new(Tracker::default()),
        }
    }
    pub fn forget(&self, id: &SourceId) -> Result<()> {
        self.tracker.lock().map_err(|_| Error::Storage)?.forget(id);
        Ok(())
    }
    pub fn poll(&self, now: u64, ticket: &str) -> Result<Option<Ready>> {
        let mut items = vec![];
        for link in self
            .sources
            .list()?
            .1
            .into_iter()
            .filter(|l| l.state == "active")
        {
            let limits = self.store.limits(&link.id)?;
            if limits.watch {
                items.push((link, limits));
            }
        }
        Ok(self.tracker.lock().map_err(|_| Error::Storage)?.poll(
            &items,
            self.disk.as_ref(),
            now,
            ticket,
        ))
    }
    pub fn start(&self, id: &SourceId, revision: u64, op: &str) -> Result<Progress> {
        self.start_at(id, revision, op, None, 0)
    }
    pub fn start_at(
        &self,
        id: &SourceId,
        revision: u64,
        op: &str,
        ticket: Option<&str>,
        now: u64,
    ) -> Result<Progress> {
        let mut active = self.active.try_lock().map_err(|_| Error::Busy)?;
        if let Some(run) = self.store.progress(op)? {
            if &run.source != id || revision.checked_add(1) != Some(run.revision) {
                return Err(Error::OperationMismatch);
            }
            return Ok(run);
        }
        if active.len() >= 4 || active.values().any(|a| &a.state.source == id) {
            return Err(Error::Busy);
        }
        let source = self
            .sources
            .list()?
            .1
            .into_iter()
            .find(|s| &s.id == id)
            .ok_or(Error::NotVisible)?;
        if source.revision != revision || source.state != "active" {
            return Err(Error::RevisionConflict);
        }
        let mut limits = self.store.limits(id)?;
        self.tracker.lock().map_err(|_| Error::Storage)?.begin(
            &source,
            &mut limits,
            self.disk.as_ref(),
            ticket,
            now,
        )?;
        let walk = self.disk.walk(&source, limits.clone()).inspect_err(|_| {
            let _ = self.forget(id);
        })?;
        let state = self
            .store
            .begin_limited(op, &source, &limits)
            .inspect_err(|_| {
                let _ = self.forget(id);
            })?;
        active.insert(
            op.to_owned(),
            Active {
                walk,
                state: state.clone(),
            },
        );
        Ok(state)
    }
    pub fn step(&self, op: &str, step: u64, pause: bool) -> Result<Progress> {
        let mut active = self.active.lock().map_err(|_| Error::Busy)?;
        let Some(running) = active.get_mut(op) else {
            return self.store.progress(op)?.ok_or(Error::NotVisible);
        };
        if step < running.state.step {
            return Ok(running.state.clone());
        }
        if step != running.state.step {
            return Err(Error::RevisionConflict);
        }
        if pause {
            let state = self.store.pause(&running.state, false)?;
            active.remove(op);
            return Ok(state);
        }
        let next = running
            .walk
            .next()
            .and_then(|batch| self.store.advance(&running.state, batch));
        match next {
            Ok(next) => {
                if next.phase != "scanning" {
                    active.remove(op);
                } else {
                    running.state = next.clone();
                }
                Ok(next)
            }
            Err(error) => {
                let _ = self.store.pause(&running.state, true);
                active.remove(op);
                Err(error)
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    struct Empty;
    impl Walker for Empty {
        fn next(&mut self) -> Result<Batch> {
            Ok(Batch {
                markers: vec![],
                artwork: vec![],
                folders: vec![],
                entries: vec![],
                last: true,
            })
        }
    }
    struct Stub;
    impl Discovery for Stub {
        fn walk(&self, _: &Link, _: Limits) -> Result<Box<dyn Walker>> {
            Ok(Box::new(Empty))
        }
    }
    impl LinkStore for Stub {
        fn list(&self) -> Result<(u64, Vec<Link>)> {
            Ok((
                1,
                vec![Link {
                    id: SourceId("src".into()),
                    root: "chosen".into(),
                    origin: shijing_domain::library::Origin {
                        chain: vec![1],
                        name: "A".into(),
                    },
                    layout: "content".into(),
                    state: "active".into(),
                    revision: 1,
                    phase: "ready".into(),
                }],
            ))
        }
        fn register(&self, _: &str, _: u64, _: &crate::library::Boundary) -> Result<SourceId> {
            unreachable!()
        }
        fn registered(&self, _: &str) -> Result<Option<SourceId>> {
            unreachable!()
        }
    }
    impl ScanStore for Stub {
        fn progress(&self, _: &str) -> Result<Option<Progress>> {
            Ok(None)
        }
        fn begin(&self, op: &str, s: &Link) -> Result<Progress> {
            Ok(Progress {
                op: op.into(),
                source: s.id.clone(),
                revision: 2,
                step: 0,
                seen: 0,
                updated: 0,
                blocked: 0,
                phase: "scanning".into(),
            })
        }
        fn advance(&self, p: &Progress, batch: Batch) -> Result<Progress> {
            assert!(batch.last);
            Ok(Progress {
                phase: "complete".into(),
                ..p.clone()
            })
        }
        fn pause(&self, _: &Progress, _: bool) -> Result<Progress> {
            unreachable!()
        }
    }
    #[test]
    fn first_writer_and_batch_sequence() {
        let s = Scanner::new(Arc::new(Stub), Arc::new(Stub), Arc::new(Stub));
        let id = SourceId("src".into());
        assert_eq!(s.start(&id, 0, "one"), Err(Error::RevisionConflict));
        s.start(&id, 1, "one").unwrap();
        assert_eq!(s.start(&id, 1, "two"), Err(Error::Busy));
        assert_eq!(s.step("one", 1, false), Err(Error::RevisionConflict));
        assert_eq!(s.step("one", 0, false).unwrap().phase, "complete");
    }
}

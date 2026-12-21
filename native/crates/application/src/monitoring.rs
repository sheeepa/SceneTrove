//! Bounded coalescing of file-system change hints. A scan is still authorized by
//! the current source and revision; no path from a client becomes a read request.
use crate::{discovery::Discovery, library::Link, pack_edits::Limits};
use shijing_domain::{Error, Result, SourceId};
use std::collections::{BTreeSet, HashMap};
pub enum Events {
    Paths(Vec<String>),
    Overflow,
}
pub trait Listener: Send {
    fn take(&mut self) -> Result<Events>;
}
pub struct Ready {
    pub source: SourceId,
    pub revision: u64,
    pub ticket: String,
    pub reason: &'static str,
}
const QUIET: u64 = 1300;
const FALLBACK: u64 = 90_000;
const RECHECK: u64 = 20 * 60_000;
struct Watch {
    channel: Option<Box<dyn Listener>>,
    next: u64,
    due: u64,
    full: Option<&'static str>,
    dirty: BTreeSet<String>,
    sample: Option<Vec<u8>>,
    issued: Option<(String, u64)>,
}
impl Watch {
    fn new(source: &Link, device: &dyn Discovery, now: u64, first: bool, available: bool) -> Self {
        let channel = available.then(|| device.subscribe(source).ok()).flatten();
        let interval = if channel.is_some() { RECHECK } else { FALLBACK };
        Self {
            channel,
            next: now + interval,
            due: now + QUIET,
            full: first.then_some("reopen"),
            dirty: BTreeSet::new(),
            sample: None,
            issued: None,
        }
    }
    fn mark(&mut self, now: u64, reason: Option<&'static str>) {
        self.full = reason.or(self.full);
        self.due = now + QUIET;
        self.sample = None;
        self.issued = None;
    }
    fn changed(&mut self, limits: &Limits, now: u64) {
        if let Some(handle) = &mut self.channel {
            match handle.take() {
                Ok(Events::Paths(items)) => {
                    for path in items {
                        if limits.skips(&format!("{path}/")) {
                            continue;
                        }
                        if self.dirty.len() >= 256 {
                            self.dirty.clear();
                            self.mark(now, Some("overflow"));
                            break;
                        }
                        self.dirty.insert(path);
                        self.mark(now, None);
                    }
                }
                Ok(Events::Overflow) => self.mark(now, Some("overflow")),
                Err(_) => {
                    self.channel = None;
                    self.mark(now, Some("fallback"));
                }
            }
        }
        if now >= self.next && self.full.is_none() {
            self.mark(now, Some("periodic"));
        }
    }
    fn ready(
        &mut self,
        source: &Link,
        device: &dyn Discovery,
        now: u64,
        ticket: &str,
    ) -> Option<Ready> {
        if self.full.is_none() && self.dirty.is_empty() || now < self.due {
            return None;
        }
        if !self.dirty.is_empty() {
            let Ok(snapshot) = device.sample(source, &self.dirty) else {
                self.sample = None;
                self.due = now + QUIET;
                return None;
            };
            if self.sample.as_ref() != Some(&snapshot) {
                self.sample = Some(snapshot);
                self.due = now + 650;
                return None;
            }
        }
        self.issued = Some((ticket.to_owned(), source.revision));
        Some(Ready {
            source: source.id.clone(),
            revision: source.revision,
            ticket: ticket.to_owned(),
            reason: self.full.unwrap_or("changes"),
        })
    }
    fn take(&mut self, ticket: &str, revision: u64, now: u64) -> Result<BTreeSet<String>> {
        if self
            .issued
            .as_ref()
            .is_none_or(|(id, rev)| id != ticket || *rev != revision)
        {
            return Err(Error::RevisionConflict);
        }
        let mut branches = BTreeSet::new();
        if self.full.is_none() {
            for key in &self.dirty {
                let first = key.split('/').next().ok_or(Error::InvalidInput)?;
                if first.is_empty() {
                    return Err(Error::InvalidInput);
                }
                branches.insert(first.to_lowercase());
            }
        }
        self.consumed(now);
        Ok(branches)
    }
    fn consumed(&mut self, now: u64) {
        self.next = now
            + if self.channel.is_some() {
                RECHECK
            } else {
                FALLBACK
            };
        self.dirty.clear();
        self.full = None;
        self.sample = None;
        self.issued = None;
    }
}

#[derive(Default)]
pub struct Tracker {
    items: HashMap<SourceId, Watch>,
}
impl Tracker {
    pub fn poll(
        &mut self,
        links: &[(Link, Limits)],
        device: &dyn Discovery,
        now: u64,
        ticket: &str,
    ) -> Option<Ready> {
        self.items
            .retain(|id, _| links.iter().any(|(s, _)| &s.id == id));
        let mut ready = None;
        for (link, limits) in links {
            let available = self.items.len() < 128;
            let watch = self
                .items
                .entry(link.id.clone())
                .or_insert_with(|| Watch::new(link, device, now, true, available));
            watch.changed(limits, now);
            if ready.is_none() && link.phase == "complete" && !limits.skips("") {
                ready = watch.ready(link, device, now, ticket);
            }
        }
        ready
    }
    pub fn begin(
        &mut self,
        link: &Link,
        limits: &mut Limits,
        device: &dyn Discovery,
        ticket: Option<&str>,
        now: u64,
    ) -> Result<()> {
        if !limits.watch {
            self.items.remove(&link.id);
            if ticket.is_some() {
                return Err(Error::RevisionConflict);
            }
            return Ok(());
        }
        let available = self.items.len() < 128;
        let watch = self
            .items
            .entry(link.id.clone())
            .or_insert_with(|| Watch::new(link, device, now, false, available));
        if let Some(ticket) = ticket {
            if link.phase != "complete" {
                return Err(Error::RevisionConflict);
            }
            watch.changed(limits, now);
            limits.branches = watch.take(ticket, link.revision, now)?;
        } else {
            watch.consumed(now);
        }
        Ok(())
    }
    pub fn forget(&mut self, source: &SourceId) {
        self.items.remove(source);
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::discovery::Walker;
    use shijing_domain::library::Origin;
    struct NoWatch;
    impl Discovery for NoWatch {
        fn walk(&self, _: &Link, _: Limits) -> Result<Box<dyn Walker>> {
            Err(Error::Blocked)
        }
    }
    struct Overrun;
    impl Listener for Overrun {
        fn take(&mut self) -> Result<Events> {
            Ok(Events::Overflow)
        }
    }
    fn input() -> Link {
        Link {
            id: SourceId("source".into()),
            root: "root".into(),
            layout: "content".into(),
            state: "active".into(),
            phase: "complete".into(),
            revision: 1,
            origin: Origin {
                name: "root".into(),
                chain: vec![1],
            },
        }
    }
    #[test]
    fn fallback_is_bounded_and_tickets_bound_to_revision() {
        let mut t = Tracker::default();
        let mut limits = Limits {
            watch: true,
            ..Default::default()
        };
        let link = input();
        let links = [(link.clone(), limits.clone())];
        assert!(t.poll(&links, &NoWatch, 0, "none").is_none());
        let catchup = t.poll(&links, &NoWatch, QUIET, "first").unwrap();
        assert_eq!(catchup.reason, "reopen");
        assert_eq!(
            t.begin(&link, &mut limits, &NoWatch, Some("other"), QUIET),
            Err(Error::RevisionConflict)
        );
        t.begin(&link, &mut limits, &NoWatch, Some("first"), QUIET)
            .unwrap();
        assert!(t.poll(&links, &NoWatch, FALLBACK, "before").is_none());
        assert!(
            t.poll(&links, &NoWatch, 2 * QUIET + FALLBACK, "dirty")
                .is_none()
        );
        let next = t
            .poll(&links, &NoWatch, 3 * QUIET + FALLBACK, "next")
            .unwrap();
        assert_eq!(next.reason, "periodic");
        t.forget(&link.id);
        assert_eq!(
            t.begin(
                &link,
                &mut limits,
                &NoWatch,
                Some("next"),
                4 * QUIET + FALLBACK
            ),
            Err(Error::RevisionConflict)
        );
    }
    #[test]
    fn overflow_reconciles_all_and_manual_pause_is_respected() {
        let mut state = Watch::new(&input(), &NoWatch, 1, false, false);
        state.channel = Some(Box::new(Overrun));
        let limits = Limits::default();
        state.changed(&limits, 100);
        state.channel = None;
        assert!(state.ready(&input(), &NoWatch, 101, "early").is_none());
        assert_eq!(
            state
                .ready(&input(), &NoWatch, 100 + QUIET, "ready")
                .unwrap()
                .reason,
            "overflow"
        );
        assert!(state.take("ready", 1, 100 + QUIET).unwrap().is_empty());
        let mut t = Tracker::default();
        let mut link = input();
        link.phase = "paused".into();
        let links = [(link, limits)];
        assert!(t.poll(&links, &NoWatch, 0, "none").is_none());
        assert!(t.poll(&links, &NoWatch, 2 * QUIET, "none").is_none());
    }
}

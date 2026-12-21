//! Check only an explicitly chosen root. A ticket never grants access after restart.
use shijing_domain::{
    Error, Result, SourceId,
    library::{Origin, Relation},
};
use std::{
    collections::HashMap,
    sync::{Arc, Mutex},
};

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Boundary {
    pub root: String,
    pub origin: Origin,
    pub layout: String,
    pub nested: usize,
    pub ignored: usize,
    pub descriptor_count: usize,
    pub loose: usize,
}
#[derive(Clone, Debug)]
pub struct Link {
    pub id: SourceId,
    pub root: String,
    pub origin: Origin,
    pub layout: String,
    pub state: String,
    pub revision: u64,
    pub phase: String,
}
pub trait SourceProbe: Send + Sync {
    fn boundary(&self, path: &str) -> Result<Boundary>;
}
#[derive(Default)]
pub struct Processing {
    pub packs: u64,
    pub selectable: u64,
    pub seen: u64,
    pub files: u64,
    pub pending_packages: u64,
    pub pending_previews: u64,
}
pub type Overview = (u64, Vec<(Link, Processing)>);

pub trait LinkStore: Send + Sync {
    fn overview(&self) -> Result<Overview> {
        let (revision, links) = self.list()?;
        Ok((
            revision,
            links
                .into_iter()
                .map(|l| (l, Processing::default()))
                .collect(),
        ))
    }
    fn list(&self) -> Result<(u64, Vec<Link>)>;
    fn register(&self, operation: &str, revision: u64, chosen: &Boundary) -> Result<SourceId>;
    fn registered(&self, operation: &str) -> Result<Option<SourceId>>;
}
#[derive(Clone)]
pub struct Preview {
    pub chosen: Boundary,
    pub relation: Relation,
    pub related: Option<SourceId>,
    pub revision: u64,
    created: u64,
}
// A detached link retains its exact identity for a reconnect. Only an explicit
// disconnect releases the containing scope. Offline/review states remain protected.
fn related(origin: &Origin, items: &[Link]) -> Result<(Relation, Option<SourceId>)> {
    let mut result = (Relation::Distinct, None);
    let mut history = None;
    for link in items {
        let relation = origin.relation(&link.origin)?;
        if link.state == "disabled" {
            if relation == Relation::Duplicate {
                history = Some(link.id.clone());
            }
            continue;
        }
        match relation {
            Relation::Distinct => (),
            Relation::SameName => result = (relation, None),
            _ => return Ok((relation, Some(link.id.clone()))),
        }
    }
    Ok(if history.is_some() {
        (Relation::Duplicate, history)
    } else {
        result
    })
}
pub fn compare(origin: &Origin, items: &[Link]) -> Result<Relation> {
    Ok(related(origin, items)?.0)
}

pub fn allow_reconnect(source: &Link, items: &[Link]) -> Result<()> {
    for other in items
        .iter()
        .filter(|other| other.id != source.id && other.state != "disabled")
    {
        if matches!(
            source.origin.relation(&other.origin)?,
            Relation::Nested | Relation::Duplicate
        ) {
            return Err(Error::RevisionConflict);
        }
    }
    Ok(())
}
pub struct Library {
    pub imports: Option<Arc<crate::imports::Imports>>,
    pub observer: Option<Arc<crate::observer::Observer>>,
    pub shipments: Option<Arc<crate::shipment::Planner>>,
    pub targets: Option<Arc<crate::targets::Targets>>,
    pub smart: Option<Arc<crate::smart::Smart>>,
    pub delivery: Option<Arc<dyn crate::delivery::Service>>,
    pub projects: Option<crate::inspection::ReadOnly>,
    pub covers: Option<crate::packs::Covers>,
    pub management: Option<Arc<dyn crate::pack_edits::Management>>,
    pub extensions: Option<crate::extensions::Host>,
    pub workshop: Option<crate::workshop::Bench>,
    pub studio: Option<crate::production::Studio>,
    pub curation: Option<crate::relations::Curation>,
    pub ledger: Option<crate::provenance::Ledger>,
    pub health: Option<Arc<dyn crate::health::HealthRead>>,
    pub packages: Option<crate::packages::Packages>,
    pub care: Option<crate::care::Care>,
    pub scanner: Option<crate::discovery::Scanner>,
    pub media: Option<crate::media::Media>,
    probe: Arc<dyn SourceProbe>,
    pub store: Arc<dyn LinkStore>,
    pending: Mutex<HashMap<String, Preview>>,
}
impl Library {
    pub fn new(probe: Arc<dyn SourceProbe>, store: Arc<dyn LinkStore>) -> Self {
        Self {
            imports: None,
            observer: None,
            shipments: None,
            targets: None,
            smart: None,
            delivery: None,
            projects: None,
            care: None,
            packages: None,
            extensions: None,
            workshop: None,
            studio: None,
            curation: None,
            ledger: None,
            health: None,
            covers: None,
            management: None,
            scanner: None,
            media: None,
            probe,
            store,
            pending: Mutex::new(HashMap::new()),
        }
    }
    pub fn preview(&self, path: &str, ticket: &str, now: u64) -> Result<Preview> {
        let chosen = self.probe.boundary(path)?;
        let (revision, links) = self.store.list()?;
        let (relation, related) = related(&chosen.origin, &links)?;
        let preview = Preview {
            chosen,
            relation,
            related,
            revision,
            created: now,
        };
        let mut pending = self.pending.lock().map_err(|_| Error::Storage)?;
        pending.retain(|_, p| now.saturating_sub(p.created) < 300);
        if pending.len() >= 32
            || pending.contains_key(ticket)
            || self.store.registered(ticket)?.is_some()
        {
            return Err(Error::Busy);
        }
        if matches!(relation, Relation::Distinct | Relation::SameName) {
            pending.insert(ticket.to_string(), preview.clone());
        }
        Ok(preview)
    }
    pub fn cancel(&self, ticket: &str) -> Result<()> {
        self.pending
            .lock()
            .map_err(|_| Error::Storage)?
            .remove(ticket);
        Ok(())
    }
    pub fn confirm(&self, ticket: &str, now: u64) -> Result<SourceId> {
        if let Some(id) = self.store.registered(ticket)? {
            return Ok(id);
        }
        let p = self
            .pending
            .lock()
            .map_err(|_| Error::Storage)?
            .remove(ticket)
            .ok_or(Error::RevisionConflict)?;
        if now.saturating_sub(p.created) >= 300
            || p.chosen != self.probe.boundary(&p.chosen.root)?
        {
            return Err(Error::RevisionConflict);
        }
        self.store.register(ticket, p.revision, &p.chosen)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn inactive_ancestor_releases_only_its_scope() {
        let item = |id: &str, state: &str, chain: Vec<u8>| Link {
            id: SourceId(id.into()),
            root: id.into(),
            origin: Origin {
                name: id.into(),
                chain,
            },
            layout: "content".into(),
            state: state.into(),
            revision: 1,
            phase: "paused".into(),
        };
        let detached = item("parent", "disabled", vec![1]);
        let sub = item("child", "active", vec![1, 2]);
        assert_eq!(
            compare(&sub.origin, std::slice::from_ref(&detached)),
            Ok(Relation::Distinct)
        );
        assert_eq!(
            compare(&detached.origin, std::slice::from_ref(&detached)),
            Ok(Relation::Duplicate)
        );
        for state in ["active", "offline", "review"] {
            let parent = item("parent", state, vec![1]);
            assert_eq!(
                compare(&sub.origin, std::slice::from_ref(&parent)),
                Ok(Relation::Nested)
            );
            assert_eq!(
                allow_reconnect(&sub, &[parent]),
                Err(Error::RevisionConflict)
            );
        }
        assert_eq!(
            related(&detached.origin, &[detached.clone(), sub.clone()]),
            Ok((Relation::Nested, Some(sub.id.clone())))
        );
        assert!(allow_reconnect(&detached, &[sub]).is_err());
    }
    struct Memory;
    impl SourceProbe for Memory {
        fn boundary(&self, path: &str) -> Result<Boundary> {
            Ok(Boundary {
                root: path.into(),
                origin: Origin {
                    chain: vec![1],
                    name: "pack".into(),
                },
                layout: "content".into(),
                nested: 1,
                ignored: 0,
                descriptor_count: 0,
                loose: 1,
            })
        }
    }
    impl LinkStore for Memory {
        fn list(&self) -> Result<(u64, Vec<Link>)> {
            Ok((41, vec![]))
        }
        fn registered(&self, _: &str) -> Result<Option<SourceId>> {
            Ok(None)
        }
        fn register(&self, op: &str, v: u64, _: &Boundary) -> Result<SourceId> {
            assert_eq!(v, 41);
            Ok(SourceId(op.to_string()))
        }
    }
    #[test]
    fn ticket_expires_and_cannot_be_reused_after_cancel() {
        let lib = Library::new(Arc::new(Memory), Arc::new(Memory));
        lib.preview("input", "ticket", 0).unwrap();
        lib.cancel("ticket").unwrap();
        assert_eq!(lib.confirm("ticket", 1), Err(Error::RevisionConflict));
        lib.preview("input", "timeout", 2).unwrap();
        assert_eq!(lib.confirm("timeout", 302), Err(Error::RevisionConflict));
        lib.preview("input", "yes", 302).unwrap();
        assert_eq!(lib.confirm("yes", 303), Ok(SourceId("yes".into())));
    }
}

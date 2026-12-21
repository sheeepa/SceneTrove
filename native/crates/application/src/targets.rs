//! Core owns the target list and issues a fresh binding for each review.
use crate::library::LinkStore;
use shijing_domain::{
    Error, Result,
    inspection::Descriptor,
    library::Origin,
    target::{self, Condition},
};
use std::sync::{Arc, Mutex};

#[derive(Clone)]
pub struct Project {
    pub id: String,
    pub descriptor: String,
    pub rehearsal: bool,
    pub facts: Descriptor,
    pub identity: String,
    /// Private mailbox identity and filesystem change time. Independent of the durable project ID.
    pub activity: [u8; 32],
}
pub struct Card {
    pub id: String,
    pub project: Option<Project>,
    pub condition: Condition,
}
pub trait ProjectStore: Send + Sync {
    fn origin(&self) -> Result<Origin>;
    fn create(&self, operation: &str) -> Result<String>;
    fn inspect(&self, id: &str) -> Result<Project>;
    fn registered(&self) -> Result<Vec<String>>;
    fn editor_present(&self) -> Result<bool>;
}
pub struct Targets {
    registry: Arc<dyn ProjectStore>,
    links: Arc<dyn LinkStore>,
    slot: Mutex<()>,
}
impl Targets {
    pub fn new(registry: Arc<dyn ProjectStore>, links: Arc<dyn LinkStore>) -> Self {
        Self {
            registry,
            links,
            slot: Mutex::new(()),
        }
    }
    fn assess(&self, id: &str) -> Result<Card> {
        target::check_key(id)?;
        let Ok(project) = self.registry.inspect(id) else {
            return Ok(Card {
                id: id.into(),
                project: None,
                condition: Condition::Changed,
            });
        };
        let links = self.links.list()?.1;
        let condition = target::condition(
            &project.facts,
            links.iter().map(|x| &x.origin),
            self.registry.editor_present(),
        );
        Ok(Card {
            id: id.into(),
            project: Some(project),
            condition,
        })
    }
    pub fn create(&self, operation: &str) -> Result<Card> {
        self.open(operation, false)
    }
    pub fn rehearsal(&self, operation: &str) -> Result<Project> {
        let card = self.open(operation, true)?;
        if card.condition != Condition::Closed {
            return Err(Error::Blocked);
        }
        card.project.filter(|p| p.rehearsal).ok_or(Error::Blocked)
    }
    fn open(&self, operation: &str, rehearsal: bool) -> Result<Card> {
        let _serial = self.slot.try_lock().map_err(|_| Error::Busy)?;
        if operation.len() != 32 || !operation.bytes().all(|v| v.is_ascii_hexdigit()) {
            return Err(Error::InvalidInput);
        }
        let links = self.links.list()?.1;
        target::distinct(&self.registry.origin()?, links.iter().map(|s| &s.origin))?;
        if self.registry.editor_present()? {
            return Err(Error::Busy);
        }
        let id = if rehearsal {
            self.registry.create(&format!("verify-{operation}"))?
        } else {
            self.registry.create(operation)?
        };
        self.assess(&id)
    }
    pub fn list(&self) -> Result<Vec<Card>> {
        let _serial = self.slot.try_lock().map_err(|_| Error::Busy)?;
        self.registry
            .registered()?
            .iter()
            .map(|v| self.assess(v))
            .collect()
    }
    pub fn running(&self, id: &str) -> Result<Project> {
        let card = self.assess(id)?;
        if card.condition != Condition::Editor {
            return Err(Error::CapabilityDenied);
        }
        card.project.ok_or(Error::Blocked)
    }
    pub fn closed(&self, id: &str) -> Result<Project> {
        let card = self.assess(id)?;
        if card.condition != Condition::Closed {
            return Err(Error::Blocked);
        }
        card.project.filter(|v| !v.rehearsal).ok_or(Error::Blocked)
    }
}

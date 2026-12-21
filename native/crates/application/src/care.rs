//! Recheck roots without enumerating files. Reconnection never assumes a replacement is the same source.
use crate::library::{Library, Link};
use shijing_domain::{Error, Result, SourceId};

pub trait Backup: Send + Sync {
    fn save(&self, operation: &str) -> Result<u64>;
}
pub trait SourceStateStore: Send + Sync {
    fn set(&self, source: &Link, to: &str, op: &str) -> Result<()>;
    fn recorded(&self, id: &SourceId, revision: u64, to: &str, op: &str) -> Result<bool>;
}
pub trait Presence: Send + Sync {
    fn present(&self, source: &Link) -> Result<()>;
}
pub struct Care {
    pub backup: Box<dyn Backup>,
    pub states: std::sync::Arc<dyn SourceStateStore>,
    pub presence: Box<dyn Presence>,
}
impl Library {
    pub fn verify_roots(&self) -> Result<()> {
        let Some(care) = &self.care else {
            return Ok(());
        };
        for s in self
            .store
            .list()?
            .1
            .into_iter()
            .filter(|l| l.state == "active")
        {
            if let Err(e) = care.presence.present(&s) {
                let to = if e == Error::RevisionConflict {
                    "review"
                } else {
                    "offline"
                };
                match care
                    .states
                    .set(&s, to, &format!("auto-{}-{}", s.id.0, s.revision))
                {
                    Ok(()) | Err(Error::RevisionConflict) => (),
                    Err(e) => return Err(e),
                }
            }
        }
        Ok(())
    }
    pub fn connection(&self, id: &SourceId, revision: u64, enabled: bool, op: &str) -> Result<()> {
        let care = self.care.as_ref().ok_or(Error::CapabilityDenied)?;
        let to = if enabled { "active" } else { "disabled" };
        if care.states.recorded(id, revision, to, op)? {
            return Ok(());
        }
        let link = self
            .store
            .list()?
            .1
            .into_iter()
            .find(|l| &l.id == id)
            .ok_or(Error::NotVisible)?;
        if link.revision != revision || link.state == to {
            return Err(Error::RevisionConflict);
        }
        if enabled {
            care.presence.present(&link)?;
        }
        care.states.set(&link, to, op)?;
        if let Some(scanner) = &self.scanner {
            scanner.forget(id)?;
        }
        Ok(())
    }
}

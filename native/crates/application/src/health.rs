//! Read-only health projection for the active scope.
use shijing_domain::{Result, SourceId};
use std::collections::BTreeMap;

#[derive(Default, Clone)]
pub struct Group {
    pub files: usize,
    pub previews: usize,
    pub selectable: usize,
}
#[derive(Default)]
pub struct Health {
    pub discovered: usize,
    pub visible: usize,
    pub matched: usize,
    pub previews: usize,
    pub selectable: usize,
    pub unknown: usize,
    pub level_owned: usize,
    pub stale: usize,
    pub absent: usize,
    pub skipped: usize,
    pub conflict: usize,
    pub uncertain_mount: usize,
    pub pending: usize,
    pub unresolved: usize,
    pub groups: BTreeMap<(String, String), Group>,
    pub reasons: BTreeMap<String, usize>,
}
pub trait HealthRead: Send + Sync {
    fn health(&self, id: &SourceId) -> Result<(u64, u64, Health)>;
}

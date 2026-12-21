//! Product checks for manifests supplied by the search project.
//! The provider owns extraction, embedding and ranking.
use crate::{Error, Result, retrieval::Space};
pub type Digest = [u8; 32];

#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum Role {
    Documents,
    Pictures,
    VisualNeighbors,
}
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Lane {
    pub role: Role,
    pub space: Space,
    pub query_recipe: Digest,
    pub source_recipe: Digest,
    pub authorized_set: Digest,
    pub content: Digest,
    pub rows: u64,
    pub candidates: u64,
}
impl Lane {
    pub fn accepts(&self, observed: &Self) -> bool {
        self == observed
            && self.space.permits(&observed.space)
            && self.rows > 0
            && self.rows <= self.candidates
            && self.query_recipe != [0; 32]
            && self.source_recipe != [0; 32]
            && self.authorized_set != [0; 32]
            && self.content != [0; 32]
    }
    pub fn shares_query(&self, other: &Self) -> bool {
        self.space.permits(&other.space)
            && self.query_recipe == other.query_recipe
            && self.query_recipe != [0; 32]
            && self.role != Role::VisualNeighbors
            && other.role != Role::VisualNeighbors
    }
    pub fn reusable(&self, old: &Self) -> bool {
        self.accepts(old)
    }
}
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Manifest {
    pub seal: Digest,
    pub config: u64,
    pub scope: u64,
    pub catalog: u64,
    pub lanes: Vec<Lane>,
}
impl Manifest {
    pub fn validate(&self, measured: &Self) -> Result<()> {
        if self != measured
            || self.seal == [0; 32]
            || self.config == 0
            || self.lanes.is_empty()
            || self.lanes.len() > 3
        {
            return Err(Error::RevisionConflict);
        }
        let mut used = std::collections::HashSet::new();
        for (e, m) in self.lanes.iter().zip(&measured.lanes) {
            if !used.insert(e.role)
                || !e.accepts(m)
                || e.authorized_set != self.lanes[0].authorized_set
                || e.candidates != self.lanes[0].candidates
            {
                return Err(Error::Blocked);
            }
        }
        Ok(())
    }
    pub fn includes(&self, role: Role) -> bool {
        self.lanes.iter().any(|r| r.role == role)
    }
}

//! Only externally established, exact protocol identities are accepted.
use crate::{AssetId, Error, Result, Revision};
use std::collections::{HashMap, HashSet};

#[derive(Debug, Clone, Copy, Eq, PartialEq)]
pub enum Modality {
    Text,
    Picture,
    Combined,
}
#[derive(Debug, Clone, Eq, PartialEq)]
pub struct Space {
    pub model: String,
    pub revision: String,
    pub weights: [u8; 32],
    pub protocol: [u8; 32],
    pub dimension: usize,
    pub storage: String,
    pub backend: String,
    pub metric: String,
    pub normalized: bool,
}
impl Space {
    pub fn supported(&self) -> bool {
        !self.model.is_empty()
            && !self.revision.is_empty()
            && self.weights != [0; 32]
            && self.protocol != [0; 32]
            && (1..=65536).contains(&self.dimension)
            && self.storage == "f32"
            && !self.backend.is_empty()
            && self.metric == "cosine"
            && self.normalized
    }
    pub fn permits(&self, other: &Self) -> bool {
        self.supported() && self == other
    }
}
#[derive(Debug, Clone, Eq, PartialEq)]
pub struct Stamp {
    pub request: String,
    pub reference: Option<crate::binding::Digest>,
    pub scope_handle: String,
    pub scope: u64,
    pub catalog: u64,
    pub evidence: u64,
    pub index: u64,
    pub config: u64,
    pub epoch: u64,
    pub limit: usize,
    pub deadline_ms: u64,
}
#[derive(Clone, Debug, PartialEq)]
pub struct Hit {
    pub id: AssetId,
    pub revision: Revision,
    pub score: f32,
    pub rank: usize,
}
#[derive(Clone, Debug)]
pub struct Ranking {
    pub stamp: Stamp,
    pub space: Space,
    pub hits: Vec<Hit>,
    pub screened: usize,
    pub truncated: bool,
}
impl Ranking {
    pub fn check(
        &self,
        expected: &Stamp,
        space: &Space,
        allowed: &HashMap<&AssetId, Revision>,
    ) -> Result<()> {
        if &self.stamp != expected
            || !space.permits(&self.space)
            || self.hits.len() > expected.limit
            || self.screened > allowed.len()
            || self.hits.len() > self.screened
            || expected.request.is_empty()
            || expected.scope_handle.is_empty()
            || expected.limit == 0
            || (self.hits.len() < self.screened && !self.truncated)
            || self
                .hits
                .windows(2)
                .any(|pair| pair[0].score < pair[1].score)
        {
            return Err(Error::RevisionConflict);
        }
        let mut used = HashSet::new();
        for (n, h) in self.hits.iter().enumerate() {
            if h.rank != n + 1
                || !h.score.is_finite()
                || allowed.get(&h.id) != Some(&h.revision)
                || !used.insert(&h.id)
            {
                return Err(Error::Blocked);
            }
        }
        Ok(())
    }
}

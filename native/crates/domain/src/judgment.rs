//! The search project produces evidence. Only Core can authorize a feature and present a verified subset.
use crate::{
    AssetId, Error, Result, Revision,
    binding::Digest,
    retrieval::{Hit, Stamp},
};
use std::collections::{HashMap, HashSet};

#[derive(Debug, Clone, PartialEq, Eq)]
pub enum ImageOrigin {
    Library(AssetId, Revision),
    External,
}
/// Issued by the authenticated session after resolving a current, authorized image.
/// A provider gets the opaque token and never receives a pathname.
#[derive(Debug, Clone)]
pub struct ImageGrant {
    pub origin: ImageOrigin,
    pub token: Digest,
    pub instance: String,
    pub scope: u64,
    pub catalog: u64,
    pub index: u64,
    pub expires_ms: u64,
    pub duplicate_group: HashSet<AssetId>,
}
impl ImageGrant {
    pub fn validate(
        &self,
        instance: &str,
        stamp: &Stamp,
        allowed: &HashMap<&AssetId, Revision>,
        now: u64,
    ) -> Result<()> {
        if self.token == [0; 32]
            || self.instance != instance
            || self.expires_ms <= now
            || (self.catalog, self.scope, self.index) != (stamp.catalog, stamp.scope, stamp.index)
            || stamp.reference != Some(self.token)
        {
            return Err(Error::CapabilityDenied);
        }
        if let ImageOrigin::Library(id, revision) = &self.origin
            && allowed.get(id) != Some(revision)
        {
            return Err(Error::NotVisible);
        }
        Ok(())
    }
    pub fn omitted(&self, id: &AssetId) -> bool {
        matches!(&self.origin,ImageOrigin::Library(owner,_) if owner==id)
            || self.duplicate_group.contains(id)
    }
}
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Judgment {
    Confirmed,
    Forbidden,
    Insufficient,
}
#[derive(Debug, Clone)]
pub struct Assessment {
    pub stamp: Stamp,
    pub assessed: Vec<(AssetId, Revision, Judgment)>,
}
impl Assessment {
    pub fn retain(&self, request: &Stamp, fast: &[Hit]) -> Result<Vec<Hit>> {
        if &self.stamp != request || self.assessed.len() != fast.len() {
            return Err(Error::RevisionConflict);
        }
        let mut approved = Vec::new();
        for ((id, revision, decision), hit) in self.assessed.iter().zip(fast) {
            if id != &hit.id || revision != &hit.revision {
                return Err(Error::RevisionConflict);
            }
            if *decision == Judgment::Confirmed {
                approved.push(hit.clone())
            }
        }
        Ok(approved)
    }
}
#[derive(Debug, Clone)]
pub struct Refinement {
    pub stamp: Stamp,
    pub issued: Vec<(AssetId, Revision)>,
    pub permutation: Vec<usize>,
}
impl Refinement {
    /// Exact issued identities and revisions are checked before reordering. Never replace evidence or add an ID.
    pub fn apply(&self, stamp: &Stamp, fast: &mut [Hit], now: u64) -> bool {
        if &self.stamp != stamp
            || now >= stamp.deadline_ms
            || self.issued.len() != fast.len()
            || self.permutation.len() != fast.len()
            || self.permutation.iter().any(|&k| k >= fast.len())
            || self.permutation.iter().collect::<HashSet<_>>().len() != fast.len()
            || self
                .issued
                .iter()
                .zip(fast.iter())
                .any(|((a, v), b)| *a != b.id || *v != b.revision)
        {
            return false;
        }
        let order = self
            .permutation
            .iter()
            .map(|&k| fast[k].clone())
            .collect::<Vec<_>>();
        fast.clone_from_slice(&order);
        true
    }
}

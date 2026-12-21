#![forbid(unsafe_code)]

#[derive(Clone, Debug, PartialEq, Eq, Hash, PartialOrd, Ord)]
pub struct AssetId(pub String);
#[derive(Clone, Debug, PartialEq, Eq, Hash)]
pub struct SourceId(pub String);
#[derive(Clone, Copy, Debug, PartialEq, Eq, PartialOrd, Ord)]
pub struct Revision(pub u64);

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Error {
    NotVisible,
    ScopeChanged,
    InvalidInput,
    ListExpired,
    RevisionConflict,
    Busy,
    Blocked,
    OperationMismatch,
    CapabilityDenied,
    ProviderUnavailable,
    Storage,
}
pub type Result<T> = std::result::Result<T, Error>;

pub fn require_revision(current: Revision, expected: Revision) -> Result<()> {
    if current == expected {
        Ok(())
    } else {
        Err(Error::RevisionConflict)
    }
}
pub mod binding;
pub mod bridge;
pub mod catalog;
pub mod extensions;
pub mod geometry;
pub mod inspection;
pub mod judgment;
pub mod media;
pub mod object;
pub mod outputs;
pub mod pack_tree;
pub mod packages;
pub mod production;
pub mod provenance;
pub mod relations;
pub mod representation;
pub mod retrieval;
pub mod search;
pub mod selection;
pub mod transfer;
pub mod work;

pub mod distribution;
pub mod library;

pub mod target;

pub mod qualification;

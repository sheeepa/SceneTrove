#![forbid(unsafe_code)]
use shijing_domain::{AssetId, Result, Revision, require_revision};

pub mod extensions;
pub mod formats;
pub mod processing;
pub mod production;
pub mod provenance;
pub mod relations;
pub mod workshop;
pub trait AssetRevision {
    fn current(&self, id: &AssetId) -> Result<Revision>;
}
pub fn ensure_current(port: &impl AssetRevision, id: &AssetId, expected: Revision) -> Result<()> {
    require_revision(port.current(id)?, expected)
}

#[cfg(test)]
mod tests {
    use super::*;
    use shijing_domain::Error;
    struct Fake;
    impl AssetRevision for Fake {
        fn current(&self, id: &AssetId) -> Result<Revision> {
            (id.0 == "a")
                .then_some(Revision(2))
                .ok_or(Error::NotVisible)
        }
    }
    #[test]
    fn rejects_missing_and_stale() {
        assert_eq!(
            ensure_current(&Fake, &AssetId("x".into()), Revision(2)),
            Err(Error::NotVisible)
        );
        assert_eq!(
            ensure_current(&Fake, &AssetId("a".into()), Revision(1)),
            Err(Error::RevisionConflict)
        );
        assert!(ensure_current(&Fake, &AssetId("a".into()), Revision(2)).is_ok());
    }
}
pub mod bridge;
pub mod browse;
pub mod caption;
pub mod care;
pub mod catalog;
pub mod cleanup;
pub mod encoding;
pub mod generations;
pub mod health;
pub mod indexer;
pub mod inspection;
pub mod intake;
pub mod maintenance;
pub mod matrix;
pub mod pack_edits;
pub mod packages;
pub mod packs;
pub mod plan;
pub mod publish;
pub mod rank;
pub mod reference;
pub mod scan;
pub mod screen;
pub mod selection;
pub mod semantic;
pub mod shipment;
pub mod smart;
pub mod work;

pub mod distribution;
pub mod library;

pub mod delivery;
pub mod discovery;
pub mod folders;
pub mod media;
pub mod monitoring;

pub mod activity;
pub mod observer;
pub mod targets;

pub mod qualification;

pub mod imports;
pub mod verification;

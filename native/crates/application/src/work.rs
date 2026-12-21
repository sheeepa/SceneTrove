use shijing_domain::{
    AssetId, Result,
    catalog::Asset,
    work::{Action, Eligibility},
};
use std::collections::BTreeMap;

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Job {
    pub id: AssetId,
    pub revision: u64,
    pub state: String,
    pub eligibility: Eligibility,
    pub source: String,
    pub error: String,
    pub attempts: u32,
    pub generation: u64,
}
pub struct Lease {
    pub asset: Asset,
    pub generation: u64,
    pub scope: u64,
    pub until: u64,
    pub algorithm: u64,
}
pub enum Outcome<'a> {
    Thumbnail(&'a [u8]),
    InvalidImage,
    Transient,
}
pub trait JobStore: Send + Sync {
    fn queue(&self, a: &Asset) -> Result<()>;
    fn jobs(&self) -> Result<Vec<Job>>;
    fn act(&self, action: Action, selected: &[Job]) -> Result<Vec<AssetId>>;
    fn claim(&self, now: u64) -> Result<Option<Lease>>;
    fn finish(&self, lease: &Lease, now: u64, result: Outcome) -> Result<()>;
}
pub fn failures(jobs: &[Job]) -> BTreeMap<(&str, &str), usize> {
    let mut groups = BTreeMap::new();
    for j in jobs
        .iter()
        .filter(|j| j.state == "failed" && j.eligibility == Eligibility::Ready)
    {
        *groups
            .entry((j.source.as_str(), j.error.as_str()))
            .or_default() += 1;
    }
    groups
}

/// One independent library session can prepare either a model generation or a file
/// handoff. Read-only catalog, search and history requests do not acquire a permit.
#[derive(Default)]
pub struct BulkWork {
    busy: std::sync::atomic::AtomicBool,
}

#[must_use]
pub struct WorkPermit(std::sync::Arc<BulkWork>);
impl BulkWork {
    pub fn try_begin(self: &std::sync::Arc<Self>) -> Result<WorkPermit> {
        use std::sync::atomic::Ordering;
        self.busy
            .compare_exchange(false, true, Ordering::Acquire, Ordering::Relaxed)
            .map_err(|_| shijing_domain::Error::Busy)?;
        Ok(WorkPermit(self.clone()))
    }
}
impl Drop for WorkPermit {
    fn drop(&mut self) {
        self.0
            .busy
            .store(false, std::sync::atomic::Ordering::Release);
    }
}

#[cfg(test)]
mod scheduling_tests {
    use super::*;
    use std::sync::Arc;
    #[test]
    fn rejection_and_release_travel_with_the_permit() {
        let work = Arc::new(BulkWork::default());
        let lease = work.try_begin().unwrap();
        let peer = work.clone();
        std::thread::spawn(move || {
            assert!(matches!(peer.try_begin(), Err(shijing_domain::Error::Busy)));
            drop(lease);
        })
        .join()
        .unwrap();
        let _new = work.try_begin().unwrap();
        assert!(Arc::new(BulkWork::default()).try_begin().is_ok());
    }
}

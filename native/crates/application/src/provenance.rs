use shijing_domain::{
    AssetId, Result,
    provenance::{Change, Sheet, Summary},
};
pub trait Register: Send + Sync {
    fn rights(&self, id: &AssetId) -> Result<Sheet>;
    fn update(&self, op: &str, digest: &[u8; 32], c: &Change) -> Result<u64>;
    fn summary(&self, scene: &str, revision: u64) -> Result<Summary>;
}

pub struct Ledger {
    pub store: std::sync::Arc<dyn Register>,
    pub fingerprint: fn(&[u8]) -> Result<[u8; 32]>,
}

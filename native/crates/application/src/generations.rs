//! Independent, revocable proof of the selected derivative. Never restores catalog rows.
use shijing_domain::{
    Error, Result,
    binding::{Digest, Manifest},
};

#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub struct Pointer {
    pub seal: Digest,
    pub config: u64,
    pub scope: u64,
    pub catalog: u64,
}
#[derive(Clone, Copy, Default, PartialEq, Eq, Debug)]
pub struct Head {
    pub epoch: u64,
    pub active: Option<Pointer>,
    pub previous: Option<Pointer>,
}
pub trait IndexStore: Send + Sync {
    fn head(&self) -> Result<Head>;
    fn confirm(&self, head: Head) -> Result<()>;
    /// Notify open clients when availability changes without creating a new catalog revision.
    fn announce(&self, epoch: u64) -> Result<()> {
        let _ = epoch;
        Ok(())
    }
    /// Compare the pointer, catalog and scope inside the same transaction.
    fn exchange(&self, expected: Head, next: Pointer) -> Result<Head>;
}
pub trait Inspection {
    /// Check bytes, protocol, license and fixed sample compatibility outside the SQLite writer.
    /// Failure to prove any prerequisite must return an error.
    fn inspect(&self, seal: &Digest) -> Result<Manifest>;
}
pub enum Intent {
    Install,
    Rollback,
}
pub fn activate(
    store: &dyn IndexStore,
    inspector: &dyn Inspection,
    expected: Head,
    intent: Intent,
    plan: &Manifest,
    cancelled: impl Fn() -> bool,
) -> Result<Head> {
    let binding = Pointer {
        seal: plan.seal,
        config: plan.config,
        scope: plan.scope,
        catalog: plan.catalog,
    };
    if cancelled() {
        return Err(Error::Blocked);
    }
    if store.head()? != expected
        || expected.active == Some(binding)
        || (matches!(intent, Intent::Rollback) && expected.previous != Some(binding))
    {
        return Err(Error::RevisionConflict);
    }
    let measured = inspector.inspect(&binding.seal)?;
    plan.validate(&measured)?;
    if cancelled() {
        return Err(Error::Blocked);
    }
    store.exchange(expected, binding)
}
/// Require an exact, fresh recheck on reopen. A stale pointer is only historical metadata.
pub fn reopen(
    store: &dyn IndexStore,
    inspector: &dyn Inspection,
    plan: &Manifest,
    version: &crate::catalog::Version,
) -> Result<Head> {
    let before = store.head()?;
    let pointer = before.active.ok_or(Error::ProviderUnavailable)?;
    if (pointer.scope, pointer.catalog) != (version.scope, version.catalog)
        || (pointer.scope, pointer.catalog, pointer.config, pointer.seal)
            != (plan.scope, plan.catalog, plan.config, plan.seal)
    {
        return Err(Error::ScopeChanged);
    }
    plan.validate(&inspector.inspect(&pointer.seal)?)?;
    store.confirm(before)?;
    Ok(before)
}

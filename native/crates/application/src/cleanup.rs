use crate::{
    catalog::CatalogRead,
    intake::{IntakeFiles, Recovery},
};
use shijing_domain::{Error, Result};

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Phase {
    Intent,
    Parked,
    Removed(usize),
    Complete,
    RepairIntent,
    Rebuilt(usize),
    Returned,
}
pub struct Consent(());
pub trait CleanupPort: IntakeFiles {
    type Ticket;
    fn lock_originals(
        &self,
        proof: &Self::Proof,
        db: &dyn CatalogRead,
        consent: Consent,
    ) -> Result<Self::Ticket>;
    fn park(&self, ticket: &mut Self::Ticket) -> Result<usize>;
    fn retire(&self, ticket: &mut Self::Ticket, index: usize) -> Result<()>;
    fn record_clean(&self, ticket: Self::Ticket) -> Result<()>;
    fn start_return(&self, consent: Consent) -> Result<usize>;
    fn rebuild(&self, index: usize) -> Result<()>;
    fn return_original(&self) -> Result<()>;
}

pub fn cleanup<P: CleanupPort>(
    files: &P,
    db: &dyn CatalogRead,
    approved: &P::Proof,
    confirm: bool,
    mut point: impl FnMut(Phase) -> Result<()>,
) -> Result<()> {
    if !confirm || files.reconcile()? != Recovery::Completed || &files.inspect()? != approved {
        return Err(Error::Blocked);
    }
    let mut ticket = files.lock_originals(approved, db, Consent(()))?;
    point(Phase::Intent)?;
    let n = files.park(&mut ticket)?;
    point(Phase::Parked)?;
    for i in 0..n {
        files.retire(&mut ticket, i)?;
        point(Phase::Removed(i))?;
    }
    files.record_clean(ticket)?;
    point(Phase::Complete)
}
pub fn repair<P: CleanupPort>(
    files: &P,
    confirm: bool,
    mut point: impl FnMut(Phase) -> Result<()>,
) -> Result<()> {
    if !confirm {
        return Err(Error::CapabilityDenied);
    }
    let n = files.start_return(Consent(()))?;
    point(Phase::RepairIntent)?;
    for i in 0..n {
        files.rebuild(i)?;
        point(Phase::Rebuilt(i))?;
    }
    files.return_original()?;
    point(Phase::Returned)
}

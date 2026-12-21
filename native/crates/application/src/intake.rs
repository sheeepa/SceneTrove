use crate::catalog::{CatalogCommit, CatalogRead};
pub trait IntakeCatalog: CatalogCommit + CatalogRead {}
impl<T: CatalogCommit + CatalogRead> IntakeCatalog for T {}
use shijing_domain::{Error, Result};

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Step {
    Begin,
    Copied(usize),
    Prepared,
    Published,
    Indexed,
    Completed,
}
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Recovery {
    Incomplete,
    Prepared,
    NeedsIndex,
    Completed,
    NeedsReview,
}

pub trait IntakeFiles {
    type Proof: Eq;
    fn inspect(&self) -> Result<Self::Proof>;
    fn begin(&self, source: &Self::Proof) -> Result<usize>;
    fn copy(&self, source: &Self::Proof, index: usize) -> Result<()>;
    fn prepare(&self, source: &Self::Proof) -> Result<()>;
    fn publish(&self, source: &Self::Proof) -> Result<()>;
    fn register(&self, db: &dyn IntakeCatalog) -> Result<()>;
    fn complete(&self) -> Result<()>;
    fn reconcile(&self) -> Result<Recovery>;
}
pub fn intake<F: IntakeFiles>(
    files: &F,
    source: &F::Proof,
    db: &dyn IntakeCatalog,
    mut step: impl FnMut(Step) -> Result<()>,
) -> Result<()> {
    if &files.inspect()? != source {
        return Err(Error::RevisionConflict);
    }
    let count = files.begin(source)?;
    step(Step::Begin)?;
    for index in 0..count {
        files.copy(source, index)?;
        step(Step::Copied(index))?;
    }
    files.prepare(source)?;
    step(Step::Prepared)?;
    files.publish(source)?;
    step(Step::Published)?;
    files.register(db)?;
    step(Step::Indexed)?;
    files.complete()?;
    step(Step::Completed)
}

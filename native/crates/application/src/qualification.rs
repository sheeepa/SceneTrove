//! Validation decisions combine fresh package evidence with independently observed installation facts.
use crate::{inspection::Evidence, media::Access, packages::Parser};
use shijing_domain::{Error, Result, binding::Digest, qualification::inspect};
use std::{collections::BTreeSet, sync::Arc};
pub trait Installation: Send + Sync {
    fn measure(&self, modules: &BTreeSet<String>, assets: &BTreeSet<String>) -> Result<Digest>;
}
pub struct Gate {
    pub installation: Arc<dyn Installation>,
    pub disk: Arc<dyn Access>,
    pub parser: Arc<dyn Parser>,
}
pub struct Qualification {
    pub runtime: Digest,
    pub modules: BTreeSet<String>,
    pub assets: usize,
    pub verify: bool,
}
impl Gate {
    pub fn assess(&self, e: &Evidence) -> Result<Qualification> {
        let mut modules = BTreeSet::new();
        let mut engine = BTreeSet::new();
        let mut verify = false;
        if e.info.engine != (5, 9)
            || !e.info.modules.is_empty()
            || !e.input.target.closed
            || !e.issues.is_empty()
        {
            return Err(Error::Blocked);
        }
        for f in &e.ledger {
            let source = e
                .links
                .iter()
                .find(|link| link.id == f.source && link.state == "active")
                .ok_or(Error::NotVisible)?;
            let mut file = self.disk.open(source, &f.asset)?;
            let mut meta = self.parser.parse(&f.asset, file.as_mut());
            meta.resolve(&f.asset.key, &source.origin.name, &source.layout);
            if meta != f.metadata {
                return Err(Error::RevisionConflict);
            }
            let package = e
                .input
                .sources
                .iter()
                .filter(|g| g.identity == f.source.0)
                .find_map(|g| g.packages.get(&f.package))
                .ok_or(Error::Blocked)?;
            verify |= inspect(&meta, package, e.approved.contains(&f.asset.id))?;
            modules.extend(package.modules.iter().cloned());
            engine.extend(
                f.hard
                    .iter()
                    .chain(&f.soft)
                    .filter(|s| s.starts_with("/Engine/"))
                    .cloned(),
            );
        }
        let runtime = self.installation.measure(&modules, &engine)?;
        if runtime == [0; 32] {
            return Err(Error::Blocked);
        }
        Ok(Qualification {
            runtime,
            modules,
            assets: engine.len(),
            verify,
        })
    }
}

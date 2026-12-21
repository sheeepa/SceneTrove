//! Read-only, live game-thread observations. No authorization or frozen plan is produced.
use crate::{
    imports::Context,
    observer::{Observer, Verb},
};
use shijing_domain::{Error, Result};
use std::collections::BTreeMap;

pub struct Activity {
    pub count: usize,
    pub loaded: usize,
    pub dirty: Vec<String>,
    pub added_loaded: Vec<String>,
    pub collisions: Vec<String>,
}
impl Context<'_> {
    pub fn activity(
        &self,
        observer: &Observer,
        target: &str,
        handle: &str,
        scene: &str,
        revision: u64,
    ) -> Result<Activity> {
        let host = self.planner.targets.running(target)?;
        if host.rehearsal {
            return Err(Error::Blocked);
        }
        let facts = self
            .inspector
            .gather(self.selection, scene, revision, &host.descriptor)?;
        if facts.info != host.facts || facts.ledger.is_empty() || !facts.issues.is_empty() {
            return Err(Error::Blocked);
        }
        let mut packages = BTreeMap::new();
        for row in &facts.ledger {
            if !shijing_domain::inspection::game_path(&row.package) || row.source_files.is_empty() {
                return Err(Error::Blocked);
            }
            if let Some(known) = packages.insert(row.package.clone(), row)
                && (row.source_files != known.source_files
                    || row.target_files != known.target_files)
            {
                return Err(Error::RevisionConflict);
            }
        }
        let names = packages.keys().cloned().collect::<Vec<_>>();
        let live = observer.request(target, handle, Verb::Status, &names)?;
        if !live.selected.is_empty()
            || live
                .context
                .dirty
                .iter()
                .any(|p| !live.context.loaded.contains(p))
            || self.planner.targets.running(target)?.identity != host.identity
            || self.selection.approved(scene, revision)? != facts.approved
        {
            return Err(Error::RevisionConflict);
        }
        let mut status = Activity {
            count: names.len(),
            loaded: live.context.loaded.len(),
            dirty: live.context.dirty.into_iter().collect(),
            added_loaded: vec![],
            collisions: vec![],
        };
        for (name, row) in packages {
            if row.target_files.is_empty() {
                if live.context.loaded.contains(&name) {
                    status.added_loaded.push(name);
                }
            } else if row.target_files != row.source_files {
                status.collisions.push(name);
            }
        }
        Ok(status)
    }
}

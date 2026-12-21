//! A live, read-only editor lease. No desktop or publishing credential travels through this channel.
use crate::targets::{Project, Targets};
use shijing_domain::{
    Error, Result,
    bridge::{Context, Pairing},
};
use std::{
    collections::HashMap,
    sync::{Arc, Mutex},
};

#[derive(Debug, Copy, Clone, PartialEq, Eq)]
pub enum Verb {
    Pair,
    Status,
    Verify,
    Locate,
}
pub struct Observation {
    pub context: Context,
    pub nonce: String,
    pub rows: Vec<Object>,
    pub selected: Vec<String>,
}
#[derive(Debug, Clone)]
pub struct ActorFacts {
    pub native_parent: String,
    pub compile_warning: bool,
    pub components: usize,
    pub mesh_components: usize,
    pub bound_meshes: usize,
    pub graph_templates: usize,
    pub script_functions: usize,
}
#[derive(Debug, Clone)]
pub struct Object {
    pub package: String,
    pub name: Option<String>,
    pub class: Option<String>,
    pub slots: Option<usize>,
    pub skeleton: Option<String>,
    pub generated: Option<String>,
    pub parent: Option<String>,
    pub default_object: bool,
    pub actor: Option<ActorFacts>,
}
pub trait Port: Send + Sync {
    fn observe(
        &self,
        target: &Project,
        instance: &str,
        verb: Verb,
        packages: &[String],
    ) -> Result<Observation>;
}
pub struct Observer {
    targets: Arc<Targets>,
    port: Arc<dyn Port>,
    instance: String,
    clock: fn() -> u64,
    pairs: Mutex<HashMap<String, (String, Pairing)>>,
}
pub struct Session {
    pub handle: String,
    pub pid: u32,
    pub started: u64,
    pub expires: u64,
}
impl Observer {
    pub fn new(
        targets: Arc<Targets>,
        port: Arc<dyn Port>,
        instance: String,
        clock: fn() -> u64,
    ) -> Self {
        Self {
            targets,
            port,
            instance,
            clock,
            pairs: Mutex::new(HashMap::new()),
        }
    }
    pub fn pair(&self, id: &str) -> Result<Session> {
        let mut pairs = self.pairs.try_lock().map_err(|_| Error::Busy)?;
        pairs.remove(id);
        let target = self.targets.running(id)?;
        let reply = self
            .port
            .observe(&target, &self.instance, Verb::Pair, &[])?;
        let editor = reply.context.editor.clone();
        if editor.descriptor != target.descriptor
            || editor.project_identity != target.identity
            || editor.instance != self.instance
            || !reply.rows.is_empty()
            || !reply.selected.is_empty()
            || editor.project_identity != self.targets.running(id)?.identity
            || reply.nonce.is_empty()
        {
            return Err(Error::CapabilityDenied);
        }
        let now = (self.clock)();
        let pair = Pairing {
            editor,
            expires: now.saturating_add(120),
            trial: false,
        };
        pair.verify(&reply.context, now)?;
        let info = Session {
            handle: reply.nonce.clone(),
            pid: pair.editor.pid,
            started: pair.editor.started,
            expires: pair.expires,
        };
        pairs.insert(id.into(), (reply.nonce, pair));
        Ok(info)
    }
    pub fn request(
        &self,
        id: &str,
        handle: &str,
        verb: Verb,
        packages: &[String],
    ) -> Result<Observation> {
        if verb == Verb::Pair {
            return Err(Error::InvalidInput);
        }
        let mut pairs = self.pairs.try_lock().map_err(|_| Error::Busy)?;
        let (known, pair) = pairs.get(id).ok_or(Error::CapabilityDenied)?;
        if known != handle || pair.expires <= (self.clock)() {
            return Err(Error::CapabilityDenied);
        }
        let result = (|| {
            let target = self.targets.running(id)?;
            if target.identity != pair.editor.project_identity {
                return Err(Error::CapabilityDenied);
            }
            let response = self
                .port
                .observe(&target, &self.instance, verb, packages)
                .map_err(|e| {
                    if e == Error::ProviderUnavailable {
                        Error::CapabilityDenied
                    } else {
                        e
                    }
                })?;
            pair.verify(&response.context, (self.clock)())?;
            if response.rows.iter().map(|r| &r.package).ne(packages.iter())
                || self.targets.running(id)?.identity != target.identity
            {
                return Err(Error::RevisionConflict);
            }
            Ok(response)
        })();
        if result.is_err() {
            pairs.remove(id);
        }
        result
    }
}

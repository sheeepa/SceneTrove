//! Explicit enablement, cancellation, scope binding and failure isolation for one-shot checks.
use crate::{catalog::CatalogRead, library::LinkStore, media::Access, packages::PackageStore};
use shijing_domain::{AssetId, Error, Result, catalog::Asset, extensions::*};
use std::sync::{
    Arc, Mutex,
    atomic::{AtomicBool, Ordering},
};

pub trait Registry: PackageStore + CatalogRead + LinkStore {
    fn installed(&self) -> Result<Vec<Status>>;
    fn configure(&self, op: &str, hash: &[u8; 32], change: &Change) -> Result<u64>;
    fn begin_check(&self, id: &str, a: &Asset, q: &Request) -> Result<()>;
    fn current_check(&self, id: &str, a: &Asset, q: &Request) -> Result<()>;
    fn end_check(&self, id: &str, a: &Asset, q: &Request, outcome: Result<()>) -> Result<()>;
}
pub trait Protocol: Send + Sync {
    fn parse(&self, document: &str) -> Result<Manifest>;
    fn hello(&self, m: &Manifest, q: &Request) -> Result<Vec<u8>>;
    fn payload(&self, m: &Manifest, q: &Request, response: &[u8]) -> Result<Vec<u8>>;
    fn verify(&self, m: &Manifest, q: &Request, response: &[u8]) -> Result<Vec<Response>>;
}
pub trait Worker: Send + Sync {
    fn exchange(
        &self,
        hello: &[u8],
        begin: &(dyn Fn(&[u8]) -> Result<Vec<u8>> + Sync),
        cancel: &dyn Fn() -> bool,
    ) -> Result<Vec<u8>>;
}
struct Pending {
    operation: String,
    id: String,
    stop: Arc<AtomicBool>,
}
pub struct Host {
    pub store: Arc<dyn Registry>,
    pub protocol: Arc<dyn Protocol>,
    worker: Arc<dyn Worker>,
    disk: Arc<dyn Access>,
    pending: Mutex<Option<Pending>>,
}
impl Host {
    pub fn new(
        store: Arc<dyn Registry>,
        protocol: Arc<dyn Protocol>,
        worker: Arc<dyn Worker>,
        disk: Arc<dyn Access>,
    ) -> Self {
        Self {
            store,
            protocol,
            worker,
            disk,
            pending: Mutex::new(None),
        }
    }
    pub fn configure(&self, op: &str, body: &[u8], c: &Change) -> Result<u64> {
        if !key(&c.id)
            || !matches!(
                c.action.as_str(),
                "install" | "enable" | "disable" | "remove"
            )
            || (c.action == "install") != c.manifest.is_some()
            || c.manifest.as_ref().is_some_and(|m| m.id != c.id)
        {
            return Err(Error::InvalidInput);
        }
        let seq = self.store.configure(op, &self.disk.digest(body)?, c)?;
        if let Some(p) = self.pending.lock().map_err(|_| Error::Storage)?.as_ref()
            && p.id == c.id
        {
            p.stop.store(true, Ordering::Release);
        }
        Ok(seq)
    }
    pub fn cancel(&self, operation: &str) -> Result<bool> {
        let pending = self.pending.lock().map_err(|_| Error::Storage)?;
        if let Some(p) = pending.as_ref().filter(|p| p.operation == operation) {
            p.stop.store(true, Ordering::Release);
            return Ok(true);
        }
        Ok(false)
    }
    pub fn check(
        &self,
        op: &str,
        id: &str,
        generation: u64,
        asset: &AssetId,
        revision: u64,
    ) -> Result<Vec<Response>> {
        let s = self
            .store
            .installed()?
            .into_iter()
            .find(|item| item.id == id && item.enabled && item.generation == generation)
            .ok_or(Error::CapabilityDenied)?;
        let m = self.protocol.parse(&s.document)?;
        if m.id != id
            || m.publisher != s.publisher
            || m.version != s.version
            || m.digest.as_slice() != s.digest
        {
            return Err(Error::Blocked);
        }
        let a = self.store.detail(asset)?;
        if a.rev.0 != revision {
            return Err(Error::RevisionConflict);
        }
        let version = self.store.current_version()?;
        let source = self
            .store
            .list()?
            .1
            .into_iter()
            .find(|l| l.id == a.source && l.state == "active" && l.phase == "complete")
            .ok_or(Error::NotVisible)?;
        let _held = self.disk.open(&source, &a)?;
        let values = if let Some((e, _)) = self.store.exchange(&a)? {
            [
                e.axes[0],
                e.axes[1],
                e.axes[2],
                e.triangles,
                e.slots,
                e.width,
                e.height,
            ]
        } else {
            let g = self
                .store
                .metadata(&a)?
                .ok_or(Error::NotVisible)?
                .geometry();
            [
                g.axes[0],
                g.axes[1],
                g.axes[2],
                g.triangles,
                g.slots,
                None,
                None,
            ]
        };
        let q = Request {
            operation: op.into(),
            token: self
                .disk
                .digest(&[op.as_bytes(), asset.0.as_bytes(), &a.evidence].concat())?
                .iter()
                .map(|n| format!("{n:02x}"))
                .collect(),
            scope: version.scope,
            catalog: version.catalog,
            revision,
            generation,
            values,
        };
        let stop = Arc::new(AtomicBool::new(false));
        {
            let mut active = self.pending.lock().map_err(|_| Error::Storage)?;
            if active.is_some() {
                return Err(Error::Busy);
            }
            self.store.begin_check(id, &a, &q)?;
            *active = Some(Pending {
                operation: op.into(),
                id: id.into(),
                stop: stop.clone(),
            });
        }
        let check = || {
            if stop.load(Ordering::Acquire) {
                return Err(Error::ListExpired);
            }
            self.store.current_check(id, &a, &q)
        };
        let run = || -> Result<Vec<Response>> {
            check()?;
            let hello = self.protocol.hello(&m, &q)?;
            let result = self.worker.exchange(
                &hello,
                &|handshake| {
                    check()?;
                    self.protocol.payload(&m, &q, handshake)
                },
                &|| check().is_err(),
            )?;
            check()?;
            self.protocol.verify(&m, &q, &result)
        };
        let mut result = run();
        let mut active = self.pending.lock().map_err(|_| Error::Storage)?;
        if stop.load(Ordering::Acquire) {
            result = Err(Error::ListExpired)
        }
        let ack = self
            .store
            .end_check(id, &a, &q, result.as_ref().map(|_| ()).map_err(|e| *e));
        *active = None;
        ack?;
        result
    }
}

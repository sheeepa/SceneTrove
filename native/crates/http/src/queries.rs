//! Per-request cancellation. Holding one lease never cancels another window's search.
use shijing_domain::{Error, Result};
use std::{
    collections::{HashMap, hash_map::Entry},
    sync::{
        Arc, Mutex,
        atomic::{AtomicBool, Ordering},
    },
};

#[derive(Default, Clone)]
pub(crate) struct Queries(Arc<Mutex<HashMap<String, Arc<AtomicBool>>>>);
pub(crate) struct Lease {
    owner: Queries,
    request: String,
    flag: Arc<AtomicBool>,
}

impl Queries {
    pub fn begin(&self, id: &str) -> Result<Lease> {
        let mut m = self.0.lock().map_err(|_| Error::Busy)?;
        let Entry::Vacant(entry) = m.entry(id.to_owned()) else {
            return Err(Error::OperationMismatch);
        };
        let flag = Arc::new(AtomicBool::new(false));
        entry.insert(flag.clone());
        Ok(Lease {
            owner: self.clone(),
            request: id.to_owned(),
            flag,
        })
    }
    pub fn signal(&self, id: &str) -> Result<Arc<AtomicBool>> {
        self.0
            .lock()
            .map_err(|_| Error::Busy)?
            .get(id)
            .cloned()
            .ok_or(Error::ListExpired)
    }
    pub fn cancel(&self, id: &str) -> Result<bool> {
        let m = self.0.lock().map_err(|_| Error::Busy)?;
        if let Some(flag) = m.get(id) {
            flag.store(true, Ordering::Release);
            Ok(true)
        } else {
            Ok(false)
        }
    }
}
impl Drop for Lease {
    fn drop(&mut self) {
        self.flag.store(true, Ordering::Release);
        if let Ok(mut m) = self.owner.0.lock() {
            m.remove(&self.request);
        }
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn two_windows_and_disconnect_are_independent() {
        let owner = Queries::default();
        let first = owner.begin("one").unwrap();
        let second = owner.begin("two").unwrap();
        assert!(owner.begin("one").is_err());
        let a = owner.signal("one").unwrap();
        let b = owner.signal("two").unwrap();
        assert!(owner.cancel("one").unwrap());
        assert!(a.load(Ordering::Acquire) && !b.load(Ordering::Acquire));
        drop(first);
        assert!(!owner.cancel("one").unwrap());
        assert!(owner.signal("one").is_err());
        drop(second);
        assert!(b.load(Ordering::Acquire));
        let _again = owner.begin("one").unwrap();
        assert!(!owner.signal("one").unwrap().load(Ordering::Acquire));
    }
}

use shijing_domain::{Error, Result};

pub struct Manifest {
    pub batch: [u8; 32],
    pub expected: usize,
    pub actual: usize,
    pub pending: bool,
}
pub trait ShadowStore {
    fn manifest(&self) -> Result<Manifest>;
    fn convert_once(&self, fingerprint: &[u8; 32]) -> Result<Report>;
}
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Report {
    pub assets: usize,
    pub visible: usize,
    pub unresolved: usize,
    pub receipts_verified: bool,
}
pub fn shadow(store: &impl ShadowStore) -> Result<Report> {
    let m = store.manifest()?;
    if m.expected != m.actual || m.pending {
        return Err(Error::Blocked);
    }
    store.convert_once(&m.batch)
}
pub trait BackupStore {
    type Output;
    fn snapshot(&self, target: &mut Self::Output) -> Result<()>;
}
pub fn backup<T: BackupStore>(store: &T, dest: &mut T::Output) -> Result<()> {
    store.snapshot(dest)
}

#[derive(Copy, Clone, Debug)]
pub struct Restored {
    pub from: usize,
    pub current: usize,
    pub wal_frames: u64,
    pub assets: u64,
    pub scenes: u64,
}
pub trait Recovery {
    fn freeze(&mut self) -> Result<()>;
    fn upgrade(&mut self) -> Result<Restored>;
    fn finish(&mut self, report: &Restored) -> Result<()>;
}
pub fn recover(port: &mut impl Recovery) -> Result<Restored> {
    port.freeze()?;
    let report = port.upgrade()?;
    if report.from == 0 || report.from > report.current {
        return Err(Error::Blocked);
    }
    port.finish(&report)?;
    Ok(report)
}

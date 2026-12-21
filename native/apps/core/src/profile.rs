use shijing_application::{care::Backup, maintenance::backup};
use shijing_domain::{Error, Result};
use shijing_sqlite::{Database, maintenance::FreshCopy};
use std::{
    path::PathBuf,
    sync::{Arc, Mutex},
};
pub struct LocalBackup {
    pub home: PathBuf,
    pub profile: String,
    pub db: Arc<Database>,
    pub serial: Mutex<()>,
}
impl Backup for LocalBackup {
    fn save(&self, op: &str) -> Result<u64> {
        let _guard = self.serial.try_lock().map_err(|_| Error::Busy)?;
        let dest = shijing_platform::snapshot::Snapshot::create(&self.home, op)?;
        {
            let mut copy = FreshCopy::create(&dest.file())?;
            backup(self.db.as_ref(), &mut copy)?;
        }
        dest.complete(&self.profile)
    }
}

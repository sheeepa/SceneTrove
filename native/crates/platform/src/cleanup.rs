//! No public path argument. Authorize only a fresh, indexed synthetic copy in this run.
use super::{lab::*, open, pin, win_lab};
use shijing_application::{
    catalog::CatalogRead,
    cleanup::{CleanupPort, Consent},
    intake::{IntakeFiles, Recovery},
    scan::SourceReader,
};
use shijing_domain::{Error, Result, SourceId, catalog::ScopeSpec};
use std::{fs, path::PathBuf};

pub struct Ticket {
    root: PathBuf,
    remaining: Proof,
    keys: Vec<String>,
    copy: Proof,
    step: usize,
    parked: bool,
}
impl Lab {
    fn verify_copy(&self) -> Result<Proof> {
        let copy = self.load::<Proof>("receipt")?;
        if self.load::<Proof>("index")? != copy
            || self.load::<Proof>("prepared")? != copy
            || inspect_tree(&self.path("Library"))? != copy
            || !same_bytes(&copy, &self.load("seed")?)
            || self
                .path("editor-open")
                .try_exists()
                .map_err(|_| Error::Blocked)?
        {
            return Err(Error::Blocked);
        }
        Ok(copy)
    }
    fn validate_history(&self) -> Result<(Proof, Proof)> {
        let source: Proof = self.load("cleaning")?;
        if source != self.load("seed")? || source != self.load("job")? {
            return Err(Error::Blocked);
        }
        Ok((source, self.verify_copy()?))
    }
    fn subset(&self) -> Result<(Proof, Proof, PathBuf)> {
        let (source, copy) = self.validate_history()?;
        let old = self.path("Source");
        let parked = self.path("Parked");
        let a = old.try_exists().map_err(|_| Error::Blocked)?;
        let b = parked.try_exists().map_err(|_| Error::Blocked)?;
        if a && b {
            return Err(Error::Blocked);
        }
        let current = if a { old } else { parked };
        if a || b {
            let actual = inspect_tree(&current)?;
            for (key, value) in &actual.0 {
                let i = source
                    .0
                    .keys()
                    .position(|k| k == key)
                    .ok_or(Error::Blocked)?;
                if source.0.get(key) != Some(value)
                    && self.load::<Stamp>(&format!("rebuild-{i}"))? != *value
                {
                    return Err(Error::RevisionConflict);
                }
            }
        }
        Ok((source, copy, current))
    }
    pub fn cleanup_pending(&self) -> Result<bool> {
        if !self.has("cleaning")? {
            return Ok(false);
        }
        let (source, _, current) = self.subset()?;
        if self.has("returned")? {
            let restored: Proof = self.load("returned")?;
            if current != self.path("Source")
                || restored != inspect_tree(&current)?
                || !same_bytes(&source, &restored)
            {
                return Err(Error::Blocked);
            }
            return Ok(false);
        }
        if self.has("cleaned")? && !self.has("repairing")? {
            if source != self.load("cleaned")?
                || current.try_exists().map_err(|_| Error::Blocked)?
            {
                return Err(Error::Blocked);
            }
            return Ok(false);
        }
        Ok(true)
    }
}
impl CleanupPort for Lab {
    type Ticket = Ticket;
    fn lock_originals(&self, proof: &Proof, db: &dyn CatalogRead, _: Consent) -> Result<Ticket> {
        // The destructive fixture can only ever contain these seven objects.
        // A foreign item inserted even before the initial receipt invalidates it.
        let layout = [
            ("", None),
            ("Content", None),
            ("Content/灯", None),
            ("Empty", None),
            ("Content/灯/Mesh.uasset", Some("model")),
            ("Content/灯/Mesh.uexp", Some("sidecar")),
            ("Content/Shared.uasset", Some("shared")),
        ];
        if proof.0.len() != layout.len() {
            return Err(Error::Blocked);
        }
        for (key, body) in layout {
            let object = proof.0.get(key).ok_or(Error::Blocked)?;
            if object.dir != body.is_none()
                || object.hash != super::digest(body.unwrap_or_default().as_bytes())?
            {
                return Err(Error::Blocked);
            }
        }
        if !self.fresh
            || !self.indexed.replace(false)
            || self.has("cleaning")?
            || self.reconcile()? != Recovery::Completed
        {
            return Err(Error::Blocked);
        }
        let copy = self.verify_copy()?;
        let source = self.path("Source");
        if proof != &self.load::<Proof>("seed")?
            || self
                .path("Parked")
                .try_exists()
                .map_err(|_| Error::Blocked)?
        {
            return Err(Error::Blocked);
        }
        let indexed = db.snapshot(&ScopeSpec {
            sources: vec![SourceId("lab-copy".into())],
            ..Default::default()
        })?;
        let facts = super::Tree::within(self.root(), &self.path("Library"))?.inspect()?;
        if indexed.items.len() != 2
            || !indexed.items.iter().all(|a| {
                facts.files.iter().any(|f| {
                    a.key == f.key && a.evidence == [f.identity.as_slice(), &f.digest].concat()
                })
            })
        {
            return Err(Error::RevisionConflict);
        }
        for (name, original) in &proof.0 {
            let file = modify(&source.join(name), original)?;
            let dest = open(&self.path("Library").join(name), original.dir)?;
            if stamp(&file)? != *original || stamp(&dest)? != copy.0[name] {
                return Err(Error::Blocked);
            }
        }
        let mut keys = proof.0.keys().cloned().collect::<Vec<_>>();
        keys.sort_by_key(|k| (proof.0[k].dir, std::cmp::Reverse(k.len())));
        self.seal("cleaning", proof)?;
        Ok(Ticket {
            root: self.root().into(),
            remaining: proof.clone(),
            keys,
            copy,
            step: 0,
            parked: false,
        })
    }
    fn park(&self, t: &mut Ticket) -> Result<usize> {
        if self.root() != t.root
            || t.parked
            || self.inspect()? != t.remaining
            || self.verify_copy()? != t.copy
        {
            return Err(Error::Blocked);
        }
        move_one(
            &self.path("Source"),
            &self.path("Parked"),
            &t.remaining.0[""],
        )?;
        t.parked = true;
        Ok(t.keys.len())
    }
    fn retire(&self, t: &mut Ticket, index: usize) -> Result<()> {
        if !t.parked
            || self.root() != t.root
            || index != t.step
            || self
                .path("Source")
                .try_exists()
                .map_err(|_| Error::Blocked)?
            || self.verify_copy()? != t.copy
            || inspect_tree(&self.path("Parked"))? != t.remaining
        {
            return Err(Error::Blocked);
        }
        let key = t.keys.get(index).ok_or(Error::InvalidInput)?;
        let original = &t.remaining.0[key];
        let staged = self.path("Parked").join(key);
        let backup = self.path("Library").join(key);
        let _parents = pin(staged.parent().ok_or(Error::Blocked)?)?;
        let _dest = pin(backup.parent().ok_or(Error::Blocked)?)?;
        let copy = open(&backup, original.dir)?;
        let from = modify(&staged, original)?;
        if stamp(&copy)? != t.copy.0[key]
            || stamp(&from)? != *original
            || original.hash != t.copy.0[key].hash
        {
            return Err(Error::RevisionConflict);
        }
        if original.dir
            && fs::read_dir(&staged)
                .map_err(|_| Error::Blocked)?
                .next()
                .is_some()
        {
            return Err(Error::Blocked);
        }
        win_lab::retire_verified(&from)?;
        drop(from);
        if staged.try_exists().map_err(|_| Error::Blocked)? {
            return Err(Error::Blocked);
        }
        drop(copy);
        t.remaining.0.remove(key);
        t.step += 1;
        Ok(())
    }
    fn record_clean(&self, t: Ticket) -> Result<()> {
        if self.root() != t.root || !t.remaining.0.is_empty() || self.verify_copy()? != t.copy {
            return Err(Error::Blocked);
        }
        self.seal("cleaned", &self.load::<Proof>("cleaning")?)
    }
    fn start_return(&self, _: Consent) -> Result<usize> {
        let (proof, _, _) = self.subset()?;
        if self.has("returned")? {
            return Err(Error::Blocked);
        }
        if !self.has("repairing")? {
            self.seal("repairing", &proof)?
        }
        Ok(proof.0.len())
    }
    fn rebuild(&self, index: usize) -> Result<()> {
        let (proof, copy, root) = self.subset()?;
        if self.load::<Proof>("repairing")? != proof {
            return Err(Error::Blocked);
        }
        let (key, item) = proof.0.iter().nth(index).ok_or(Error::InvalidInput)?;
        let dest = root.join(key);
        if dest.try_exists().map_err(|_| Error::Blocked)? {
            return Ok(());
        }
        let temp = self.path(&format!("item-{index}"));
        let record = format!("rebuild-{index}");
        if !self.has(&record)? {
            if item.dir {
                fs::create_dir(&temp).map_err(|_| Error::Blocked)?;
            } else {
                copy_one(&self.path("Library").join(key), &temp, &copy.0[key])?
            }
            // NTFS can restore the former creation time when a name is reused.
            // Set it explicitly on this new staging object before stamping it.
            let fresh = stamp_at(&temp, item.dir)?;
            if item.hash != fresh.hash || item.dir != fresh.dir {
                return Err(Error::Blocked);
            }
            super::win_lab::stage_birth(&temp, &fresh.id, &item.id)?;
            let prepared = stamp_at(&temp, item.dir)?;
            if prepared.id[..24] != fresh.id[..24] || prepared.id[24..] != item.id[24..] {
                return Err(Error::Blocked);
            }
            self.seal(&record, &prepared)?;
        }
        let expected = self.load::<Stamp>(&record)?;
        if item.hash != expected.hash || expected.dir != item.dir {
            return Err(Error::Blocked);
        }
        move_one(&temp, &dest, &expected)
    }
    fn return_original(&self) -> Result<()> {
        let (original, _, current) = self.subset()?;
        let actual = inspect_tree(&current)?;
        if !same_bytes(&original, &actual) {
            return Err(Error::Blocked);
        }
        let source = self.path("Source");
        if current != source {
            move_one(&current, &source, &actual.0[""])?;
        }
        if inspect_tree(&source)? != actual {
            return Err(Error::Blocked);
        }
        self.seal("returned", &actual)
    }
}

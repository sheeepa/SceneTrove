//! Bounded processing ports. Returned data remain in memory until the user explicitly accepts a plan.
use crate::{
    media::{ImageDecoder, Package},
    production::Studio,
};
use shijing_domain::{
    Error, Result,
    outputs::*,
    production::{Check, Context, MAX_BYTES, Recipe},
};
pub trait Processor: Send + Sync {
    fn prepare(
        &self,
        items: &[Input],
        policy: &Recipe,
        steps: &Steps,
        decoder: &dyn ImageDecoder,
    ) -> std::result::Result<Bundle, &'static str>;
}
pub struct ReadSet {
    pub items: Vec<Input>,
    pub held: Vec<Box<dyn Package>>,
}
fn load(
    studio: &Studio,
    source: &mut dyn Package,
    key: &str,
    role: &str,
    expected: Option<&[u8]>,
    free: &mut u64,
) -> Result<Blob> {
    source.check_streams()?;
    let n = source.size();
    if n == 0 || n > 48 << 20 || n > *free {
        return Err(Error::Blocked);
    }
    *free -= n;
    let mut bytes = Vec::with_capacity(n as usize);
    while bytes.len() < n as usize {
        let count = (n as usize - bytes.len()).min(4 * 1024 * 1024);
        let part = source.read(bytes.len() as u64, count)?;
        if part.len() != count {
            return Err(Error::Blocked);
        }
        bytes.extend(part)
    }
    let digest = studio.disk.digest(&bytes)?;
    if expected.is_some_and(|old| old != digest) {
        return Err(Error::RevisionConflict);
    }
    Ok(Blob {
        key: key.into(),
        role: role.into(),
        content: bytes,
        digest,
    })
}
impl Studio {
    pub fn read_set(&self, scope: &Context, review: &[Check]) -> Result<ReadSet> {
        self.store.recheck(scope)?;
        let roots = self.store.list()?.1;
        let mut items = Vec::new();
        let mut held = Vec::new();
        let mut free = MAX_BYTES;
        for (index, r) in review.iter().enumerate() {
            if r.skipped || r.format == "ue" {
                continue;
            }
            if r.blocked() {
                return Err(Error::Blocked);
            }
            let a = &r.asset;
            let source = roots
                .iter()
                .find(|s| s.state == "active" && s.phase == "complete" && s.id == a.source)
                .ok_or(Error::NotVisible)?;
            let mut file = self.disk.open(source, a)?;
            let original = load(self, file.as_mut(), &a.key, "main", None, &mut free)?;
            held.push(file);
            let (_, refs) = self.store.exchange(a)?.ok_or(Error::Blocked)?;
            let mut parts = vec![];
            for dep in refs {
                if parts.iter().any(|b: &Blob| b.key == dep.path) {
                    continue;
                }
                if held.len() >= 128 {
                    return Err(Error::Blocked);
                }
                let mut input = self.disk.relative(
                    source,
                    &dep.path,
                    dep.stamp.as_ref().ok_or(Error::Blocked)?,
                )?;
                let hash = dep.digest.as_deref().ok_or(Error::Blocked)?;
                let part = load(
                    self,
                    input.as_mut(),
                    &dep.path,
                    &dep.role,
                    Some(hash),
                    &mut free,
                )?;
                parts.push(part);
                held.push(input);
            }
            items.push(Input {
                pick: index,
                asset: a.clone(),
                original,
                dependencies: parts,
                stem: r.stem.clone(),
            });
        }
        self.store.recheck(scope)?;
        Ok(ReadSet { items, held })
    }
}

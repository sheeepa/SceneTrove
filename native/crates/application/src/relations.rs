use crate::{
    catalog::CatalogRead,
    library::LinkStore,
    media::{Access, Media},
};
use shijing_domain::{AssetId, Error, Result, provenance::Stamp, relations::*};
use std::sync::{Arc, Mutex};

pub trait Relationships: CatalogRead + LinkStore {
    fn related(&self, root: &AssetId) -> Result<Relations>;
    fn decide(&self, operation: &str, hash: &[u8; 32], change: &Decision) -> Result<u64>;
    fn pool(&self, id: &AssetId) -> Result<Pool>;
    fn verify_pool(&self, expected: Stamp) -> Result<()>;
}
pub struct Curation {
    pub store: Arc<dyn Relationships>,
    pub fingerprint: fn(&[u8]) -> Result<[u8; 32]>,
    disk: Arc<dyn Access>,
    slot: Mutex<()>,
}
fn signature(media: &Media, item: &Candidate) -> Option<Vec<u8>> {
    let raw = media.thumbnail(&item.asset.id, item.asset.rev.0).ok()?;
    let p = media.decode_external(&raw).ok()?;
    let (w, h) = (p.width as usize, p.height as usize);
    if w == 0 || h == 0 || w * h != p.rgb.len() {
        return None;
    }
    let size = w.max(h);
    let mut sums = [[0u32; 4]; 256];
    for (i, px) in p.rgb.iter().enumerate() {
        let x = ((i % w) * 2 + 1 + size - w) * 8 / size;
        let y = ((i / w) * 2 + 1 + size - h) * 8 / size;
        let bin = &mut sums[16 * y + x];
        bin[3] += 1;
        for k in 0..3 {
            bin[k] += u32::from(px[k])
        }
    }
    let mut out = Vec::with_capacity(768);
    for b in sums {
        out.extend(
            b[..3]
                .iter()
                .map(|v| v.checked_div(b[3]).unwrap_or(128) as u8),
        )
    }
    Some(out)
}
impl Curation {
    pub fn new(
        store: Arc<dyn Relationships>,
        disk: Arc<dyn Access>,
        fingerprint: fn(&[u8]) -> Result<[u8; 32]>,
    ) -> Self {
        Self {
            store,
            disk,
            fingerprint,
            slot: Mutex::new(()),
        }
    }
    pub fn compare(&self, id: &AssetId, media: &Media) -> Result<Matches> {
        let _slot = self.slot.try_lock().map_err(|_| Error::Busy)?;
        let Pool {
            mut main,
            mut others,
            stamp,
            truncated,
        } = self.store.pool(id)?;
        let sources = self.store.list()?.1;
        let mut remaining = 96 * 1024 * 1024u64;
        let mut read = |info: &mut Candidate| -> Result<()> {
            let a = &info.asset;
            let source = sources
                .iter()
                .find(|s| s.id == a.source && s.state == "active" && s.phase == "complete")
                .ok_or(Error::NotVisible)?;
            let mut file = self.disk.open(source, a)?;
            if info.size != Some(file.size()) {
                return Err(Error::RevisionConflict);
            }
            if info.content.is_none() && file.size() <= remaining && file.size() <= 16 * 1024 * 1024
            {
                remaining -= file.size();
                let mut data = vec![];
                while (data.len() as u64) < file.size() {
                    let n = (file.size() as usize - data.len()).min(4 * 1024 * 1024);
                    let part = file.read(data.len() as u64, n)?;
                    if part.len() != n {
                        return Err(Error::Blocked);
                    }
                    data.extend(part);
                }
                info.content = Some((self.fingerprint)(&data)?.to_vec());
            }
            Ok(())
        };
        read(&mut main)?;
        let grid = signature(media, &main);
        let mut report = Matches {
            stamp,
            rows: vec![],
            scanned: 0,
            skipped: 0,
            limited: truncated,
            duplicates: 0,
            potential: 0,
            review_bytes: main.size.unwrap_or_default(),
        };
        for peer in &mut others {
            self.store.verify_pool(stamp)?;
            if read(peer).is_err() {
                report.skipped += 1;
                continue;
            }
            report.scanned += 1;
            report.review_bytes += peer.size.unwrap_or_default();
            let distance = grid
                .as_ref()
                .and_then(|a| visual_difference(a, &signature(media, peer)?));
            if peer.content.is_none() || main.content.is_none() {
                report.limited = true
            }
            let Some(kind) = classify(&main, peer, distance) else {
                continue;
            };
            let same_dependencies =
                shijing_domain::representation::Format::candidate(&main.asset.key)
                    != Some(shijing_domain::representation::Format::Unreal)
                    && peer.environment == main.environment
                    && main.environment.iter().all(|(_, d)| d.is_some());
            if kind == "identical" {
                report.duplicates += 1;
                report.potential += peer.size.unwrap_or_default();
            }
            report.rows.push(Match {
                asset: peer.asset.clone(),
                kind,
                bytes: peer.size,
                distance,
                same_dependencies,
                grouped: peer.grouped,
                declined: peer.declined,
            });
        }
        report
            .rows
            .sort_by_key(|r| (r.declined, r.kind != "identical", r.distance.unwrap_or(256)));
        self.store.verify_pool(stamp)?;
        Ok(report)
    }
}

//! Build independent semantic-v1 lanes outside write transactions. Reuse only checked input bytes.
use crate::{
    catalog::{CatalogRead, Version},
    encoding::{Batch, Compute, EmbeddingProvider, Fingerprint, Task, Worker},
    generations::{Head, IndexStore, Inspection, Intent, activate, reopen},
    matrix::{CreateMatrix, Feature, Matrix},
    media::Media,
    packages::PackageStore,
    selection::SelectionStore,
};
use shijing_domain::{
    AssetId, Error, Result,
    binding::{Digest, Lane, Manifest, Role},
    catalog::{Asset, ScopeSpec},
    retrieval::Space,
};
use std::{collections::HashMap, sync::Arc};

#[path = "index_batches.rs"]
mod batches;
#[path = "cached_features.rs"]
mod cached;
#[path = "caption_membership.rs"]
mod membership;
use batches::Column;
pub use batches::Prefix;

/// No package payloads or dependency graphs are required for embedding a record.
#[derive(Debug, PartialEq, Eq)]
pub struct IndexFacts {
    pub id: AssetId,
    pub revision: shijing_domain::Revision,
    pub picture: Option<Digest>,
    pub axes: [Option<u32>; 3],
}

/// Adapters must bind every returned record to a still-visible asset in this snapshot.
pub trait Corpus: CatalogRead + IndexStore + PackageStore + SelectionStore {
    fn index_facts(&self, rows: &[Asset], expected: &Version) -> Result<Vec<IndexFacts>>;
}

#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct Checkpoint {
    pub code: u64,
    pub source: Option<String>,
    pub completed: u64,
    pub generated: u64,
}
pub type CachedFeature = (Digest, Vec<u8>);
pub const CACHE_BLOCK: usize = 64;
pub trait Cache: Send + Sync {
    fn pending(&self) -> Result<Option<Checkpoint>>;
    fn prefix(&self) -> Result<Option<Prefix>>;
    fn set_prefix(&self, prefix: Option<Prefix>) -> Result<()>;
    fn remember(&self, point: Option<&Checkpoint>) -> Result<()>;
    fn load(&self, key: &Digest) -> Result<Option<CachedFeature>>;
    /// One bounded, ordered snapshot. Missing values do not shift the remaining rows.
    fn load_block(&self, keys: &[Digest], width: usize) -> Result<Vec<Option<CachedFeature>>>;
    fn save(&self, key: &Digest, check: &Digest, value: &[u8]) -> Result<()>;
    fn setting(&self) -> Result<Option<u64>>;
    fn choose(&self, config: u64) -> Result<()>;
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Action {
    Build,
    Reopen,
    RestorePrefix,
    Rollback,
    Rebase,
}
#[derive(Clone, Debug)]
pub struct Configuration {
    pub pictures: crate::reference::Capabilities,
    pub text_floor: Option<crate::screen::MinimumScores>,
    pub device: crate::encoding::Device,
    pub code: u64,
    pub models: Vec<(Role, Space)>,
}
pub type Configure = fn(u64, &dyn EmbeddingProvider) -> Result<Configuration>;
pub type EncodePng = fn(u32, u32, &[[u8; 3]]) -> Option<Vec<u8>>;
pub struct Resources {
    pub issue: fn() -> Result<Digest>,
    pub png: EncodePng,
    pub queries: Arc<dyn crate::encoding::QueryEncoder>,
    pub work: Arc<crate::work::BulkWork>,
    pub db: Arc<dyn Corpus>,
    pub media: Arc<Media>,
    pub cache: Arc<dyn Cache>,
    pub caption: Arc<dyn crate::caption::CaptionProvider>,
    pub compute: Arc<dyn Compute>,
    pub encoder: Arc<dyn EmbeddingProvider>,
    pub fingerprint: Fingerprint,
    pub configure: Configure,
    pub create: CreateMatrix,
    pub available: fn() -> bool,
    pub progressive: bool,
}
pub struct Generation {
    pub pictures: crate::reference::Capabilities,
    pub text_floor: Option<crate::screen::MinimumScores>,
    pub manifest: Manifest,
    pub matrix: Arc<dyn Matrix>,
    pub epoch: u64,
    /// A prefix cannot take the place of a complete index in rollback history.
    pub parent: Option<Head>,
    pub images: HashMap<AssetId, Digest>,
    pub descriptions: HashMap<AssetId, crate::caption::Label>,
    pub subjects: HashMap<AssetId, String>,
    pub(crate) subject_cache: crate::screen::SubjectCache,
}
#[derive(Default, Debug, Clone)]
pub struct Progress {
    pub phase: &'static str,
    pub files: usize,
    pub images: usize,
    pub total: usize,
    pub done: usize,
    pub reused: usize,
    pub inferred: usize,
    pub captioned: usize,
    pub generated: usize,
    pub failures: usize,
    pub eligible: usize,
    /// Eligible inputs actually examined in the requested caption scope, including failures.
    pub examined: usize,
}
struct Record {
    asset: Asset,
    text: String,
    picture: Option<Digest>,
    corrected: bool,
}
pub type Notify<'a> = &'a dyn Fn(&Progress) -> Result<()>;
pub type Present<'a> = &'a dyn Fn(Generation, Prefix) -> Result<()>;
pub struct Builder<'a> {
    pub present: Option<Present<'a>>,
    pub minimum: usize,
    pub resources: &'a Resources,
    pub config: Configuration,
    pub caption_source: Option<String>,
    pub action: Action,
    pub notify: Notify<'a>,
    pub progress: Progress,
}
fn same(a: &Version, b: &Version) -> bool {
    a.catalog == b.catalog && a.scope == b.scope
}

fn words(s: &str) -> String {
    let mut prev = false;
    let mut out = String::new();
    for c in s.chars().take(150) {
        if prev && c.is_ascii_uppercase() {
            out.push(' ')
        }
        out.push(if c == '_' { ' ' } else { c });
        prev = c.is_ascii_lowercase();
    }
    out.replace("<|", "＜|")
}
fn describe(a: &Asset, correction: Option<&String>, axes: [Option<u32>; 3]) -> String {
    let mut text = correction.map_or_else(|| words(&a.name), |s| s.replace("<|", "＜|"));
    if let Some(n) = a.components {
        if a.kind == "model" {
            text.push_str(&format!("\n网格实例数 {n}"));
        } else {
            text.push_str(&format!("\n蓝图组件数 {n}"));
        }
    }
    if let [Some(x), Some(y), Some(z)] = axes {
        text.push_str(&format!(
            "\nXYZ cm [{}, {}, {}]",
            x as f64 / 10.,
            y as f64 / 10.,
            z as f64 / 10.
        ));
    }
    text.chars().take(520).collect()
}

impl Builder<'_> {
    fn phase(&mut self, name: &'static str) -> Result<()> {
        self.progress.phase = name;
        (self.notify)(&self.progress)
    }
    fn check(&self, version: &Version) -> Result<()> {
        (self.notify)(&self.progress)?;
        self.resources.compute.reserve(32 << 20)?;
        if self.action == Action::Build && !(self.resources.available)() {
            return Err(Error::Busy);
        }
        if !same(&self.resources.db.current_version()?, version) {
            return Err(Error::ScopeChanged);
        }
        Ok(())
    }
    fn corpus(&mut self) -> Result<(Vec<Record>, Version, Vec<u8>)> {
        self.phase("inventory")?;
        let r = self.resources;
        let snapshot = r.db.snapshot(&ScopeSpec {
            objects_only: true,
            ..Default::default()
        })?;
        if snapshot.items.is_empty() {
            return Err(Error::NotVisible);
        }
        let notes =
            r.db.board()?
                .corrections
                .into_iter()
                .collect::<HashMap<_, _>>();
        let mut records = Vec::with_capacity(snapshot.items.len());
        let mut membership = Vec::new();
        let mut items = snapshot.items.into_iter();
        while !items.as_slice().is_empty() {
            self.check(&snapshot.version)?;
            let count = items.len().min(64);
            let facts =
                r.db.index_facts(&items.as_slice()[..count], &snapshot.version)?;
            if facts.len() != count {
                return Err(Error::Blocked);
            }
            for fact in facts {
                let a = items.next().ok_or(Error::Blocked)?;
                if fact.id != a.id || fact.revision != a.rev {
                    return Err(Error::RevisionConflict);
                }
                let text = describe(&a, notes.get(&a.id), fact.axes);
                membership.extend((r.fingerprint)(a.id.0.as_bytes())?);
                membership.extend(a.rev.0.to_le_bytes());
                membership.extend((r.fingerprint)(&a.evidence)?);
                records.push(Record {
                    // An explicit form has priority even when no textual correction
                    // was entered. In that case describe() keeps the original name.
                    corrected: notes.contains_key(&a.id) || a.form != "unknown",
                    asset: a,
                    text,
                    picture: fact.picture,
                });
            }
        }
        self.progress.files = records.len();
        self.progress.images = records.iter().filter(|r| r.picture.is_some()).count();
        self.progress.total = self
            .config
            .models
            .iter()
            .map(|(role, _)| {
                if *role == Role::Documents {
                    self.progress.files
                } else {
                    self.progress.images
                }
            })
            .sum();
        Ok((records, snapshot.version, membership))
    }

    fn mask_key(&self, seal: &Digest) -> Result<Digest> {
        (self.resources.fingerprint)(&[b"used-captions-1".as_slice(), seal].concat())
    }
    fn bake(
        &mut self,
        items: &mut [Record],
        v: &Version,
        head: Head,
    ) -> Result<(HashMap<AssetId, crate::caption::Label>, Vec<u8>)> {
        use crate::caption::{Label, get, save};
        let mut labels = HashMap::new();
        let mut mask = vec![0u8; items.len()];
        if self.config.code & 16 == 0 {
            return Ok((labels, mask));
        }
        self.progress.eligible = items
            .iter()
            .filter(|it| {
                !it.corrected
                    && it.picture.is_some()
                    && self
                        .caption_source
                        .as_ref()
                        .is_none_or(|s| s == &it.asset.source.0)
            })
            .count();
        self.phase("captions")?;
        let r = self.resources;
        let gpu = self.config.device != crate::encoding::Device::Cpu;
        let recipe = if gpu {
            (r.fingerprint)(&[r.caption.recipe()?, r.compute.gpu_recipe()?].concat())?
        } else {
            r.caption.recipe()?
        };
        let previous = match self.action {
            Action::Build => None,
            Action::Rollback | Action::Rebase => head.previous,
            Action::Reopen | Action::RestorePrefix => head.active,
        };
        if self.action == Action::Rebase {
            mask = membership::restore(r, &previous.ok_or(Error::RevisionConflict)?.seal, items)?;
        } else if self.action != Action::Build {
            let k = self.mask_key(&previous.ok_or(Error::RevisionConflict)?.seal)?;
            mask = get(r, k)?.ok_or(Error::RevisionConflict)?;
            if mask.len() != items.len() || mask.iter().any(|&v| v > 1) {
                return Err(Error::Blocked);
            }
        }
        let mut recognized = false;
        let mut consecutive_failures = 0;
        for (i, record) in items.iter_mut().enumerate() {
            // Keep the boundary even if the record at the checkpoint has no picture.
            if i % 32 == 0 {
                self.check(v)?;
            }
            let selected = self
                .caption_source
                .as_ref()
                .is_none_or(|s| s == &record.asset.source.0);
            recognized |= selected;
            if record.corrected || (self.action != Action::Build && mask[i] == 0) {
                continue;
            }
            let Some(image) = record.picture else {
                continue;
            };
            let key = (r.fingerprint)(&[recipe, image].concat())?;
            let label = if let Some(bytes) = get(r, key)? {
                Label::decode(&bytes)?
            } else {
                if self.action != Action::Build {
                    return Err(Error::Blocked);
                }
                if !selected {
                    continue;
                }
                self.check(v)?;
                let png = r.media.thumbnail(&record.asset.id, record.asset.rev.0)?;
                let label = match r.caption.describe(&png, image, gpu) {
                    Ok(result) => result,
                    Err(Error::ProviderUnavailable) => {
                        self.progress.failures += 1;
                        self.progress.examined += 1;
                        (self.notify)(&self.progress)?;
                        consecutive_failures += 1;
                        if consecutive_failures >= 3 {
                            return Err(Error::ProviderUnavailable);
                        }
                        continue;
                    }
                    Err(e) => return Err(e),
                };
                self.check(v)?;
                save(r, key, &label.encode()?)?;
                self.progress.generated += 1;
                consecutive_failures = 0;
                label
            };
            mask[i] = 1;
            record.text.push_str("\n外观线索 ");
            record.text.extend(label.attributes().chars().take(850));
            labels.insert(record.asset.id.clone(), label);
            self.progress.captioned += 1;
            if selected {
                self.progress.examined += 1;
            }
            (self.notify)(&self.progress)?;
        }
        if !recognized {
            return Err(Error::NotVisible);
        }
        Ok((labels, mask))
    }
    fn lane(
        &mut self,
        items: &[Record],
        version: &Version,
        space: Space,
        role: Role,
    ) -> Result<Column> {
        let r = self.resources;
        let text = role == Role::Documents;
        self.phase(match role {
            Role::Documents => "documents",
            Role::Pictures => "pictures",
            Role::VisualNeighbors => "neighbors",
        })?;
        let recipe = (r.fingerprint)(
            &[
                space.protocol.as_slice(),
                if text { b"doc-1" } else { b"png-1" },
            ]
            .concat(),
        )?;
        let recipe = match self.config.device {
            crate::encoding::Device::Cpu => recipe,
            mode => {
                let precision = if mode == crate::encoding::Device::Cuda32 {
                    "fp32"
                } else {
                    "bf16"
                };
                (r.fingerprint)(
                    &[
                        recipe.as_slice(),
                        &r.compute.gpu_recipe()?,
                        precision.as_bytes(),
                    ]
                    .concat(),
                )?
            }
        };
        let mut feature = Feature {
            role,
            space: space.clone(),
            rows: Vec::new(),
            values: Vec::new(),
        };
        let mut keys = Vec::new();
        let mut contents = Vec::new();
        for (i, record) in items.iter().enumerate() {
            let input = if text {
                (r.fingerprint)(record.text.as_bytes())?
            } else if let Some(h) = record.picture {
                h
            } else {
                continue;
            };
            keys.push((r.fingerprint)(&[recipe, input].concat())?);
            feature.rows.push(i);
        }
        let width = space.dimension.checked_mul(4).ok_or(Error::Blocked)?;
        let values = keys
            .len()
            .checked_mul(space.dimension)
            .ok_or(Error::Blocked)?;
        feature
            .values
            .try_reserve_exact(values)
            .map_err(|_| Error::Busy)?;
        let stride = if text { 8 } else { 4 };
        // Cached records need no model call. Only the checked vector bytes cross the
        // adapter boundary, with the read transaction closed before any computation.
        for (offset, block) in keys.chunks(CACHE_BLOCK).enumerate() {
            self.check(version)?;
            let result = r.cache.load_block(block, width)?;
            let mut rows = cached::decode(block, width, result, r.fingerprint)?;
            for (batch, group) in block.chunks(stride).enumerate() {
                let start = offset * CACHE_BLOCK + batch * stride;
                let mut missing = Vec::new();
                let mut texts = Vec::new();
                let mut images = Vec::new();
                for (i, &key) in group.iter().enumerate() {
                    if rows.contains_key(&key) || missing.contains(&key) {
                        continue;
                    }
                    if self.action != Action::Build {
                        return Err(Error::RevisionConflict);
                    }
                    if missing.is_empty() {
                        self.check(version)?;
                    }
                    let record = &items[feature.rows[start + i]];
                    if text {
                        texts.push(record.text.clone())
                    } else {
                        let a = &record.asset;
                        let png = r.media.thumbnail(&a.id, a.rev.0)?;
                        if Some((r.fingerprint)(&png)?) != record.picture {
                            return Err(Error::RevisionConflict);
                        }
                        images.push(png);
                    }
                    missing.push(key);
                }
                if !missing.is_empty() {
                    self.check(version)?;
                    let batch = Batch {
                        task: if text {
                            Task::Documents
                        } else {
                            Task::Pictures
                        },
                        texts: &texts,
                        images: &images,
                    };
                    let encoded = r.encoder.build(&space, batch, self.config.device)?;
                    if encoded.len() != missing.len() {
                        return Err(Error::ProviderUnavailable);
                    }
                    self.check(version)?;
                    for (&key, row) in missing.iter().zip(encoded) {
                        if row.len() != space.dimension {
                            return Err(Error::ProviderUnavailable);
                        }
                        let bytes = row.iter().flat_map(|v| v.to_le_bytes()).collect::<Vec<_>>();
                        let hash = (r.fingerprint)(&[key.as_slice(), &bytes].concat())?;
                        r.cache.save(&key, &hash, &bytes)?;
                        if r.cache.load(&key)? != Some((hash, bytes)) {
                            return Err(Error::Storage);
                        }
                        rows.insert(key, (hash, row));
                    }
                }
                for key in group {
                    let (hash, row) = rows.get(key).ok_or(Error::Blocked)?;
                    contents.extend_from_slice(key);
                    contents.extend_from_slice(hash);
                    feature.values.extend_from_slice(row);
                }
                self.progress.inferred += missing.len();
                self.progress.reused += group.len() - missing.len();
                self.progress.done += group.len();
                (self.notify)(&self.progress)?;
            }
        }
        let lane = Lane {
            role,
            query_recipe: space.protocol,
            source_recipe: recipe,
            space,
            authorized_set: [0; 32],
            content: [0; 32],
            rows: keys.len() as u64,
            candidates: items.len() as u64,
        };
        Ok(Column {
            lane,
            feature,
            contents,
        })
    }

    pub fn run(&mut self) -> Result<Generation> {
        let r = self.resources;
        self.phase("checking")?;
        // Reopen / exact rollback can only read checked features. Neither path may infer
        // missing documents, run image annotation or acquire an accelerator.
        if self.action == Action::Build && !(r.available)() {
            return Err(Error::Busy);
        }
        r.compute.reserve(64 << 20)?;
        r.compute.verify()?;
        let head = r.db.head()?;
        let (mut items, version, membership) = self.corpus()?;
        if matches!(self.action, Action::Rollback | Action::Rebase) {
            let prior = head.previous.ok_or(Error::RevisionConflict)?;
            if prior.config != self.config.code {
                return Err(Error::RevisionConflict);
            }
            if (prior.scope, prior.catalog) != (version.scope, version.catalog) {
                self.action = Action::Rebase;
                self.phase("reconciling")?;
            }
        }
        let estimate = (self.progress.total as u64)
            .checked_mul(8192)
            .ok_or(Error::Blocked)?;
        r.compute.reserve(estimate.saturating_add(64 << 20))?;
        let restore = if self.action == Action::RestorePrefix {
            let p = r.cache.prefix()?.ok_or(Error::RevisionConflict)?;
            if !p.valid(
                head.epoch,
                version.scope,
                version.catalog,
                self.config.code,
                items.len(),
            ) {
                return Err(Error::ScopeChanged);
            }
            items.truncate(p.covered);
            Some(p)
        } else {
            None
        };
        let (descriptions, mask) = self.bake(&mut items, &version, head)?;
        r.compute.unload(Worker::Caption);
        r.compute.unload(Worker::Vulkan);
        let mut columns: Vec<Column> = Vec::new();
        let mut begin = 0;
        let steps = if self.present.is_some()
            && self.action == Action::Build
            && matches!(self.config.code, 1 | 33)
        {
            batches::boundaries(items.len(), self.minimum)
        } else {
            vec![items.len()]
        };
        let mut warmed = Vec::new();
        for end in steps {
            let bytes = end.checked_mul(32 + 8 + 32).ok_or(Error::Blocked)?;
            let members = (r.fingerprint)(membership.get(..bytes).ok_or(Error::Blocked)?)?;
            let final_step = end == items.len();
            for (i, (role, space)) in self.config.models.clone().into_iter().enumerate() {
                let part = self.lane(&items[begin..end], &version, space, role)?;
                if begin == 0 {
                    columns.push(part);
                } else {
                    columns[i].extend(part, begin)?;
                }
                columns[i].bind(members, r.fingerprint)?;
                if final_step && self.config.device == crate::encoding::Device::Cpu {
                    r.compute.unload(if role == Role::Documents {
                        Worker::IndexText
                    } else {
                        Worker::IndexVision
                    });
                }
            }
            if final_step {
                break;
            }
            // Authorization and matrix checks are identical for all scopes. A
            // missing image contributes only to the text lane.
            if end > self.minimum {
                let mut features = Vec::new();
                let mut lanes = Vec::new();
                for column in &columns {
                    if column.lane.rows > 0 {
                        features.push(column.feature.clone());
                        lanes.push(column.lane.clone());
                    }
                }
                self.warm(&lanes, &version, &mut warmed)?;
                let mut checked =
                    self.assemble(&items[..end], &version, lanes, features, HashMap::new())?;
                checked.parent = Some(head);
                let proof = Prefix {
                    head: head.epoch,
                    scope: version.scope,
                    catalog: version.catalog,
                    code: self.config.code,
                    covered: end,
                    total: items.len(),
                    seal: checked.manifest.seal,
                };
                self.check(&version)?;
                self.present.ok_or(Error::Blocked)?(checked, proof)?;
            }
            begin = end;
        }
        let (lanes, features): (Vec<_>, Vec<_>) = columns
            .into_iter()
            .filter(|c| c.lane.rows > 0)
            .map(|c| (c.lane, c.feature))
            .unzip();
        r.compute.unload(Worker::Cuda32);
        r.compute.unload(Worker::Cuda16);
        self.warm(&lanes, &version, &mut warmed)?;
        let mut generation = self.assemble(&items, &version, lanes, features, descriptions)?;
        let manifest = &generation.manifest;
        self.check(&version)?;
        if let Some(proof) = restore {
            if proof.seal != manifest.seal || r.db.head()? != head {
                return Err(Error::RevisionConflict);
            }
            generation.parent = Some(head);
            return Ok(generation);
        }
        if self.config.code & 16 != 0 {
            match self.action {
                Action::Build | Action::Rebase => {
                    crate::caption::save(r, self.mask_key(&manifest.seal)?, &mask)?
                }
                Action::Reopen | Action::Rollback => {
                    let record = if self.action == Action::Reopen {
                        head.active
                    } else {
                        head.previous
                    };
                    if record.is_none_or(|row| row.seal != manifest.seal) {
                        return Err(Error::RevisionConflict);
                    }
                }
                Action::RestorePrefix => return Err(Error::Blocked),
            }
            membership::store(r, &manifest.seal, &items, &mask)?;
        }
        self.phase("activating")?;
        generation.epoch = publish(r, manifest, &version, head, self.action)?;
        Ok(generation)
    }

    fn warm(&mut self, lanes: &[Lane], version: &Version, warmed: &mut Vec<Space>) -> Result<()> {
        let r = self.resources;
        if lanes
            .iter()
            .all(|lane| lane.role == Role::VisualNeighbors || warmed.contains(&lane.space))
        {
            return Ok(());
        }
        self.phase("warming")?;
        for lane in lanes {
            if lane.role == Role::VisualNeighbors || warmed.contains(&lane.space) {
                continue;
            }
            self.check(version)?;
            let vectors = r.encoder.encode(
                &lane.space,
                Batch {
                    task: Task::Query,
                    texts: &["本机模型自检".into()],
                    images: &[],
                },
            )?;
            if vectors.len() != 1 || vectors[0].len() != lane.space.dimension {
                return Err(Error::ProviderUnavailable);
            }
            warmed.push(lane.space.clone());
        }
        Ok(())
    }

    fn assemble(
        &self,
        items: &[Record],
        version: &Version,
        lanes: Vec<Lane>,
        features: Vec<Feature>,
        descriptions: HashMap<AssetId, crate::caption::Label>,
    ) -> Result<Generation> {
        let r = self.resources;
        let matrix = (r.create)(
            items
                .iter()
                .map(|v| (v.asset.id.clone(), v.asset.rev))
                .collect(),
            features,
        )?;
        let images = items
            .iter()
            .filter_map(|v| v.picture.map(|h| (v.asset.id.clone(), h)))
            .collect();
        let mut manifest = Manifest {
            scope: version.scope,
            catalog: version.catalog,
            config: self.config.code,
            seal: [0; 32],
            lanes,
        };
        manifest.seal = seal(&manifest, r.fingerprint)?;
        manifest.validate(&Checked(r, &manifest).inspect(&manifest.seal)?)?;
        // Derived once per active generation. A corrected row is never given a predicted subject.
        let subjects = items
            .iter()
            .map(|r| {
                let subject = descriptions
                    .get(&r.asset.id)
                    .filter(|l| l.object != "不确定")
                    .map(|l| {
                        [l.object.as_str(), l.part.as_str(), l.structure.as_str()]
                            .into_iter()
                            .filter(|v| *v != "不确定")
                            .collect::<Vec<_>>()
                            .join(" ")
                            .replace("<|", "＜|")
                    })
                    .unwrap_or_else(|| {
                        if r.corrected {
                            r.text.clone()
                        } else {
                            words(&r.asset.name)
                        }
                    });
                (r.asset.id.clone(), subject.chars().take(180).collect())
            })
            .collect();
        Ok(Generation {
            pictures: self.config.pictures,
            text_floor: self.config.text_floor,
            subjects,
            subject_cache: Default::default(),
            manifest,
            matrix,
            epoch: 0,
            parent: None,
            images,
            descriptions,
        })
    }
}
fn seal(m: &Manifest, hash: Fingerprint) -> Result<Digest> {
    let mut bytes = Vec::new();
    for n in [m.config, m.scope, m.catalog] {
        bytes.extend(n.to_le_bytes());
    }
    for lane in &m.lanes {
        bytes.push(match lane.role {
            Role::Documents => 1,
            Role::Pictures => 2,
            Role::VisualNeighbors => 3,
        });
        for d in [
            lane.authorized_set,
            lane.space.weights,
            lane.query_recipe,
            lane.source_recipe,
            lane.content,
        ] {
            bytes.extend(d);
        }
        bytes.extend(lane.rows.to_le_bytes());
        bytes.extend(lane.candidates.to_le_bytes());
    }
    hash(&bytes)
}
struct Checked<'a>(&'a Resources, &'a Manifest);
impl Inspection for Checked<'_> {
    fn inspect(&self, expected: &Digest) -> Result<Manifest> {
        let Self(r, m) = self;
        if &seal(m, r.fingerprint)? != expected {
            return Err(Error::RevisionConflict);
        }
        for lane in &m.lanes {
            if !r.encoder.space(&lane.space.model)?.permits(&lane.space) {
                return Err(Error::Blocked);
            }
        }
        Ok((*m).clone())
    }
}
fn publish(r: &Resources, m: &Manifest, v: &Version, h: Head, action: Action) -> Result<u64> {
    let measured = Checked(r, m);
    let selected = if h.active.is_some_and(|p| p.seal == m.seal) {
        reopen(r.db.as_ref(), &measured, m, v)?
    } else {
        if action == Action::Reopen {
            return Err(Error::RevisionConflict);
        }
        activate(
            r.db.as_ref(),
            &measured,
            h,
            if action == Action::Rollback {
                Intent::Rollback
            } else {
                Intent::Install
            },
            m,
            || false,
        )?
    };
    r.cache.choose(m.config)?;
    Ok(selected.epoch)
}

//! Opt-in controller. A request uses one immutable gallery; paused work cannot replace it.
use crate::{
    encoding::{Budget, Worker},
    indexer::{Action, Builder, Generation, Progress, Resources},
    matrix::{Fusion, Input},
    rank::{Embeddings, RankProvider, Request, Response},
    screen::{Evidence, Survey},
    semantic::{Channel, Lookup},
};
use shijing_domain::{
    Error, Result,
    binding::{Digest, Role},
    catalog::{ScopeSpec, SearchMode},
    retrieval::{Ranking, Space},
};
use std::{
    collections::VecDeque,
    sync::{Arc, Mutex, MutexGuard},
};

#[derive(Default, Clone)]
pub struct Status {
    pub progress: Progress,
    pub running: bool,
    pub phase: &'static str,
    pub code: u64,
    pub active: Option<(u64, u64)>,
    pub covered: usize,
    pub covered_images: usize,
    pub partial: bool,
    pub previous: Option<u64>,
    pub prior_changed: bool,
    pub fault: Option<Error>,
    pub checks: usize,
    pub checkpoint: Option<crate::indexer::Checkpoint>,
    pub source: Option<String>,
    pub encoded: u64,
    pub hits: u64,
    pub repeated: u64,
    pub operation: String,
    pub purpose: &'static str,
}

#[derive(Default)]
struct State {
    info: Status,
    stop: bool,
    active: Option<Arc<Generation>>,
    prefix_serial: u64,
    vectors: VecDeque<(Digest, Vec<f32>)>,
    // Only in-memory, bound to this active generation. Never persist search phrases.
    results: VecDeque<(ScopeSpec, Survey)>,
}

pub struct Smart {
    r: Resources,
    book: crate::reference::Book,
    state: Mutex<State>,
}

impl Smart {
    pub fn new(r: Resources) -> Arc<Self> {
        let result = Arc::new(Self {
            r,
            state: Mutex::new(State::default()),
            book: crate::reference::Book::default(),
        });
        // A view saved during a paused initial build can be reconstructed from
        // checked cache bytes. This does not resume embedding or install a new head.
        if result.r.progressive
            && let Ok(Some(prefix)) = result.r.cache.prefix()
            && let Ok(Some(pending)) = result.r.cache.pending()
            && pending.code == prefix.code
            && pending.source.is_none()
            && let Ok(head) = result.r.db.head()
            && let Ok(version) = result.r.db.current_version()
            && prefix.valid(
                head.epoch,
                version.scope,
                version.catalog,
                pending.code,
                prefix.total,
            )
            && result
                .start("prefix", prefix.code, Action::RestorePrefix)
                .is_ok()
        {
            return result;
        }
        if let Ok(Some(code)) = result.r.cache.setting() {
            // The private setting records opt-in. The transactional catalog pointer is
            // authoritative if a crash interrupted an update to the derived cache.
            if let Ok(Some(pointer)) = result.r.db.head().map(|h| h.active) {
                if let Err(error) = result.start("reopen", pointer.config, Action::Reopen)
                    && let Ok(mut state) = result.state.lock()
                {
                    state.info.code = pointer.config;
                    state.info.fault = Some(error);
                    state.info.phase = "failed";
                }
            } else if let Ok(mut state) = result.state.lock() {
                state.info.code = code;
                state.info.fault = Some(Error::RevisionConflict);
                state.info.phase = "failed";
            }
        }
        result
    }
    fn lock(&self) -> Result<MutexGuard<'_, State>> {
        self.state.lock().map_err(|_| Error::Busy)
    }
    fn current(&self) -> Result<Arc<Generation>> {
        let v = self
            .lock()?
            .active
            .clone()
            .ok_or(Error::ProviderUnavailable)?;
        let head = self.r.db.head()?;
        if let Some(parent) = v.parent {
            if parent != head {
                return Err(Error::ListExpired);
            }
        } else if head.epoch != v.epoch
            || head
                .active
                .is_none_or(|p| p.seal != v.manifest.seal || p.config != v.manifest.config)
        {
            return Err(Error::ListExpired);
        }
        let current = self.r.db.current_version()?;
        if v.manifest.scope != current.scope || v.manifest.catalog != current.catalog {
            return Err(Error::ScopeChanged);
        }
        Ok(v)
    }
    pub fn reference(
        &self,
        request: crate::reference::Request<'_>,
        budget: &Budget<'_>,
    ) -> Result<Arc<crate::reference::Entry>> {
        let g = self.current()?;
        let entry = crate::reference::prepare(&self.r, &g, request, budget)?;
        budget.check()?;
        if !Arc::ptr_eq(&g, &self.current()?) {
            return Err(Error::ListExpired);
        }
        let state = self.lock()?;
        if state.active.as_ref().is_none_or(|a| !Arc::ptr_eq(a, &g)) {
            return Err(Error::ListExpired);
        }
        self.book.keep(entry, (budget.now)())
    }
    pub fn forget(&self, token: Digest) -> Result<bool> {
        self.book.remove(token)
    }
    pub fn can_caption(&self) -> bool {
        self.r.compute.can_caption()
    }
    pub fn acceleration(&self) -> bool {
        self.r.compute.accelerator()
    }
    pub fn status(&self) -> Result<Status> {
        let mut result = self.lock()?.info.clone();
        result.checks = self.r.compute.verified_count();
        let permitted = |config: u64| {
            (config & 16 == 0 || self.can_caption()) && (config & 32 == 0 || self.acceleration())
        };
        result.checkpoint = self.r.cache.pending()?.filter(|v| permitted(v.code));
        if let Ok(g) = self.current() {
            result.covered = g.subjects.len();
            result.covered_images = g.images.len();
            result.partial = g.parent.is_some();
            result.active = Some((g.manifest.config, g.epoch));
        }
        if let Some(previous) = self.r.db.head()?.previous.filter(|p| permitted(p.config)) {
            let v = self.r.db.current_version()?;
            result.previous = Some(previous.config);
            result.prior_changed = (v.scope, v.catalog) != (previous.scope, previous.catalog);
        }
        if result.phase.is_empty() {
            result.phase = "idle";
        }
        if !result.running && result.phase == "ready" && result.active.is_none() {
            result.phase = "stale";
        }
        Ok(result)
    }
    pub fn description(
        &self,
        id: &shijing_domain::AssetId,
    ) -> Result<Option<crate::caption::Label>> {
        let g = self.current()?;
        self.r.db.detail(id)?;
        let label = g.descriptions.get(id).cloned();
        if self.current()?.epoch != g.epoch {
            return Err(Error::ListExpired);
        }
        Ok(label)
    }
    pub fn start(self: &Arc<Self>, op: &str, code: u64, action: Action) -> Result<()> {
        self.start_in(op, code, action, None)
    }
    pub fn start_in(
        self: &Arc<Self>,
        op: &str,
        code: u64,
        action: Action,
        caption_source: Option<String>,
    ) -> Result<()> {
        let code = if action == Action::Rollback {
            self.r.db.head()?.previous.ok_or(Error::Blocked)?.config
        } else {
            code
        };
        if code & 16 != 0 && !self.r.compute.can_caption() {
            return Err(Error::ProviderUnavailable);
        }
        if self.r.progressive
            && action == Action::Build
            && code & 16 != 0
            && !self.current().is_ok_and(|g| g.parent.is_none())
        {
            return Err(Error::Busy);
        }
        let config = (self.r.configure)(code, self.r.encoder.as_ref())?;
        if action == Action::Build
            && config.device != crate::encoding::Device::Cpu
            && !self.r.compute.accelerator()
        {
            return Err(Error::ProviderUnavailable);
        }
        let permit;
        {
            let mut state = self.lock()?;
            if op == state.info.operation {
                return if code == state.info.code && caption_source == state.info.source {
                    Ok(())
                } else {
                    Err(Error::OperationMismatch)
                };
            }
            if state.info.running {
                return Err(Error::Busy);
            }
            permit = (action == Action::Build)
                .then(|| self.r.work.try_begin())
                .transpose()?;
            if action == Action::Build
                && self
                    .r
                    .cache
                    .pending()?
                    .as_ref()
                    .is_none_or(|p| p.code != code || p.source != caption_source)
            {
                self.r.cache.remember(Some(&crate::indexer::Checkpoint {
                    code,
                    source: caption_source.clone(),
                    ..Default::default()
                }))?;
            }
            state.stop = false;
            state.info = Status {
                operation: op.into(),
                purpose: match action {
                    Action::Build => "build",
                    Action::Reopen | Action::RestorePrefix => "reopen",
                    Action::Rollback | Action::Rebase => "rollback",
                },
                source: caption_source.clone(),
                phase: "starting",
                running: true,
                code,
                ..Default::default()
            };
        }
        let manager = self.clone();
        std::thread::spawn(move || {
            let _permit = permit;
            let notify = |progress: &Progress| {
                let mut state = manager.lock()?;
                let old = &state.info.progress;
                if action == Action::Build
                    && (progress.done != 0 || progress.captioned != 0)
                    && (progress.phase != old.phase
                        || progress.done / 64 != old.done / 64
                        || progress.captioned / 32 != old.captioned / 32
                        || progress.generated != old.generated
                        || state.stop)
                {
                    manager.r.cache.remember(Some(&crate::indexer::Checkpoint {
                        code,
                        source: state.info.source.clone(),
                        completed: progress.done as u64,
                        generated: progress.captioned as u64,
                    }))?;
                }
                state.info.progress = progress.clone();
                if state.stop {
                    return Err(Error::Busy);
                }
                state.info.phase = progress.phase;
                Ok(())
            };
            let expose = |mut g: Generation, p: crate::indexer::Prefix| -> Result<()> {
                let parent = g.parent.ok_or(Error::Blocked)?;
                let v = manager.r.db.current_version()?;
                if manager.r.db.head()? != parent
                    || !p.valid(parent.epoch, v.scope, v.catalog, code, p.total)
                {
                    return Err(Error::ScopeChanged);
                }
                let mut state = manager.lock()?;
                if state.stop {
                    return Err(Error::Busy);
                }
                manager.r.cache.set_prefix(Some(p))?;
                state.prefix_serial = state.prefix_serial.checked_add(1).ok_or(Error::Blocked)?;
                // SQLite history has only positive signed 64-bit epochs. A prefix
                // has a disjoint session-local revision and cannot be rolled back to.
                g.epoch = (1u64 << 63) | state.prefix_serial;
                manager.book.clear();
                state.active = Some(Arc::new(g));
                state.vectors.clear();
                state.results.clear();
                drop(state);
                manager.r.db.announce(0)
            };
            let current = manager.current().ok();
            let minimum = current.as_ref().map_or(0, |g| g.subjects.len());
            let allow_prefix = manager.r.progressive
                && action == Action::Build
                && current
                    .as_ref()
                    .is_none_or(|g| g.parent.is_some() && g.manifest.config == code);
            drop(current);
            let mut builder = Builder {
                present: if allow_prefix { Some(&expose) } else { None },
                minimum,
                resources: &manager.r,
                config,
                caption_source,
                action,
                notify: &notify,
                progress: Progress::default(),
            };
            let mut attempt = builder.run();
            for _ in 0..4 {
                if action != Action::Build || !matches!(attempt, Err(Error::ScopeChanged)) {
                    break;
                }
                builder.progress = Progress {
                    phase: "catchingUp",
                    ..Default::default()
                };
                attempt = notify(&builder.progress).and_then(|_| builder.run());
            }
            let result = attempt.and_then(|g| {
                if !matches!(action, Action::Reopen | Action::RestorePrefix) {
                    manager.r.cache.remember(None)?;
                }
                Ok(g)
            });
            manager.r.compute.unload(Worker::Caption);
            for worker in [Worker::Vulkan, Worker::Cuda32, Worker::Cuda16] {
                manager.r.compute.unload(worker);
            }
            manager.r.compute.unload(Worker::IndexText);
            manager.r.compute.unload(Worker::IndexVision);
            if let Ok(mut state) = manager.lock() {
                let keep = result.as_ref().ok().or(state.active.as_deref());
                let text: Vec<_> = keep
                    .into_iter()
                    .flat_map(|g| g.manifest.lanes.iter())
                    .filter(|l| l.role != Role::VisualNeighbors)
                    .map(|l| l.space.model.as_str())
                    .collect();
                manager.r.compute.keep_text(&text);
                if text.is_empty() {
                    manager.r.compute.unload(Worker::Text);
                }
                state.info.running = false;
                match result {
                    Ok(mut generation) => {
                        let partial = generation.parent.is_some();
                        if partial {
                            state.prefix_serial += 1;
                            generation.epoch = (1u64 << 63) | state.prefix_serial;
                        }
                        let epoch = if partial { 0 } else { generation.epoch };
                        manager.book.clear();
                        state.active = Some(Arc::new(generation));
                        state.vectors.clear();
                        state.results.clear();
                        state.info.phase = if partial { "paused" } else { "ready" };
                        state.info.fault = None;
                        drop(state);
                        let _ = manager.r.db.announce(epoch);
                    }
                    Err(e) => {
                        state.info.phase = if state.stop || e == Error::Busy {
                            "paused"
                        } else {
                            "failed"
                        };
                        state.info.fault = (!state.stop).then_some(e);
                    }
                }
            }
        });
        Ok(())
    }
    pub fn pause(&self) -> Result<()> {
        self.pause_current(None)
    }
    pub fn pause_current(&self, expected: Option<&str>) -> Result<()> {
        let mut state = self.lock()?;
        Self::request_pause(&mut state, expected)
    }
    fn request_pause(state: &mut State, expected: Option<&str>) -> Result<()> {
        if expected.is_some_and(|id| id != state.info.operation) {
            return Err(Error::RevisionConflict);
        }
        if !state.info.running || state.info.phase == "activating" {
            return Err(Error::Busy);
        }
        state.stop = true;
        state.info.phase = "pausing";
        Ok(())
    }
    pub fn disable(&self) -> Result<()> {
        let mut state = self.lock()?;
        if state.info.running {
            return Err(Error::Busy);
        }
        self.r.cache.set_prefix(None)?;
        self.r.cache.choose(0)?;
        state.active = None;
        self.book.clear();
        state.vectors.clear();
        state.results.clear();
        state.info = Status {
            phase: "disabled",
            ..Default::default()
        };
        self.r.encoder.unload();
        drop(state);
        self.r.db.announce(0)
    }
    fn query(
        &self,
        g: &Generation,
        space: &Space,
        text: &str,
        budget: &Budget<'_>,
    ) -> Result<Vec<f32>> {
        let key = (self.r.fingerprint)(
            &[
                g.manifest.seal.as_slice(),
                space.protocol.as_slice(),
                text.as_bytes(),
            ]
            .concat(),
        )?;
        {
            let mut s = self.lock()?;
            if let Some((_, v)) = s.vectors.iter().find(|(k, _)| k == &key) {
                let vector = v.clone();
                s.info.hits += 1;
                return Ok(vector);
            }
        }
        let vector = self.r.queries.encode(space, text, budget)?;
        let mut s = self.lock()?;
        if s.active.as_ref().is_none_or(|v| v.epoch != g.epoch) {
            return Err(Error::ListExpired);
        }
        s.info.encoded += 1;
        s.vectors.push_front((key, vector.clone()));
        s.vectors.truncate(128);
        Ok(vector)
    }
}
impl RankProvider for Smart {
    fn rank(&self, _: &Request) -> Result<Response> {
        Err(Error::CapabilityDenied)
    }
    fn grant(
        &self,
        token: Digest,
        instance: &str,
        now: u64,
    ) -> Result<Arc<shijing_domain::judgment::ImageGrant>> {
        let g = self.current()?;
        let entry = self.book.find(token, &g, now)?;
        if entry.grant.instance != instance {
            return Err(Error::CapabilityDenied);
        }
        if let Err(e) = crate::reference::current(&self.r, &g, &entry.grant.origin) {
            self.book.remove(token)?;
            return Err(e);
        }
        Ok(entry.grant.clone())
    }
    fn channel(&self) -> Option<Channel> {
        self.channel_for(None)
    }
    fn channel_for(&self, token: Option<Digest>) -> Option<Channel> {
        let g = self.current().ok()?;
        let space = if let Some(t) = token {
            self.book.find(t, &g, 0).ok()?.first(&g).ok()?.clone()
        } else {
            g.manifest
                .lanes
                .iter()
                .find(|l| l.role == Role::Documents)?
                .space
                .clone()
        };
        Some(Channel {
            space,
            config: g.manifest.config,
            index: g.epoch,
            epoch: g.epoch,
            limit: 200,
            timeout_ms: 5000,
        })
    }
    fn encode_for(
        &self,
        text: &str,
        image: Option<Digest>,
        space: &Space,
        budget: &Budget<'_>,
    ) -> Result<Embeddings> {
        budget.check()?;
        let g = self.current()?;
        if let Some(token) = image {
            let entry = self.book.find(token, &g, (budget.now)())?;
            if !entry.first(&g)?.permits(space)
                || entry.phrase != (self.r.fingerprint)(text.as_bytes())?
            {
                return Err(Error::CapabilityDenied);
            }
            if entry.mode != crate::reference::Mode::Split {
                return Ok(Embeddings {
                    primary: entry.vector.clone(),
                    extra: vec![],
                });
            }
        }
        let documents = g
            .manifest
            .lanes
            .iter()
            .find(|l| l.role == Role::Documents)
            .ok_or(Error::ProviderUnavailable)?;
        if !documents.space.permits(space) {
            return Err(Error::ListExpired);
        }
        let primary = self.query(&g, space, text, budget)?;
        let mut extra = Vec::new();
        for lane in &g.manifest.lanes {
            if lane.role == Role::VisualNeighbors || lane.shares_query(documents) {
                continue;
            }
            extra.push((
                lane.space.clone(),
                self.query(&g, &lane.space, text, budget)?,
            ));
        }
        Ok(Embeddings { primary, extra })
    }
    fn survey(
        &self,
        q: &Lookup<'_>,
        extra: &[(Space, Vec<f32>)],
        spec: &ScopeSpec,
        budget: &Budget<'_>,
    ) -> Result<Survey> {
        let g = self.current()?;
        check_generation(&g, q)?;
        {
            let mut state = self.lock()?;
            if state.active.as_ref().is_none_or(|v| !Arc::ptr_eq(v, &g)) {
                return Err(Error::ListExpired);
            }
            if let Some((_, cached)) = state.results.iter().find(|(key, survey)| {
                let hit = &survey.ranking;
                key == spec
                    && hit.stamp.reference == q.stamp.reference
                    && hit.stamp.epoch == q.stamp.epoch
                    && hit.stamp.index == q.stamp.index
                    && hit.stamp.config == q.stamp.config
                    && hit.stamp.scope == q.stamp.scope
                    && hit.stamp.catalog == q.stamp.catalog
                    && hit.stamp.limit == q.stamp.limit
                    && hit.stamp.evidence == q.stamp.evidence
                    && hit.space == *q.space
            }) {
                let mut survey = cached.clone();
                survey.renew(q.stamp);
                survey.ranking.check(q.stamp, q.space, q.allowed)?;
                state.info.repeated += 1;
                return Ok(survey);
            }
        }
        let reference = q
            .stamp
            .reference
            .map(|t| self.book.find(t, &g, (budget.now)()))
            .transpose()?;
        let mode = reference.as_ref().map(|v| v.mode);
        let inputs = if let Some(entry) = reference.as_ref() {
            if !matches!(
                spec.mode,
                SearchMode::Raw | SearchMode::Fast | SearchMode::Deep
            ) {
                return Err(Error::InvalidInput);
            }
            let split = if entry.mode == crate::reference::Mode::Split {
                lanes(&g, q, extra, SearchMode::Raw)?
            } else {
                vec![]
            };
            entry.inputs(&g, q, split)?
        } else {
            lanes(&g, q, extra, spec.mode)?
        };
        let mut negative = Vec::new();
        if !spec.without.is_empty() {
            if !spec.mode.assessed() {
                return Err(Error::InvalidInput);
            }
            for lane in &inputs {
                if lane.role != Role::VisualNeighbors {
                    negative.push((
                        lane.role,
                        lane.space,
                        self.query(&g, lane.space, &spec.without, budget)?,
                    ));
                }
            }
            if negative.is_empty() {
                return Err(Error::ProviderUnavailable);
            }
        }
        let exclusion = negative
            .iter()
            .map(|(role, space, vector)| Input {
                role: *role,
                space,
                vector,
            })
            .collect::<Vec<_>>();
        // Never infer whether a hidden source has captions. The authorized subset and
        // its own configuration determine whether we can use calibrated text evidence.
        let corroborated = spec.mode.assessed()
            && mode.is_none()
            && g.text_floor.is_some()
            && q.allowed.len() >= 32
            && q.allowed.keys().any(|id| g.descriptions.contains_key(*id));
        let method = match spec.mode {
            _ if mode == Some(crate::reference::Mode::Split) => Fusion::Split,
            SearchMode::Reciprocal => Fusion::Reciprocal,
            _ if corroborated => Fusion::Corroborated,
            SearchMode::Fast | SearchMode::Deep => Fusion::VisualPriority,
            _ => Fusion::Standard,
        };
        let outcome = g.matrix.score(q, &inputs, method)?;
        let evidence = Evidence {
            generation: &g,
            encoder: self.r.queries.as_ref(),
            budget,
            request: q,
            inputs: &inputs,
            negative: &exclusion,
        };
        let mut survey = evidence.evaluate(spec.mode, outcome, corroborated)?;
        budget.check()?;
        if let Some(token) = q.stamp.reference {
            self.book.find(token, &g, (budget.now)())?;
            if let Some(trace) = survey.trace.as_mut() {
                trace.reference = mode;
            }
            return Ok(survey);
        }
        let mut state = self.lock()?;
        if state.active.as_ref().is_none_or(|v| !Arc::ptr_eq(v, &g)) {
            return Err(Error::ListExpired);
        }
        // Never memoize a failed refinement as a successful deep query.
        if spec.mode != SearchMode::Deep || survey.order.is_some() {
            if state.results.len() >= 80 {
                state.results.pop_front();
            }
            state.results.push_back((spec.clone(), survey.clone()));
        }
        Ok(survey)
    }
    fn retrieve_with(&self, q: &Lookup<'_>, extra: &[(Space, Vec<f32>)]) -> Result<Ranking> {
        let g = self.current()?;
        check_generation(&g, q)?;
        let inputs = lanes(&g, q, extra, SearchMode::Raw)?;
        Ok(g.matrix.score(q, &inputs, Fusion::Standard)?.ranking)
    }
}
fn check_generation(g: &Generation, q: &Lookup<'_>) -> Result<()> {
    if q.stamp.epoch != g.epoch
        || q.stamp.index != g.epoch
        || q.stamp.config != g.manifest.config
        || (q.stamp.catalog, q.stamp.scope) != (g.manifest.catalog, g.manifest.scope)
    {
        return Err(Error::ListExpired);
    }
    Ok(())
}
fn lanes<'a>(
    g: &'a Generation,
    q: &'a Lookup<'_>,
    extra: &'a [(Space, Vec<f32>)],
    mode: SearchMode,
) -> Result<Vec<Input<'a>>> {
    let mut inputs = Vec::new();
    for lane in &g.manifest.lanes {
        if lane.role == Role::VisualNeighbors
            || (mode == SearchMode::Documents && lane.role != Role::Documents)
            || (mode == SearchMode::Pictures && lane.role != Role::Pictures)
        {
            continue;
        }
        let vector = if lane.space.permits(q.space) {
            q.input
        } else {
            extra
                .iter()
                .find(|(s, _)| lane.space.permits(s))
                .ok_or(Error::ProviderUnavailable)?
                .1
                .as_slice()
        };
        inputs.push(Input {
            role: lane.role,
            space: &lane.space,
            vector,
        });
    }
    if inputs.is_empty() {
        return Err(Error::ProviderUnavailable);
    }
    Ok(inputs)
}

#[test]
fn pause_is_bound_to_observed_operation_and_cannot_interrupt_commit() {
    let mut state = State {
        info: Status {
            operation: "new".into(),
            phase: "captions",
            running: true,
            ..Default::default()
        },
        ..Default::default()
    };
    assert_eq!(
        Smart::request_pause(&mut state, Some("past")),
        Err(Error::RevisionConflict)
    );
    assert!(!state.stop);
    state.info.phase = "activating";
    assert_eq!(
        Smart::request_pause(&mut state, Some("new")),
        Err(Error::Busy)
    );
    assert!(!state.stop);
    state.info.phase = "pictures";
    Smart::request_pause(&mut state, Some("new")).unwrap();
    assert!(state.stop);
    assert_eq!(state.info.phase, "pausing");
}

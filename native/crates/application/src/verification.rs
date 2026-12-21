//! Only a freshly registered rehearsal project and the current editor can qualify a plan.
use crate::{
    encoding::Fingerprint,
    library::Link,
    observer::{Observation, Observer, Verb},
    shipment::Draft,
    targets::{Project, Targets},
};
use shijing_domain::{Error, Result, binding::Digest, object::class_path, transfer::Part};
use std::{
    collections::BTreeMap,
    sync::{Arc, Mutex},
};

#[derive(Clone)]
pub struct FileSpec {
    pub source: Link,
    pub key: String,
    pub evidence: Vec<u8>,
    pub package: String,
    pub extension: String,
    pub part: Part,
    pub reuse: bool,
    pub entry: bool,
}
impl FileSpec {
    pub fn relative(&self) -> Result<String> {
        if !shijing_domain::inspection::game_path(&self.package)
            || !matches!(
                self.extension.as_str(),
                "uasset" | "uexp" | "ubulk" | "uptnl" | "upayload"
            )
        {
            return Err(Error::Blocked);
        }
        Ok(format!("{}.{}", &self.package[6..], self.extension))
    }
}
#[derive(Clone)]
pub struct Expected {
    pub kind: String,
    pub parent: Option<String>,
    pub native_parent: Option<String>,
    // Declared templates and directly referenced meshes resolved to the same approved source.
    // The second count is meaningful only after the entire observation has matched.
    pub graph_support: Option<(u32, usize)>,
    pub generated: Option<String>,
    pub slots: Option<u32>,
    pub skeleton: Option<String>,
}
#[derive(Clone)]
pub struct Materials {
    pub files: Vec<FileSpec>,
    pub objects: BTreeMap<String, Expected>,
    pub entries: Vec<String>,
}
impl Materials {
    pub fn of(d: &Draft) -> Result<Self> {
        let plan = d.plan.as_ref().ok_or(Error::Blocked)?;
        if d.qualification.is_none() || !d.issues.is_empty() {
            return Err(Error::Blocked);
        }
        let e = &d.evidence;
        let entries = e
            .input
            .sources
            .iter()
            .map(|g| g.entry.clone())
            .collect::<Vec<_>>();
        let mut objects = BTreeMap::new();
        let mut mapping = BTreeMap::new();
        for f in &e.ledger {
            let source = e
                .links
                .iter()
                .find(|l| l.id == f.source)
                .ok_or(Error::Blocked)?;
            let tag = |k: &str| {
                f.metadata
                    .tags
                    .get(k)
                    .and_then(|s| class_path(s))
                    .map(str::to_owned)
            };
            let row = Expected {
                kind: f.class.clone(),
                parent: tag("ParentClass"),
                native_parent: tag("NativeParentClass"),
                graph_support: if f.class == "Blueprint"
                    && entries.contains(&f.package)
                    && f.metadata.scripts
                {
                    let required = f
                        .metadata
                        .mesh_refs
                        .iter()
                        .filter(|p| p.starts_with("/Game/"))
                        .collect::<Vec<_>>();
                    let resolved = required.iter().all(|path| {
                        e.ledger.iter().any(|v| {
                            v.source == f.source && &v.package == *path && v.class == "StaticMesh"
                        })
                    });
                    resolved.then_some((f.metadata.components, required.len()))
                } else {
                    None
                },
                generated: tag("GeneratedClass"),
                slots: f.metadata.geometry().slots,
                skeleton: if matches!(f.class.as_str(), "SkeletalMesh" | "AnimSequence") {
                    let linked = e
                        .ledger
                        .iter()
                        .filter(|v| {
                            v.source == f.source
                                && v.class == "Skeleton"
                                && f.hard.contains(&v.package)
                        })
                        .collect::<Vec<_>>();
                    let [skeleton] = linked.as_slice() else {
                        return Err(Error::Blocked);
                    };
                    Some(object_path(&skeleton.package)?)
                } else {
                    None
                },
            };
            if let Some(known) = objects.insert(f.package.clone(), row)
                && known.kind != f.class
            {
                return Err(Error::RevisionConflict);
            }
            let reuse = plan.reused().contains(&f.package);
            if !reuse && !plan.additions().contains_key(&f.package) {
                return Err(Error::Blocked);
            }
            for (ext, part) in &f.source_files {
                let spec = FileSpec {
                    source: source.clone(),
                    key: f.key.clone(),
                    evidence: f.asset.evidence.clone(),
                    package: f.package.clone(),
                    extension: ext.clone(),
                    part: part.clone(),
                    reuse,
                    entry: entries.contains(&f.package),
                };
                let name = spec.relative()?;
                if let Some(old) = mapping.insert(name, spec)
                    && old.part != *part
                {
                    return Err(Error::Blocked);
                }
            }
        }
        let mut files = mapping.into_values().collect::<Vec<_>>();
        files.sort_by_key(|f| (f.entry, f.extension == "uasset"));
        if files.iter().filter(|f| !f.reuse).count() != plan.files() || objects.is_empty() {
            return Err(Error::Blocked);
        }
        Ok(Self {
            files,
            objects,
            entries,
        })
    }
}
pub trait Rehearsal: Send + Sync {
    fn supported(&self) -> bool;
    fn bind(&self, host: &Project, m: &Materials) -> Result<Digest>;
    fn stage(&self, host: &Project, material: &Materials) -> Result<Digest>;
    fn measure(&self, host: &Project, material: &Materials) -> Result<Digest>;
}
struct Pending {
    seal: Digest,
    host: Project,
    files: Digest,
    material: Materials,
    issued: u64,
}
#[derive(Clone)]
pub struct Observed {
    pub proof: Digest,
    pub count: usize,
    pub slots: usize,
    pub meshes: usize,
    pub object_case_changes: usize,
    pub blueprints: usize,
    pub components: usize,
    pub mesh_components: usize,
    pub bound_meshes: usize,
    pub graph_templates: usize,
    pub script_functions: usize,
    pub compile_warnings: usize,
    pub dynamic_entries: usize,
    pub skeleton_links: usize,
}
pub struct Checks {
    pub(crate) work: Arc<crate::work::BulkWork>,
    pub target: Arc<Targets>,
    port: Arc<dyn Rehearsal>,
    observer: Arc<Observer>,
    hash: Fingerprint,
    clock: fn() -> u64,
    waiting: Mutex<BTreeMap<String, Pending>>,
    measured: Mutex<BTreeMap<Digest, (u64, Observed)>>,
}

fn object_path(name: &str) -> Result<String> {
    Ok(format!(
        "{name}.{}",
        name.rsplit('/').next().ok_or(Error::Blocked)?
    ))
}
pub fn compare(
    material: &Materials,
    observation: &Observation,
    hash: Fingerprint,
) -> Result<Observed> {
    if !observation.context.dirty.is_empty() || observation.rows.len() != material.objects.len() {
        return Err(Error::Blocked);
    }
    let mut evidence = Vec::new();
    let mut result = Observed {
        proof: [0; 32],
        count: 0,
        slots: 0,
        meshes: 0,
        object_case_changes: 0,
        blueprints: 0,
        components: 0,
        mesh_components: 0,
        bound_meshes: 0,
        graph_templates: 0,
        script_functions: 0,
        compile_warnings: 0,
        dynamic_entries: 0,
        skeleton_links: 0,
    };
    for ((name, want), row) in material.objects.iter().zip(&observation.rows) {
        // Files, mount, inventory and package order have already matched byte for byte.
        // FName may preserve an earlier ASCII spelling of the same object. Never apply this
        // comparison to filesystem names or to two distinct package entries.
        let expected = object_path(name)?;
        let observed = row.name.as_ref().ok_or(Error::RevisionConflict)?;
        if &row.package != name
            || !observed.eq_ignore_ascii_case(&expected)
            || row.class.as_ref() != Some(&want.kind)
        {
            return Err(Error::RevisionConflict);
        }
        if *observed != expected {
            result.object_case_changes += 1;
        }
        evidence.extend(hash(observed.as_bytes())?);
        if matches!(want.kind.as_str(), "SkeletalMesh" | "AnimSequence") {
            let actual = row.skeleton.as_ref().ok_or(Error::Blocked)?;
            if !actual.eq_ignore_ascii_case(want.skeleton.as_deref().ok_or(Error::Blocked)?) {
                return Err(Error::RevisionConflict);
            }
            evidence.extend(hash(actual.as_bytes())?);
            result.skeleton_links += 1;
        } else if row.skeleton.is_some() {
            return Err(Error::Blocked);
        }
        if want.kind == "StaticMesh" {
            let n = row.slots.ok_or(Error::Blocked)?;
            if want.slots.is_some_and(|v| v as usize != n) {
                return Err(Error::Blocked);
            }
            result.meshes += 1;
            result.slots = result.slots.checked_add(n).ok_or(Error::Blocked)?;
        }
        if want.kind == "Blueprint" {
            if !row.default_object
                || row.parent.is_none()
                || row.parent != want.parent
                || row.generated.is_none()
                || row.generated != want.generated
            {
                return Err(Error::Blocked);
            }
            let actor = row.actor.as_ref().ok_or(Error::Blocked)?;
            if !matches!(
                actor.native_parent.as_str(),
                "/Script/Engine.Actor" | "/Script/Engine.StaticMeshActor"
            ) || want.native_parent.as_ref() != Some(&actor.native_parent)
                || actor.mesh_components > actor.components
                || actor.bound_meshes > actor.mesh_components
                || actor.graph_templates > actor.components
                || actor.components > 100_000
                || actor.script_functions > 100_000
            {
                return Err(Error::Blocked);
            }
            if material.entries.contains(name) && actor.bound_meshes < 2 {
                // A script-driven composition requires independent structural evidence.
                // It never counts as a composition with two bound defaults.
                let (declared, resolved) = want.graph_support.ok_or(Error::Blocked)?;
                if declared < 2
                    || actor.mesh_components < (declared as usize)
                    || actor.bound_meshes == 0
                    || actor.script_functions == 0
                    || actor.graph_templates == 0
                    || resolved < 2
                {
                    return Err(Error::Blocked);
                }
                result.dynamic_entries += 1;
                evidence.extend(declared.to_le_bytes());
                evidence.extend((resolved as u64).to_le_bytes());
            }
            result.blueprints += 1;
            result.components += actor.components;
            result.mesh_components += actor.mesh_components;
            result.bound_meshes += actor.bound_meshes;
            result.graph_templates += actor.graph_templates;
            result.script_functions += actor.script_functions;
            result.compile_warnings += usize::from(actor.compile_warning);
            evidence.extend(hash(actor.native_parent.as_bytes())?);
            evidence.push(u8::from(actor.compile_warning));
            for n in [
                actor.components,
                actor.mesh_components,
                actor.bound_meshes,
                actor.graph_templates,
                actor.script_functions,
            ] {
                evidence.extend((n as u64).to_le_bytes());
            }
        } else if row.actor.is_some()
            || row.default_object
            || row.parent.is_some()
            || row.generated.is_some()
        {
            return Err(Error::Blocked);
        }
        result.count += 1;
        for field in [
            name.as_str(),
            &want.kind,
            row.parent.as_deref().unwrap_or(""),
            row.generated.as_deref().unwrap_or(""),
        ] {
            evidence.extend(hash(field.as_bytes())?);
        }
        evidence.extend((row.slots.unwrap_or_default() as u64).to_le_bytes());
    }
    evidence.extend(hash(observation.nonce.as_bytes())?);
    evidence.extend(observation.context.editor.started.to_le_bytes());
    result.proof = hash(&evidence)?;
    Ok(result)
}
impl Checks {
    pub fn new(
        work: Arc<crate::work::BulkWork>,
        target: Arc<Targets>,
        port: Arc<dyn Rehearsal>,
        observer: Arc<Observer>,
        hash: Fingerprint,
        clock: fn() -> u64,
    ) -> Self {
        Self {
            work,
            target,
            port,
            observer,
            hash,
            clock,
            waiting: Mutex::new(BTreeMap::new()),
            measured: Mutex::new(BTreeMap::new()),
        }
    }
    pub fn bind(&self, d: &Draft) -> Result<Digest> {
        self.port.bind(&d.target, &Materials::of(d)?)
    }
    pub fn supported(&self) -> bool {
        self.port.supported()
    }
    pub fn prepare(&self, d: &Draft, operation: &str, confirmed: bool) -> Result<Project> {
        let _lease = self.work.try_begin()?;
        if !self.supported() {
            return Err(Error::ProviderUnavailable);
        }
        if !confirmed || !d.issues.is_empty() {
            return Err(Error::CapabilityDenied);
        }
        let material = Materials::of(d)?;
        let mut pending = self.waiting.try_lock().map_err(|_| Error::Busy)?;
        let issued = (self.clock)();
        pending.retain(|_, r| issued >= r.issued && issued - r.issued < 900);
        if pending.len() >= 8 {
            return Err(Error::Busy);
        }
        let host = self.target.rehearsal(operation)?;
        if host.identity == d.target.identity {
            return Err(Error::Blocked);
        }
        if let Some(old) = pending.get(&host.id) {
            return if old.seal == d.seal && old.host.identity == host.identity {
                Ok(host)
            } else {
                Err(Error::OperationMismatch)
            };
        }
        let files = self.port.stage(&host, &material)?;
        pending.insert(
            host.id.clone(),
            Pending {
                seal: d.seal,
                host: host.clone(),
                files,
                material,
                issued,
            },
        );
        Ok(host)
    }
    pub fn verify(&self, host: &str, handle: &str, seal: Digest) -> Result<Observed> {
        let mut pending = self.waiting.try_lock().map_err(|_| Error::Busy)?;
        let probe = pending.get(host).ok_or(Error::CapabilityDenied)?;
        let now = (self.clock)();
        if now < probe.issued
            || now - probe.issued >= 900
            || probe.seal != seal
            || self.target.running(host)?.identity != probe.host.identity
            || self.port.measure(&probe.host, &probe.material)? != probe.files
        {
            return Err(Error::RevisionConflict);
        }
        let packages = probe.material.objects.keys().cloned().collect::<Vec<_>>();
        let observed = self
            .observer
            .request(host, handle, Verb::Verify, &packages)?;
        let mut actual = compare(&probe.material, &observed, self.hash)?;
        if self.port.measure(&probe.host, &probe.material)? != probe.files {
            return Err(Error::RevisionConflict);
        }
        let checked = (self.clock)();
        if checked < now || checked - probe.issued >= 900 {
            return Err(Error::CapabilityDenied);
        }
        actual.proof = (self.hash)(&[seal, actual.proof, probe.files].concat())?;
        let mut measured = self.measured.lock().map_err(|_| Error::Busy)?;
        measured.retain(|_, (since, _)| checked >= *since && checked - *since < 900);
        measured.insert(seal, (checked, actual.clone()));
        pending.remove(host);
        Ok(actual)
    }
    pub fn receipt(&self, seal: &Digest) -> Result<Option<Observed>> {
        let now = (self.clock)();
        Ok(self
            .measured
            .lock()
            .map_err(|_| Error::Busy)?
            .get(seal)
            .filter(|(time, _)| now >= *time && now - *time < 900)
            .map(|(_, v)| v.clone()))
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::observer::Object;
    use shijing_domain::bridge::{Context, Editor};

    fn sign(_: &[u8]) -> Result<Digest> {
        Ok([42; 32])
    }
    #[test]
    fn observation_requires_exact_parent_and_default_object() {
        let path = "/Game/Actor".to_owned();
        let root = "/Script/Engine.Actor".to_owned();
        let class = "/Game/Actor.Actor_C".to_owned();
        let expected = Expected {
            kind: "Blueprint".into(),
            native_parent: Some(root.clone()),
            graph_support: None,
            skeleton: None,
            parent: Some(root.clone()),
            generated: Some(class.clone()),
            slots: None,
        };
        let material = Materials {
            files: vec![],
            entries: vec![path.clone()],
            objects: [(path.clone(), expected)].into(),
        };
        let editor = Editor {
            pid: 42,
            started: 123,
            descriptor: "D:/QA/Host.uproject".into(),
            project_identity: "host".into(),
            session: "lease".into(),
            instance: "pair".into(),
            major: 1,
        };
        let mut observation = Observation {
            context: Context {
                editor,
                connected: true,
                dirty: Default::default(),
                loaded: Default::default(),
            },
            nonce: "one".into(),
            selected: vec![],
            rows: vec![Object {
                package: path.clone(),
                name: Some("/Game/Actor.Actor".into()),
                class: Some("Blueprint".into()),
                slots: None,
                parent: Some(root.clone()),
                generated: Some(class),
                default_object: true,
                actor: None,
                skeleton: None,
            }],
        };
        assert!(
            compare(&material, &observation, sign).is_err(),
            "missing live native class and script evidence"
        );
        let mut evidence = crate::observer::ActorFacts {
            native_parent: "/Script/Engine.StaticMeshActor".into(),
            compile_warning: false,
            components: 3,
            mesh_components: 2,
            bound_meshes: 2,
            graph_templates: 1,
            script_functions: 1,
        };
        observation.rows[0].actor = Some(evidence.clone());
        assert!(
            compare(&material, &observation, sign).is_err(),
            "native class mismatch"
        );
        evidence.native_parent = root.clone();
        for bad in [1, 4] {
            evidence.mesh_components = bad;
            observation.rows[0].actor = Some(evidence.clone());
            assert!(
                compare(&material, &observation, sign).is_err(),
                "invalid composition"
            );
        }
        evidence.mesh_components = 2;
        evidence.bound_meshes = 1;
        observation.rows[0].actor = Some(evidence.clone());
        assert!(
            compare(&material, &observation, sign).is_err(),
            "not enough bound geometry"
        );
        let mut scripted = material.clone();
        scripted.objects.get_mut(&path).unwrap().graph_support = Some((2, 2));
        assert_eq!(
            compare(&scripted, &observation, sign)
                .unwrap()
                .dynamic_entries,
            1
        );
        for invalid in [(1, 2), (3, 2), (2, 1)] {
            scripted.objects.get_mut(&path).unwrap().graph_support = Some(invalid);
            assert!(compare(&scripted, &observation, sign).is_err());
        }
        scripted.objects.get_mut(&path).unwrap().graph_support = Some((2, 2));
        for (bound, templates, functions) in [(0, 1, 1), (1, 0, 1), (1, 1, 0)] {
            let mut bad = evidence.clone();
            bad.bound_meshes = bound;
            bad.graph_templates = templates;
            bad.script_functions = functions;
            observation.rows[0].actor = Some(bad);
            assert!(compare(&scripted, &observation, sign).is_err());
        }
        evidence.bound_meshes = 2;
        evidence.compile_warning = true;
        observation.rows[0].actor = Some(evidence);
        let live = compare(&material, &observation, sign).unwrap();
        assert_eq!(
            (
                live.components,
                live.mesh_components,
                live.compile_warnings,
                live.script_functions
            ),
            (3, 2, 1, 1)
        );
        assert_eq!(
            compare(&material, &observation, sign).unwrap().blueprints,
            1
        );
        observation.rows[0].name = Some("/Game/actor.ACTOR".into());
        assert_eq!(
            compare(&material, &observation, sign)
                .unwrap()
                .object_case_changes,
            1
        );
        observation.rows[0].name = Some("/Game/Other.Actor".into());
        assert!(compare(&material, &observation, sign).is_err());
        observation.rows[0].name = Some("/Game/Actor.Actor".into());
        observation.rows[0].parent = Some("/Script/Engine.Pawn".into());
        assert!(compare(&material, &observation, sign).is_err());
        observation.rows[0].parent = Some(root);
        observation.rows[0].default_object = false;
        assert!(compare(&material, &observation, sign).is_err());
        observation.rows[0].default_object = true;
        observation.context.dirty.insert(path.clone());
        assert!(compare(&material, &observation, sign).is_err());
        observation.context.dirty.clear();
        let mut skin = material.clone();
        let want = skin.objects.get_mut(&path).unwrap();
        want.kind = "SkeletalMesh".into();
        want.parent = None;
        want.generated = None;
        want.native_parent = None;
        want.skeleton = Some("/Game/Body/Sk.Sk".into());
        let row = &mut observation.rows[0];
        row.actor = None;
        row.default_object = false;
        row.generated = None;
        row.parent = None;
        row.class = Some("SkeletalMesh".into());
        assert!(compare(&skin, &observation, sign).is_err());
        observation.rows[0].skeleton = Some("/Game/Other/Sk.Sk".into());
        assert_eq!(
            compare(&skin, &observation, sign).err(),
            Some(Error::RevisionConflict)
        );
        observation.rows[0].skeleton = Some("/Game/Body/Sk.Sk".into());
        assert_eq!(
            compare(&skin, &observation, sign).unwrap().skeleton_links,
            1
        );
        observation.context.dirty.insert(path);
        assert!(compare(&skin, &observation, sign).is_err());
    }
}

// Selection is reported by a different editor subsystem from object loading. Compare it
// separately, including cardinality, sub-object suffixes and any extra selected asset.
pub fn selected_paths(packages: &[String], selected: &[String]) -> Result<()> {
    use std::collections::BTreeSet;
    if packages.is_empty() || packages.len() != selected.len() {
        return Err(Error::RevisionConflict);
    }
    let expected = packages
        .iter()
        .map(|n| object_path(n).map(|p| p.to_ascii_lowercase()))
        .collect::<Result<BTreeSet<_>>>()?;
    let actual = selected
        .iter()
        .map(|p| p.to_ascii_lowercase())
        .collect::<BTreeSet<_>>();
    if expected.len() != packages.len() || actual != expected {
        return Err(Error::RevisionConflict);
    }
    Ok(())
}
#[cfg(test)]
mod selection_tests {
    use super::*;
    #[test]
    fn exact_full_browser_selection_is_mandatory() {
        let input = ["/Game/One/Box".into(), "/Game/Two/Box".into()];
        let good = ["/Game/Two/Box.Box".into(), "/game/one/box.BOX".into()];
        assert!(selected_paths(&input, &good).is_ok());
        for bad in [
            "/Game/Three/Box.Box",
            "/Game/Two/Box.Box",
            "/Game/One/Box",
            "/Game/One/Box.Box:Part",
            "/Game/One/Box_Box.Box",
        ] {
            assert!(selected_paths(&input, &[good[0].clone(), bad.into()]).is_err());
        }
        assert!(selected_paths(&input, &good[..1]).is_err());
        assert!(selected_paths(&input[..1], &good).is_err());
        assert!(selected_paths(&[], &[]).is_err());
    }
}

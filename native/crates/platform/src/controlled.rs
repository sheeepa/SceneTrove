//! Only compiled for the opt-in controlled review. No source cleanup, shell command, UE launch or arbitrary destination.
use crate::{digest, open, pin, win, win_receipt as seal};
use serde::{Deserialize, Serialize, de::DeserializeOwned};
use shijing_application::{
    delivery::Summary,
    media::Package as ReadPackage,
    packages::Parser,
    publish::{Publisher, Run, State},
};
use shijing_domain::{
    AssetId, Error, Result, Revision, SourceId,
    catalog::Asset,
    inspection::{describe, game_path},
    transfer::{CheckedPlan, Class, Input, Part, Parts, SourceGraph, Target},
};
use std::{
    collections::BTreeMap,
    fs::{self, File, OpenOptions},
    io::{self, Read, Write},
    os::windows::fs::{MetadataExt, OpenOptionsExt},
    path::{Path, PathBuf},
};
use windows::Win32::Storage::FileSystem::{
    DELETE, FILE_FLAG_OPEN_REPARSE_POINT, FILE_GENERIC_READ, FILE_SHARE_READ,
};

type Hash = [u8; 32];
fn refuse<T>(_: T) -> Error {
    Error::Blocked
}
fn require(ok: bool) -> Result<()> {
    ok.then_some(()).ok_or(Error::Blocked)
}
fn hex(h: &[u8]) -> String {
    h.iter().map(|v| format!("{v:02x}")).collect()
}
fn exists(path: &Path) -> Result<bool> {
    match fs::symlink_metadata(path) {
        Ok(_) => Ok(true),
        Err(e) if e.kind() == io::ErrorKind::NotFound => Ok(false),
        _ => Err(Error::Blocked),
    }
}
fn create(path: &Path) -> Result<File> {
    let _parent = pin(path.parent().ok_or(Error::Blocked)?)?;
    OpenOptions::new()
        .write(true)
        .share_mode(0)
        .create_new(true)
        .open(path)
        .map_err(refuse)
}
fn durable(path: &Path, bytes: &[u8]) -> Result<()> {
    let mut file = create(path)?;
    file.write_all(bytes)
        .and_then(|_| file.sync_all())
        .map_err(refuse)
}
fn load(path: &Path, limit: u64) -> Result<Vec<u8>> {
    let _held = pin(path.parent().ok_or(Error::Blocked)?)?;
    let mut file = open(path, false)?;
    win::plain_stream(&file, false)?;
    let size = file.metadata().map_err(refuse)?.len();
    require(size > 0 && size <= limit)?;
    let mut data = vec![0; size as usize];
    file.read_exact(&mut data).map_err(refuse)?;
    Ok(data)
}
fn json<T: DeserializeOwned>(bytes: &[u8]) -> Result<T> {
    serde_json::from_slice(bytes).map_err(refuse)
}
#[derive(Serialize, Deserialize, Clone, Debug, PartialEq, Eq)]
struct Stamp {
    id: Vec<u8>,
    size: u64,
    mtime: u64,
    sha: Hash,
}
type Table = BTreeMap<String, Stamp>;
fn stamp(file: &mut File, dir: bool) -> Result<Stamp> {
    let info = file.metadata().map_err(refuse)?;
    require(
        info.is_dir() == dir && !info.permissions().readonly() && info.len() <= 16 * 1024 * 1024,
    )?;
    win::plain_stream(file, dir)?;
    Ok(Stamp {
        id: win::identity(file)?,
        size: if dir { 0 } else { info.len() },
        mtime: if dir { 0 } else { info.last_write_time() },
        sha: if dir {
            [0; 32]
        } else {
            win::hash_file(file, info.len())?
        },
    })
}
fn fact(p: &Path, dir: bool) -> Result<Stamp> {
    stamp(&mut open(p, dir)?, dir)
}
fn snapshot(path: &Path) -> Result<Table> {
    fn collect(p: &Path, key: &str, t: &mut Table, depth: u8) -> Result<()> {
        require(depth < 32 && t.len() < 256)?;
        let mut current = open(p, true)?;
        t.insert(key.to_owned(), stamp(&mut current, true)?);
        for item in fs::read_dir(p).map_err(refuse)? {
            require(t.len() < 256)?;
            let item = item.map_err(refuse)?;
            let name = item.file_name().into_string().map_err(refuse)?;
            let next = if key.is_empty() {
                name
            } else {
                format!("{key}/{name}")
            };
            if item.file_type().map_err(refuse)?.is_dir() {
                collect(&item.path(), &next, t, depth + 1)?;
            } else {
                t.insert(next, fact(&item.path(), false)?);
            }
        }
        Ok(())
    }
    let mut t = Table::new();
    collect(path, "", &mut t, 0)?;
    Ok(t)
}
fn relocate(from: &Path, to: &Path, expected: &Stamp) -> Result<()> {
    let _src = pin(from.parent().ok_or(Error::Blocked)?)?;
    let _dest = pin(to.parent().ok_or(Error::Blocked)?)?;
    require(!exists(to)?)?;
    let mut f = OpenOptions::new()
        .access_mode(FILE_GENERIC_READ.0 | DELETE.0)
        .share_mode(FILE_SHARE_READ.0)
        .custom_flags(FILE_FLAG_OPEN_REPARSE_POINT.0)
        .open(from)
        .map_err(refuse)?;
    require(stamp(&mut f, false)? == *expected && !exists(to)?)?;
    seal::rename(&f, to)?;
    drop(f);
    require(!exists(from)? && fact(to, false)? == *expected)
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Member {
    package: String,
    asset: String,
    engine: String,
    hash: Hash,
    size: u64,
    reused: bool,
}
impl Member {
    fn key(&self) -> String {
        format!("{}.uasset", &self.package[6..])
    }
    fn slot(&self) -> String {
        format!("Content/{}", self.key())
    }
}
#[derive(Deserialize)]
struct Scope {
    case: String,
    identity: String,
    content: String,
    descriptor: String,
    witness: String,
}
#[derive(Deserialize)]
struct Plan {
    schema: u32,
    job: String,
    roles: Vec<Member>,
    scenarios: Vec<Scope>,
    nonce: String,
}
#[derive(Deserialize)]
struct Validation {
    plan: String,
    seen: String,
    manifest: String,
    version: String,
    session: String,
    test: String,
}
#[derive(Serialize, Deserialize, Clone, PartialEq, Eq)]
struct Initial {
    source: Table,
    project: Table,
    stage: Stamp,
    kept: Stamp,
    root: Stamp,
    history: Stamp,
    proof: Hash,
}
#[derive(Serialize, Deserialize)]
struct Envelope {
    msg: Vec<u8>,
    mac: Hash,
}
struct Bytes(Vec<u8>);
impl ReadPackage for Bytes {
    fn size(&self) -> u64 {
        self.0.len() as u64
    }
    fn read(&mut self, offset: u64, length: usize) -> Result<Vec<u8>> {
        let start = usize::try_from(offset).map_err(refuse)?;
        Ok(self
            .0
            .get(start..start.checked_add(length).ok_or(Error::InvalidInput)?)
            .ok_or(Error::InvalidInput)?
            .to_vec())
    }
}

pub struct Workspace {
    root: PathBuf,
    source: PathBuf,
    project: PathBuf,
    plan: Plan,
    input: Input,
    baseline: Initial,
    registered: Hash,
    evidence: Hash,
    run: String,
    key: Vec<u8>,
    _guard: Vec<File>,
    _exclusive: File,
}
impl Workspace {
    /// Configuration is supplied by the independent host. No caller-specified destination or list.
    pub fn open(
        root: &Path,
        expected: Hash,
        parser: &dyn Parser,
        initialize: bool,
    ) -> Result<Self> {
        let job = root.parent().ok_or(Error::Blocked)?;
        let name = job
            .file_name()
            .and_then(|v| v.to_str())
            .ok_or(Error::Blocked)?;
        require(
            job.parent()
                .and_then(Path::file_name)
                .is_some_and(|n| n == "jobs")
                && name
                    .strip_prefix("NativeDelivery-")
                    .is_some_and(|n| n.len() == 10 && n.bytes().all(|b| b.is_ascii_hexdigit())),
        )?;
        let case = root
            .file_name()
            .and_then(|s| s.to_str())
            .ok_or(Error::Blocked)?;
        require(!case.is_empty() && case.bytes().all(|c| c.is_ascii_lowercase() || c == b'-'))?;
        win::local_volume(root)?;
        let mut held = pin(root)?;
        let source = job.join("source");
        let project = root.join("Project");
        let history = root.join("history");
        for p in [
            &source,
            &project,
            &project.join("Content"),
            &history,
            &root.join("stage"),
            &root.join("kept"),
        ] {
            held.push(open(p, true)?);
        }
        let exclusive = OpenOptions::new()
            .read(true)
            .share_mode(0)
            .custom_flags(FILE_FLAG_OPEN_REPARSE_POINT.0)
            .open(project.join("Review.uproject"))
            .map_err(refuse)?;
        let identity = win::identity(&exclusive)?;
        drop(exclusive);
        let bytes = load(&job.join("verified.json"), 65536)?;
        require(digest(&bytes)? == expected)?;
        let validated: Validation = json(&bytes)?;
        for marker in [
            &validated.seen,
            &validated.manifest,
            &validated.session,
            &validated.test,
        ] {
            require(
                marker.len() == 64
                    && marker.bytes().all(|b| b.is_ascii_hexdigit())
                    && marker != "0".repeat(64).as_str(),
            )?;
        }
        let raw = load(&job.join("plan.json"), 1024 * 1024)?;
        let registered = digest(&raw)?;
        require(hex(&registered) == validated.plan && validated.version == "5.9")?;
        let plan: Plan = json(&raw)?;
        require(
            plan.schema == 1
                && plan.job == name
                && plan.nonce.len() == 32
                && !plan.roles.is_empty()
                && plan.roles.len() <= 32,
        )?;
        let scoped = plan
            .scenarios
            .iter()
            .filter(|s| s.case == case)
            .collect::<Vec<_>>();
        let [scope] = scoped.as_slice() else {
            return Err(Error::Blocked);
        };
        let dir_id = |p: &Path| -> Result<String> {
            let id = win::identity(&open(p, true)?)?;
            Ok(u128::from_le_bytes(id[8..24].try_into().map_err(refuse)?).to_string())
        };
        require(
            dir_id(&project)? == scope.identity
                && dir_id(&project.join("Content"))? == scope.content,
        )?;
        let desc = load(&project.join("Review.uproject"), 65536)?;
        require(
            hex(&digest(&desc)?) == scope.descriptor
                && desc == br#"{"FileVersion":3,"EngineAssociation":"5.9","Plugins":[]}"#
                && hex(&fact(&project.join("witness.bin"), false)?.sha) == scope.witness,
        )?;
        let lock = history.join("exclusive");
        if initialize {
            require(fs::read_dir(&history).map_err(refuse)?.next().is_none())?;
            durable(&lock, b"single-session")?;
        }
        let exclusive = OpenOptions::new()
            .read(true)
            .share_mode(0)
            .custom_flags(FILE_FLAG_OPEN_REPARSE_POINT.0)
            .open(&lock)
            .map_err(refuse)?;
        win::identity(&exclusive)?;
        win::plain_stream(&exclusive, false)?;
        let mut input = Input {
            scene: plan.nonce.clone(),
            revision: 1,
            sources: vec![],
            target: Target {
                identity: hex(&identity),
                descriptor: digest(&desc)?,
                engine: (5, 9),
                content_id: scope.content.clone(),
                closed: true,
                existing: BTreeMap::new(),
            },
        };
        let mut named = std::collections::HashSet::new();
        for m in &plan.roles {
            require(game_path(&m.package) && named.insert(m.package.to_lowercase()))?;
            let path = source.join(m.key());
            let bytes = load(&path, 8 * 1024 * 1024)?;
            require(
                m.asset.len() == 64 && m.hash == digest(&bytes)? && bytes.len() as u64 == m.size,
            )?;
            let a = Asset {
                id: AssetId(m.asset.clone()),
                source: SourceId(plan.job.clone()),
                key: m.key(),
                name: m.package.rsplit('/').next().unwrap_or_default().into(),
                kind: String::new(),
                form: String::new(),
                components: None,
                height_mm: None,
                evidence: m.hash.into(),
                rev: Revision(1),
                variant: None,
            };
            let mut meta = parser.parse(&a, &mut Bytes(bytes));
            meta.resolve(&m.key(), "Content", "content");
            require(
                meta.exported == "Texture2D"
                    && meta.engine == m.engine
                    && meta.candidate == m.package
                    && meta.status == "matched",
            )?;
            let parts = Parts::from([(
                "uasset".into(),
                Part {
                    bytes: m.size,
                    digest: m.hash,
                },
            )]);
            let package = describe(&meta, parts.clone());
            require(package.edges.is_empty() && package.class == Class::Texture && !meta.scripts)?;
            input.sources.push(SourceGraph {
                asset: a.id,
                identity: hex(&m.hash),
                revision: 1,
                entry: m.package.clone(),
                packages: BTreeMap::from([(m.package.clone(), package)]),
            });
            if m.reused {
                require(fact(&project.join(m.slot()), false)?.sha == m.hash)?;
                input.target.existing.insert(m.package.clone(), parts);
            } else if initialize {
                require(!exists(&project.join(m.slot()))?)?;
            }
        }
        let key_path = history.join("local.proof");
        if initialize {
            let secret = seal::protect(seal::random()?.to_vec(), true)?;
            durable(&key_path, &secret)?;
        }
        let key = seal::protect(load(&key_path, 4096)?, false)?;
        let run = hex(&digest(&[expected.as_slice(), case.as_bytes()].concat())?);
        let root = root.to_path_buf();
        let baseline = Initial {
            root: fact(&root, true)?,
            stage: fact(&root.join("stage"), true)?,
            kept: fact(&root.join("kept"), true)?,
            history: fact(&history, true)?,
            source: snapshot(&source)?,
            project: snapshot(&project)?,
            proof: expected,
        };
        let mut this = Self {
            root,
            source,
            project,
            plan,
            input,
            registered,
            evidence: expected,
            run,
            key,
            baseline,
            _guard: held,
            _exclusive: exclusive,
        };
        if initialize {
            require(
                this.clean_areas()?
                    && this
                        .baseline
                        .project
                        .values()
                        .filter(|v| v.sha != [0; 32])
                        .count()
                        == 2 + this.input.target.existing.len(),
            )?;
            this.save("binding", &this.baseline)?;
        }
        this.baseline = this.read("binding")?;
        this.protected()?;
        Ok(this)
    }

    pub fn summary(&self) -> Summary {
        Summary {
            target: format!(
                "{}    ·    UE 5.9    ·    Content 身份 {}",
                self.project.join("Review.uproject").display(),
                self.input.target.content_id
            ),
            names: self
                .plan
                .roles
                .iter()
                .map(|r| {
                    format!(
                        "{}    {}",
                        if r.reused { "复用" } else { "新增" },
                        r.package
                    )
                })
                .collect(),
            bytes: self.added().map(|r| r.size).sum(),
            retained: self.input.target.existing.len(),
            added: self.added().count(),
        }
    }
    fn record(&self, name: &str) -> PathBuf {
        self.root.join("history").join(format!("{name}.json"))
    }
    fn save<T: Serialize>(&self, name: &str, value: &T) -> Result<()> {
        let msg = serde_json::to_vec(&(self.run.as_str(), name, value)).map_err(refuse)?;
        let mac = seal::mac(&self.key, &msg)?;
        durable(
            &self.record(name),
            &serde_json::to_vec(&Envelope { msg, mac }).map_err(refuse)?,
        )
    }
    fn read<T: DeserializeOwned>(&self, name: &str) -> Result<T> {
        let e: Envelope = json(&load(&self.record(name), 4 * 1024 * 1024)?)?;
        let expected = seal::mac(&self.key, &e.msg)?;
        require(
            e.mac
                .iter()
                .zip(expected)
                .fold(0u8, |all, (a, b)| all | (a ^ b))
                == 0,
        )?;
        let (job, phase, result): (String, String, T) = json(&e.msg)?;
        require(job == self.run && phase == name)?;
        Ok(result)
    }
    fn added(&self) -> impl Iterator<Item = &Member> {
        self.plan.roles.iter().filter(|m| !m.reused)
    }
    fn at(&self, i: usize) -> Result<&Member> {
        self.added().nth(i).ok_or(Error::Blocked)
    }
    fn area(&self, kind: &str, i: usize) -> PathBuf {
        self.root.join(kind).join(format!("{i}.copy"))
    }
    fn clean_areas(&self) -> Result<bool> {
        Ok(snapshot(&self.root.join("kept"))?.len() == 1
            && snapshot(&self.root.join("stage"))?.len() == 1)
    }
    fn verify(&self, run: &Run) -> Result<()> {
        require(self.run == run.id && run.id == run.op && run.hash == self.job()?.1)
    }
    fn static_inputs(&self) -> Result<()> {
        let base = self.root.parent().ok_or(Error::Blocked)?;
        require(
            digest(&load(&base.join("verified.json"), 65536)?)? == self.evidence
                && digest(&load(&base.join("plan.json"), 1024 * 1024)?)? == self.registered
                && self.read::<Initial>("binding")? == self.baseline
                && self.baseline.proof == self.evidence
                && fact(&self.root, true)? == self.baseline.root
                && fact(&self.root.join("stage"), true)? == self.baseline.stage
                && fact(&self.root.join("kept"), true)? == self.baseline.kept
                && fact(&self.root.join("history"), true)? == self.baseline.history
                && seal::protect(load(&self.root.join("history/local.proof"), 4096)?, false)?
                    == self.key
                && snapshot(&self.source)? == self.baseline.source,
        )
    }
    fn protected(&self) -> Result<Table> {
        self.static_inputs()?;
        let mut tree = snapshot(&self.project)?;
        let mut additions = Table::new();
        for input in self.added() {
            let key = input.slot();
            if let Some(value) = tree.remove(&key) {
                additions.insert(key, value);
            }
        }
        require(tree == self.baseline.project)?;
        Ok(additions)
    }
    fn inventory(&self) -> Result<(usize, usize, usize)> {
        let add = self.protected()?;
        let mut staged = snapshot(&self.root.join("stage"))?;
        let mut kept = snapshot(&self.root.join("kept"))?;
        let prepared: Vec<Stamp> = self.read("prepared")?;
        require(prepared.len() == self.added().count())?;
        let mut counts = [0usize; 3];
        let mut previous = 0;
        for (i, m) in self.added().enumerate() {
            let name = format!("{i}.copy");
            let mut found = None;
            for (n, value) in [
                kept.remove(&name),
                add.get(&m.slot()).cloned(),
                staged.remove(&name),
            ]
            .into_iter()
            .enumerate()
            {
                if let Some(v) = value {
                    require(
                        found.is_none() && v == prepared[i] && v.sha == m.hash && v.size == m.size,
                    )?;
                    found = Some(n);
                }
            }
            let pos = found.ok_or(Error::Blocked)?;
            require(pos >= previous)?;
            counts[pos] += 1;
            previous = pos;
        }
        require(staged.len() == 1 && kept.len() == 1)?;
        Ok((counts[0], counts[1], counts[2]))
    }
    fn started(&self) -> Result<bool> {
        if !exists(&self.record("started"))? {
            return Ok(false);
        }
        require(self.read::<Hash>("started")? == self.evidence)?;
        Ok(true)
    }
    fn checkpoint(&self, label: &str) -> Result<bool> {
        if !exists(&self.record(label))? {
            return Ok(false);
        }
        require(self.read::<Hash>(label)? == self.job()?.1)?;
        Ok(true)
    }
    fn pass(&self) -> Result<usize> {
        for n in 0..100 {
            if !self.checkpoint(&format!("repaired-{n}"))? {
                return Ok(n);
            }
            require(
                self.checkpoint(&format!("undo-{n}"))?
                    && self.checkpoint(&format!("repair-{n}"))?,
            )?;
        }
        Err(Error::Blocked)
    }
    fn outcome(&self) -> Result<State> {
        let n = self.added().count();
        if !self.started()? {
            require(
                self.protected()?.is_empty()
                    && self.clean_areas()?
                    && !exists(&self.record("prepared"))?,
            )?;
            return Ok(State::Accepted);
        }
        if !exists(&self.record("prepared"))? {
            require(self.protected()?.is_empty() && !exists(&self.record("complete"))?)?;
            return Ok(State::Staging);
        }
        let (kept, added, staged) = self.inventory()?;
        let done = self.checkpoint("complete")?;
        if !done {
            if kept > 0 || exists(&self.record("undo-0"))? {
                return Err(Error::Blocked);
            }
            return Ok(if staged == n {
                State::Prepared
            } else if added == n {
                State::Published
            } else {
                State::Publishing
            });
        }
        require(staged == 0)?;
        for i in 0..n {
            require(self.checkpoint(&format!("progress-{i}"))?)?;
        }
        let phase = self.pass()?;
        let started = self.checkpoint(&format!("undo-{phase}"))?;
        let repair = self.checkpoint(&format!("repair-{phase}"))?;
        if self.checkpoint("undone")? {
            require(kept == n && started && !repair)?;
            return Ok(State::Undone);
        }
        if started {
            return Ok(if repair {
                State::Restoring
            } else {
                State::Undoing
            });
        }
        require(kept == 0 && !repair)?;
        Ok(State::Committed)
    }
}
impl Publisher for Workspace {
    fn facts(&self) -> Result<Input> {
        require(self.protected()?.is_empty())?;
        Ok(self.input.clone())
    }
    fn load_proof(&self, plan: &CheckedPlan) -> Result<Hash> {
        plan.compare(&self.input)?;
        require(
            plan.additions().len() == self.added().count()
                && self.added().all(|m| {
                    plan.additions()
                        .get(&m.package)
                        .and_then(|p| p.get("uasset"))
                        .is_some_and(|p| p.digest == m.hash && p.bytes == m.size)
                }),
        )?;
        self.static_inputs()?;
        Ok(self.evidence)
    }
    fn job(&self) -> Result<(String, Hash)> {
        let binding = serde_json::to_vec(&self.baseline).map_err(refuse)?;
        Ok((self.run.clone(), digest(&binding)?))
    }
    fn begin(&self, r: &Run, plan: &CheckedPlan) -> Result<()> {
        self.verify(r)?;
        self.load_proof(plan)?;
        require(!self.started()? && self.clean_areas()? && self.protected()?.is_empty())?;
        self.save("started", &self.evidence)
    }
    fn stage(&self, r: &Run, i: usize) -> Result<()> {
        self.verify(r)?;
        require(self.started()?)?;
        let item = self.at(i)?;
        let p = self.source.join(item.key());
        let _held = pin(p.parent().ok_or(Error::Blocked)?)?;
        let mut f = open(&p, false)?;
        win::plain_stream(&f, false)?;
        require(f.metadata().map_err(refuse)?.len() == item.size)?;
        let out = self.area("stage", i);
        let mut dest = create(&out)?;
        require(io::copy(&mut f, &mut dest).map_err(refuse)? == item.size)?;
        dest.sync_all().map_err(refuse)?;
        drop(dest);
        require(fact(&out, false)?.sha == item.hash)
    }
    fn prepare(&self, r: &Run) -> Result<()> {
        self.verify(r)?;
        let rows = (0..self.added().count())
            .map(|i| fact(&self.area("stage", i), false))
            .collect::<Result<Vec<_>>>()?;
        self.save("prepared", &rows)?;
        require(self.inventory()? == (0, 0, rows.len()))
    }
    fn move_in(&self, r: &Run, i: usize) -> Result<()> {
        self.verify(r)?;
        let m = self.at(i)?;
        require(self.inventory()? == (0, i, self.added().count() - i))?;
        let rows: Vec<Stamp> = self.read("prepared")?;
        relocate(
            &self.area("stage", i),
            &self.project.join(m.slot()),
            &rows[i],
        )
    }
    fn progress(&self, r: &Run, i: usize) -> Result<()> {
        self.verify(r)?;
        require(self.inventory()?.1 == i + 1)?;
        self.save(&format!("progress-{i}"), &r.hash)
    }
    fn receipt(&self, r: &Run) -> Result<()> {
        self.verify(r)?;
        require(self.outcome()? == State::Published)?;
        for i in 0..self.added().count() {
            require(self.checkpoint(&format!("progress-{i}"))?)?
        }
        self.save("complete", &r.hash)
    }
    fn inspect(&self, r: &Run) -> Result<State> {
        self.verify(r)?;
        self.outcome()
    }
    fn start_undo(&self, r: &Run) -> Result<usize> {
        self.verify(r)?;
        require(self.outcome()? == State::Committed)?;
        self.save(&format!("undo-{}", self.pass()?), &r.hash)?;
        Ok(self.added().count())
    }
    fn withdraw(&self, r: &Run, i: usize) -> Result<()> {
        self.verify(r)?;
        let item = self.at(i)?;
        require(self.outcome()? == State::Undoing && self.inventory()?.0 == i)?;
        let rows: Vec<Stamp> = self.read("prepared")?;
        relocate(
            &self.project.join(item.slot()),
            &self.area("kept", i),
            &rows[i],
        )
    }
    fn end_undo(&self, r: &Run) -> Result<()> {
        self.verify(r)?;
        require(self.outcome()? == State::Undoing && self.inventory()?.0 == self.added().count())?;
        self.save("undone", &r.hash)
    }
    fn start_repair(&self, r: &Run) -> Result<usize> {
        self.verify(r)?;
        match self.outcome()? {
            State::Undoing => self.save(&format!("repair-{}", self.pass()?), &r.hash)?,
            State::Restoring => (),
            _ => return Err(Error::Blocked),
        }
        Ok(self.inventory()?.0)
    }
    fn restore(&self, r: &Run, _: usize) -> Result<()> {
        self.verify(r)?;
        require(self.outcome()? == State::Restoring)?;
        let i = self.inventory()?.0.checked_sub(1).ok_or(Error::Blocked)?;
        let rows: Vec<Stamp> = self.read("prepared")?;
        relocate(
            &self.area("kept", i),
            &self.project.join(self.at(i)?.slot()),
            &rows[i],
        )
    }
    fn end_repair(&self, r: &Run) -> Result<()> {
        self.verify(r)?;
        require(
            self.outcome()? == State::Restoring && self.inventory()?.1 == self.added().count(),
        )?;
        self.save(&format!("repaired-{}", self.pass()?), &r.hash)
    }
}

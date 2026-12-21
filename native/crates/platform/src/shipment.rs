//! No-overwrite, handle-based publication into a registered empty-host lineage.
//! The recoverable ledger is private to this profile and never lives in Content.
use crate::{
    digest,
    materials::{copy, prepare_parent},
    open, pin,
    targets::{Registry, directory, read_one, write_new},
    win, win_process, win_receipt,
};
use serde::{Deserialize, Serialize, de::DeserializeOwned};
use shijing_application::{
    imports::{Batch, Destination, Report},
    publish::{Publisher, Run, State},
    targets::{Project, ProjectStore},
};
use shijing_domain::{
    Error, Result,
    binding::Digest,
    inspection::game_path,
    transfer::{CheckedPlan, Input},
};
use std::{
    cell::{Cell, RefCell},
    collections::BTreeSet,
    fs::{self, File, OpenOptions},
    os::windows::fs::{MetadataExt, OpenOptionsExt},
    path::{Path, PathBuf},
};
use windows::Win32::Storage::FileSystem::{
    DELETE, FILE_FLAG_OPEN_REPARSE_POINT, FILE_GENERIC_READ, FILE_SHARE_READ,
};

fn blocked<T>(_: T) -> Error {
    Error::Blocked
}
fn idle(registry: &Registry) -> Result<()> {
    if registry.editor_present()? {
        return Err(Error::Busy);
    }
    Ok(())
}
fn need(ok: bool) -> Result<()> {
    ok.then_some(()).ok_or(Error::Blocked)
}
fn hex(h: &[u8]) -> String {
    use std::fmt::Write;
    let mut out = String::new();
    for v in h {
        let _ = write!(out, "{v:02x}");
    }
    out
}
fn save<T: Serialize>(file: &Path, value: &T) -> Result<()> {
    let mut blob = b"shijing-import/1\0".to_vec();
    blob.extend(serde_json::to_vec(value).map_err(blocked)?);
    need(blob.len() <= 8 << 20)?;
    let encrypted = win_receipt::ledger(blob, true)?;
    write_new(file, &encrypted)?;
    need(read_one(file, 9 << 20)? == encrypted)
}
fn load<T: DeserializeOwned>(path: &Path) -> Result<T> {
    let raw = win_receipt::ledger(read_one(path, 9 << 20)?, false)?;
    serde_json::from_slice(
        raw.strip_prefix(b"shijing-import/1\0")
            .ok_or(Error::Blocked)?,
    )
    .map_err(blocked)
}
fn exists(path: &Path) -> Result<bool> {
    match fs::symlink_metadata(path) {
        Ok(_) => Ok(true),
        Err(e) if e.kind() == std::io::ErrorKind::NotFound => Ok(false),
        Err(_) => Err(Error::Blocked),
    }
}
#[derive(Clone, Debug, PartialEq, Eq, Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
struct Owned {
    relative: String,
    size: u64,
    hash: Digest,
    handle: Vec<u8>,
    reused: bool,
}
#[derive(Clone, Debug, PartialEq, Eq, Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
struct ClassEvidence {
    name: String,
    kind: String,
    parent: Option<String>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    native_parent: Option<String>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    graph_support: Option<(u32, usize)>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    skeleton: Option<String>,
    generated: Option<String>,
    slots: Option<u32>,
}
#[derive(Clone, Debug, PartialEq, Eq, Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
struct Book {
    id: String,
    op: String,
    target: String,
    identity: String,
    hash: Digest,
    qualification: Digest,
    scene: String,
    rev: u64,
    objects: Vec<String>,
    #[serde(default, skip_serializing_if = "Vec::is_empty")]
    classes: Vec<ClassEvidence>,
    files: Vec<Owned>,
}
impl Book {
    fn hash(&self) -> Result<Digest> {
        digest(&serde_json::to_vec(self).map_err(blocked)?)
    }
    fn additions(&self) -> impl Iterator<Item = &Owned> {
        self.files.iter().filter(|f| !f.reused)
    }
    fn report(&self) -> Report {
        Report {
            target: self.target.clone(),
            scene: self.scene.clone(),
            revision: self.rev,
            count: self.additions().count(),
            bytes: self.additions().map(|f| f.size).sum(),
            reuse: self
                .files
                .iter()
                .filter(|f| f.reused && f.relative.ends_with(".uasset"))
                .count(),
            items: self.objects.clone(),
        }
    }
}
fn validate(f: &mut File, row: &Owned) -> Result<()> {
    let meta = f.metadata().map_err(blocked)?;
    win::plain_stream(f, false)?;
    let mut id = win::identity(f)?;
    id.extend(meta.last_write_time().to_le_bytes());
    need(id == row.handle && meta.len() == row.size && win::hash_file(f, row.size)? == row.hash)
}
fn confirm(file: &Path, row: &Owned) -> Result<()> {
    let _chain = pin(file.parent().ok_or(Error::Blocked)?)?;
    validate(&mut open(file, false)?, row)
}
fn move_one(src: &Path, dst: &Path, row: &Owned) -> Result<()> {
    let _a = pin(src.parent().ok_or(Error::Blocked)?)?;
    let _b = pin(dst.parent().ok_or(Error::Blocked)?)?;
    need(!exists(dst)?)?;
    let mut handle = OpenOptions::new()
        .access_mode(FILE_GENERIC_READ.0 | DELETE.0)
        .share_mode(FILE_SHARE_READ.0)
        .custom_flags(FILE_FLAG_OPEN_REPARSE_POINT.0)
        .open(src)
        .map_err(blocked)?;
    validate(&mut handle, row)?;
    need(!exists(dst)?)?;
    win_receipt::rename(&handle, dst)?;
    drop(handle);
    need(!exists(src)?)?;
    confirm(dst, row)
}

struct Transport {
    registry: Registry,
    target: Project,
    home: PathBuf,
    content: PathBuf,
    book: RefCell<Book>,
    input: Option<Batch>,
    indices: Vec<usize>,
    guard: RefCell<Vec<File>>,
    cycle: Cell<usize>,
    sealed: Cell<Option<Digest>>,
}
impl Registry {
    fn bound(&self, run: &Run) -> Result<(Project, PathBuf)> {
        let (target, operation) = run.id.split_once('-').ok_or(Error::Blocked)?;
        need(
            operation == run.op
                && operation.len() == 32
                && operation.bytes().all(|v| v.is_ascii_hexdigit()),
        )?;
        let p = self.inspect(target)?;
        need(!p.rehearsal)?;
        Ok((p, self.journal(target)?.join("runs").join(operation)))
    }
    fn receipt(&self, run: &Run) -> Result<(Project, PathBuf, Book)> {
        let (project, home) = self.bound(run)?;
        let b: Book = load(&home.join("prepared"))?;
        need(
            b.id == run.id
                && b.op == run.op
                && b.hash == run.hash
                && project.identity == b.identity
                && b.target == project.id
                && b.qualification != [0; 32]
                && b.files.len() <= 8192
                && !b.files.is_empty(),
        )?;
        let mut names = BTreeSet::new();
        for row in &b.files {
            let (stem, ext) = row.relative.rsplit_once('.').ok_or(Error::Blocked)?;
            need(
                matches!(ext, "uasset" | "ubulk" | "uexp" | "upayload" | "uptnl")
                    && game_path(&format!("/Game/{stem}"))
                    && names.insert(row.relative.to_lowercase())
                    && row.size > 0
                    && row.handle.len() == 40,
            )?;
        }
        need(b.objects.iter().all(|name| game_path(name)))?;
        Ok((project, home, b))
    }
}
impl Destination for Registry {
    fn fresh(&self) -> Result<String> {
        Ok(hex(&win_receipt::random()?))
    }
    fn overview(&self, run: &Run) -> Result<Report> {
        self.receipt(run).map(|(_, _, book)| book.report())
    }
    fn committed(&self, run: &Run) -> Result<shijing_application::verification::Materials> {
        use shijing_application::verification::{Expected, Materials};
        need(run.state == State::Committed)?;
        let (project, home, book) = self.receipt(run)?;
        need(!book.classes.is_empty())?;
        let content = self.project_root(&project.id)?.join("Content");
        let indices = book
            .files
            .iter()
            .enumerate()
            .filter_map(|(i, f)| (!f.reused).then_some(i))
            .collect();
        let review = Transport {
            registry: self.clone(),
            target: project,
            home,
            content,
            indices,
            book: RefCell::new(book),
            input: None,
            guard: RefCell::new(vec![]),
            cycle: Cell::new(0),
            sealed: Cell::new(None),
        };
        review.check_book(run)?;
        review.check_origin()?;
        review.check_publication()?;
        review.current_attempt()?;
        need(
            review.marked("committed")?
                && !review.marked("withdrawing")?
                && !review.marked("undone")?,
        )?;
        review.all(true)?;
        let book = review.book.into_inner();
        let objects = book
            .classes
            .into_iter()
            .map(|r| {
                (
                    r.name,
                    Expected {
                        kind: r.kind,
                        parent: r.parent,
                        native_parent: r.native_parent,
                        graph_support: r.graph_support,
                        skeleton: r.skeleton,
                        generated: r.generated,
                        slots: r.slots,
                    },
                )
            })
            .collect();
        Ok(Materials {
            objects,
            entries: book.objects,
            files: vec![],
        })
    }
    fn previous(&self, run: &Run) -> Result<Box<dyn Publisher>> {
        let (project, home, book) = self.receipt(run)?;
        let content = self.project_root(&project.id)?.join("Content");
        let indices = book
            .files
            .iter()
            .enumerate()
            .filter_map(|(i, f)| (!f.reused).then_some(i))
            .collect();
        Ok(Box::new(Transport {
            registry: self.clone(),
            target: project,
            home,
            content,
            indices,
            book: RefCell::new(book),
            input: None,
            guard: RefCell::new(vec![]),
            cycle: Cell::new(0),
            sealed: Cell::new(None),
        }))
    }
    fn open(&self, batch: Batch, run: &str) -> Result<Box<dyn Publisher>> {
        let (id, op) = run.split_once('-').ok_or(Error::InvalidInput)?;
        need(
            id == batch.target.id
                && !batch.target.rehearsal
                && op.len() == 32
                && op.bytes().all(|b| b.is_ascii_hexdigit()),
        )?;
        let now = self.inspect(id)?;
        need(
            !self.editor_present()?
                && now.identity == batch.target.identity
                && now.activity == batch.target.activity,
        )?;
        let home = self.journal(id)?.join("runs").join(op);
        let content = self.project_root(id)?.join("Content");
        need(!exists(&home)? && win_process::free_bytes(&content)? > (80u64 << 30) + batch.peak)?;
        let mut files = Vec::new();
        let mut indices = Vec::new();
        for (i, spec) in batch.materials.files.iter().enumerate() {
            let relative = spec.relative()?;
            let dest = content.join(&relative);
            let handle = if spec.reuse {
                crate::materials::confirm(&dest, spec)?
            } else {
                need(!exists(&dest)?)?;
                indices.push(i);
                vec![]
            };
            files.push(Owned {
                relative,
                handle,
                reused: spec.reuse,
                size: spec.part.bytes,
                hash: spec.part.digest,
            });
        }
        need(!indices.is_empty() && files.len() <= 8192)?;
        let book = Book {
            id: run.into(),
            op: op.into(),
            target: id.into(),
            identity: batch.target.identity.clone(),
            hash: batch.seal,
            qualification: batch.proof,
            scene: batch.input.scene.clone(),
            rev: batch.input.revision,
            objects: batch.materials.entries.clone(),
            classes: batch
                .materials
                .objects
                .iter()
                .map(|(key, f)| ClassEvidence {
                    name: key.clone(),
                    kind: f.kind.clone(),
                    parent: f.parent.clone(),
                    native_parent: f.native_parent.clone(),
                    graph_support: f.graph_support,
                    skeleton: f.skeleton.clone(),
                    generated: f.generated.clone(),
                    slots: f.slots,
                })
                .collect(),
            files,
        };
        Ok(Box::new(Transport {
            registry: self.clone(),
            target: batch.target.clone(),
            home,
            content,
            book: RefCell::new(book),
            input: Some(batch),
            indices,
            guard: RefCell::new(vec![]),
            cycle: Cell::new(0),
            sealed: Cell::new(None),
        }))
    }
}

impl Transport {
    fn at(&self, i: usize) -> Result<Owned> {
        let at = *self.indices.get(i).ok_or(Error::InvalidInput)?;
        self.book
            .borrow()
            .files
            .get(at)
            .cloned()
            .ok_or(Error::Blocked)
    }
    fn unchanged_session(&self) -> Result<()> {
        idle(&self.registry)?;
        need(self.registry.editor_epoch(&self.target.id)? == self.target.activity)
    }
    fn live(&self) -> Result<()> {
        self.unchanged_session()?;
        need(self.registry.inspect(&self.target.id)?.identity == self.target.identity)
    }
    fn held(&self, path: &Path) -> Result<()> {
        let mut holds = self.guard.borrow_mut();
        holds.extend(pin(path)?);
        Ok(())
    }
    fn stage_path(&self, i: usize) -> PathBuf {
        self.home.join("Stage").join(format!("{i:05}"))
    }
    fn record_path(&self, name: &str) -> PathBuf {
        if self.cycle.get() == 0
            || matches!(name, "committed" | "publishing" | "begin")
            || name.starts_with("published-")
        {
            self.home.join(name)
        } else {
            self.home.join(format!("cycle-{}-{name}", self.cycle.get()))
        }
    }
    fn withdrawn(&self, i: usize) -> PathBuf {
        self.record_path("Withdrawn").join(format!("{i:05}"))
    }
    fn current_attempt(&self) -> Result<()> {
        for i in 0..128 {
            self.cycle.set(i);
            if !self.marked("repaired")? {
                if self.marked("undone")? || self.marked("repairing")? {
                    need(self.marked("withdrawing")?)?;
                }
                return Ok(());
            }
            need(
                self.marked("withdrawing")?
                    && self.marked("repairing")?
                    && !self.marked("undone")?,
            )?;
        }
        Err(Error::Blocked)
    }
    fn seal(&self) -> Result<Digest> {
        match self.sealed.get() {
            Some(v) => Ok(v),
            None => self.book.borrow().hash(),
        }
    }
    fn notice(&self, stage: &str) -> Result<()> {
        save(&self.record_path(stage), &(stage, self.seal()?))
    }
    fn marked(&self, stage: &str) -> Result<bool> {
        let path = self.record_path(stage);
        if !exists(&path)? {
            return Ok(false);
        }
        let (label, h): (String, Digest) = load(&path)?;
        need(label == stage && h == self.seal()?)?;
        Ok(true)
    }
    fn check_origin(&self) -> Result<()> {
        let mut initial = self.book.borrow().clone();
        for f in initial.files.iter_mut().filter(|f| !f.reused) {
            f.handle.clear();
        }
        let (label, before): (String, Digest) = load(&self.home.join("begin"))?;
        need(label == "begin" && before == initial.hash()?)?;
        Ok(())
    }
    fn check_publication(&self) -> Result<()> {
        need(self.marked("publishing")?)?;
        for i in 0..self.indices.len() {
            need(self.marked(&format!("published-{i}"))?)?;
        }
        Ok(())
    }
    fn check_book(&self, run: &Run) -> Result<()> {
        let b = self.book.borrow();
        need(
            b.id == run.id
                && b.op == run.op
                && b.hash == run.hash
                && b.target == self.target.id
                && b.identity == self.target.identity,
        )?;
        let known: Book = load(&self.home.join("prepared"))?;
        need(*b == known)?;
        // Only the checked, immutable prepared book has a cacheable hash.
        if self.sealed.get().is_none() {
            self.sealed.set(Some(known.hash()?));
        }
        Ok(())
    }
    fn bundles(&self) -> Result<()> {
        let book = self.book.borrow();
        let names: BTreeSet<_> = book.files.iter().map(|f| f.relative.as_str()).collect();
        for path in names.iter().filter(|p| p.ends_with(".uasset")) {
            let file = self.content.join(path);
            let folder = file.parent().ok_or(Error::Blocked)?;
            let _dirs = pin(folder)?;
            let key = path.strip_suffix(".uasset").ok_or(Error::Blocked)?;
            let stem = file
                .file_stem()
                .and_then(|s| s.to_str())
                .ok_or(Error::Blocked)?;
            let prefix = format!("{}.", stem.to_lowercase());
            for row in fs::read_dir(folder).map_err(blocked)? {
                let name = row
                    .map_err(blocked)?
                    .file_name()
                    .into_string()
                    .map_err(blocked)?;
                let lower = name.to_lowercase();
                let Some(ext) = lower.strip_prefix(&prefix) else {
                    continue;
                };
                if matches!(
                    ext,
                    "uasset"
                        | "uexp"
                        | "ubulk"
                        | "uptnl"
                        | "upayload"
                        | "umap"
                        | "m.ubulk"
                        | "o.ubulk"
                ) {
                    need(
                        name.starts_with(&format!("{stem}."))
                            && names.contains(format!("{key}.{ext}").as_str()),
                    )?;
                }
            }
        }
        Ok(())
    }
    fn all(&self, placed: bool) -> Result<()> {
        if placed {
            self.bundles()?;
        }
        for row in &self.book.borrow().files {
            if placed || row.reused {
                confirm(&self.content.join(&row.relative), row)?;
            }
        }
        Ok(())
    }
}

impl Publisher for Transport {
    fn facts(&self) -> Result<Input> {
        self.live()?;
        self.input
            .as_ref()
            .map(|b| b.input.clone())
            .ok_or(Error::CapabilityDenied)
    }
    fn job(&self) -> Result<(String, Digest)> {
        let b = self.book.borrow();
        Ok((b.id.clone(), b.hash))
    }
    fn load_proof(&self, plan: &CheckedPlan) -> Result<Digest> {
        let batch = self.input.as_ref().ok_or(Error::Blocked)?;
        plan.compare(&batch.input)?;
        need(
            plan.files() == self.indices.len() && self.book.borrow().qualification == batch.proof,
        )?;
        self.live()?;
        Ok(batch.proof)
    }
    fn begin(&self, run: &Run, plan: &CheckedPlan) -> Result<()> {
        let batch = self.input.as_ref().ok_or(Error::Blocked)?;
        self.live()?;
        need(
            run.hash == batch.seal
                && run.id == self.book.borrow().id
                && plan.files() == self.indices.len(),
        )?;
        need(win_process::free_bytes(&self.content)? > (80u64 << 30) + batch.peak)?;
        self.held(&self.content)?;
        let _pins = directory(self.home.parent().ok_or(Error::Blocked)?)?;
        fs::create_dir(&self.home).map_err(blocked)?;
        self.held(&self.home)?;
        self.notice("begin")?;
        fs::create_dir(self.home.join("Stage")).map_err(blocked)?;
        self.held(&self.home.join("Stage"))?;
        Ok(())
    }
    fn stage(&self, _: &Run, i: usize) -> Result<()> {
        let batch = self.input.as_ref().ok_or(Error::Blocked)?;
        let k = *self.indices.get(i).ok_or(Error::InvalidInput)?;
        self.unchanged_session()?;
        let id = copy(&batch.materials.files[k], &self.stage_path(i))?;
        self.book.borrow_mut().files[k].handle = id;
        Ok(())
    }
    fn prepare(&self, run: &Run) -> Result<()> {
        self.live()?;
        // Keep each contributing input and each reused destination immutable until commitment.
        let batch = self.input.as_ref().ok_or(Error::Blocked)?;
        for spec in &batch.materials.files {
            let (file, parents) = crate::materials::source(spec)?;
            self.guard.borrow_mut().extend(parents);
            self.guard.borrow_mut().push(file);
            if spec.reuse {
                let path = self.content.join(spec.relative()?);
                self.held(path.parent().ok_or(Error::Blocked)?)?;
                self.guard.borrow_mut().push(open(&path, false)?);
            }
        }
        self.all(false)?;
        for i in 0..self.indices.len() {
            let item = self.at(i)?;
            confirm(&self.stage_path(i), &item)?;
            need(!exists(&self.content.join(&item.relative))?)?;
        }
        save(&self.home.join("prepared"), &*self.book.borrow())?;
        self.check_book(run)
    }
    fn move_in(&self, run: &Run, i: usize) -> Result<()> {
        if i == 0 {
            self.check_book(run)?;
            self.exclusive()?;
            self.notice("publishing")?;
        }
        let item = self.at(i)?;
        self.unchanged_session()?;
        let _parents = prepare_parent(&self.content, &item.relative)?;
        move_one(
            &self.stage_path(i),
            &self.content.join(&item.relative),
            &item,
        )
    }
    fn progress(&self, _: &Run, i: usize) -> Result<()> {
        self.notice(&format!("published-{i}"))
    }
    fn receipt(&self, run: &Run) -> Result<()> {
        self.check_book(run)?;
        self.check_origin()?;
        self.check_publication()?;
        self.all(true)?;
        self.notice("committed")
    }
    fn inspect(&self, run: &Run) -> Result<State> {
        self.live()?;
        self.check_book(run)?;
        self.all(false)?;
        self.check_origin()?;
        if !self.marked("committed")? {
            return Ok(if self.marked("publishing")? {
                State::Publishing
            } else {
                State::Prepared
            });
        }
        self.check_publication()?;
        self.current_attempt()?;
        if self.marked("undone")? {
            for i in 0..self.indices.len() {
                let item = self.at(i)?;
                confirm(&self.withdrawn(i), &item)?;
            }
            return Ok(State::Undone);
        }
        if self.marked("withdrawing")? && !self.marked("repaired")? {
            self.check_partial()?;
            return Ok(if self.marked("repairing")? {
                State::Restoring
            } else {
                State::Undoing
            });
        }
        self.all(true)?;
        Ok(State::Committed)
    }
    fn start_undo(&self, run: &Run) -> Result<usize> {
        self.check_book(run)?;
        self.exclusive()?;
        self.all(true)?;
        fs::create_dir(self.record_path("Withdrawn")).map_err(blocked)?;
        self.held(&self.record_path("Withdrawn"))?;
        self.notice("withdrawing")?;
        Ok(self.indices.len())
    }
    fn withdraw(&self, _: &Run, i: usize) -> Result<()> {
        self.unchanged_session()?;
        let item = self.at(i)?;
        move_one(
            &self.content.join(&item.relative),
            &self.withdrawn(i),
            &item,
        )?;
        self.notice(&format!("withdrawn-{i}"))
    }
    fn end_undo(&self, run: &Run) -> Result<()> {
        self.check_book(run)?;
        self.all(false)?;
        for i in 0..self.indices.len() {
            let item = self.at(i)?;
            confirm(&self.withdrawn(i), &item)?;
            need(!exists(&self.content.join(&item.relative))?)?;
        }
        self.notice("undone")
    }
    fn start_repair(&self, run: &Run) -> Result<usize> {
        self.check_book(run)?;
        self.exclusive()?;
        self.check_partial()?;
        if !self.marked("repairing")? {
            self.notice("repairing")?;
        }
        Ok(self.indices.len())
    }
    fn restore(&self, _: &Run, i: usize) -> Result<()> {
        self.unchanged_session()?;
        let item = self.at(i)?;
        let dest = self.content.join(&item.relative);
        if exists(&self.withdrawn(i))? {
            move_one(&self.withdrawn(i), &dest, &item)?;
        } else {
            confirm(&dest, &item)?;
        }
        Ok(())
    }
    fn end_repair(&self, run: &Run) -> Result<()> {
        self.check_book(run)?;
        self.all(true)?;
        self.notice("repaired")
    }
}
impl Transport {
    fn exclusive(&self) -> Result<()> {
        self.live()?;
        self.held(&self.home)?;
        self.held(&self.content)?;
        let descriptor = Path::new(&self.target.descriptor);
        let mut held = OpenOptions::new()
            .read(true)
            .share_mode(0)
            .custom_flags(FILE_FLAG_OPEN_REPARSE_POINT.0)
            .open(descriptor)
            .map_err(blocked)?;
        let size = held.metadata().map_err(blocked)?.len();
        need(size < 4096 && win::hash_file(&mut held, size)? == self.target.facts.digest)?;
        self.guard.borrow_mut().push(held);
        self.unchanged_session()
    }
    fn check_partial(&self) -> Result<()> {
        self.all(false)?;
        for i in 0..self.indices.len() {
            let item = self.at(i)?;
            let path = self.content.join(&item.relative);
            let kept = self.withdrawn(i);
            let moved = exists(&kept)?;
            need(moved != exists(&path)?)?;
            confirm(if moved { &kept } else { &path }, &item)?;
        }
        Ok(())
    }
}

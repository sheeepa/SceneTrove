use super::{digest, lab::*};
use serde::{Deserialize, Serialize};
use shijing_application::publish::{Publisher, Run, State};
use shijing_domain::{AssetId, Error, Result, transfer::*};
use std::{collections::BTreeMap, fs};

const NEW: [&str; 3] = ["Lamp.uexp", "Shade.uasset", "Lamp.uasset"];
#[derive(Serialize, Deserialize, Eq, PartialEq, Clone)]
struct Baseline {
    original: Proof,
    target: Proof,
}
#[derive(Serialize, Deserialize, Eq, PartialEq, Clone)]
struct Binding {
    id: String,
    op: String,
    hash: [u8; 32],
}
#[derive(Serialize, Deserialize, Eq, PartialEq, Clone)]
struct Prepared {
    job: Binding,
    stage: Proof,
    undo: Proof,
}

fn binding(run: &Run) -> Binding {
    Binding {
        id: run.id.clone(),
        op: run.op.clone(),
        hash: run.hash,
    }
}
fn part(f: &Stamp) -> Part {
    Part {
        bytes: f.len,
        digest: f.hash,
    }
}
fn identity(s: &Stamp) -> String {
    s.id.iter().map(|b| format!("{b:02x}")).collect()
}
fn matches(expected: &Stamp, actual: &Stamp) -> bool {
    expected.len == actual.len && expected.hash == actual.hash
}

impl Lab {
    pub fn seed_project(&self) -> Result<()> {
        for folder in ["Input", "Target", "Target/Content"] {
            fs::create_dir(self.path(folder)).map_err(|_| Error::Blocked)?;
        }
        for (key, body) in [
            ("Input/Lamp.uasset", "model"),
            ("Input/Lamp.uexp", "export"),
            ("Input/Shade.uasset", "material"),
            ("Input/Shared.uasset", "reuse"),
            ("Target/Content/Shared.uasset", "reuse"),
            ("Target/NightStreet.uproject", "synthetic-project"),
            ("Target/Content/Untouched.txt", "bystander"),
        ] {
            write_new(&self.path(key), body.as_bytes())?;
        }
        self.seal("baseline", &self.baseline()?)
    }
    fn baseline(&self) -> Result<Baseline> {
        Ok(Baseline {
            original: inspect_tree(&self.path("Input"))?,
            target: inspect_tree(&self.path("Target"))?,
        })
    }
    fn binding(&self, run: &Run) -> Result<Binding> {
        let b = binding(run);
        if self.job()? != (b.id.clone(), b.hash) {
            return Err(Error::OperationMismatch);
        }
        Ok(b)
    }
    fn ensure_start(&self, run: &Run) -> Result<Baseline> {
        if self.load::<Binding>("start")? != self.binding(run)? {
            return Err(Error::Blocked);
        }
        let seed = self.load("baseline")?;
        if self.baseline()? != seed {
            return Err(Error::RevisionConflict);
        }
        Ok(seed)
    }

    // Reconstruct the only admissible set of files in each location from the sealed
    // preexisting tree and the identities acquired before any publish operation.
    fn locate(&self, run: &Run) -> Result<(Prepared, usize, usize)> {
        let proof: Prepared = self.load("plan")?;
        if proof.job != self.binding(run)? || self.load::<Binding>("start")? != proof.job {
            return Err(Error::Blocked);
        }
        let initial: Baseline = self.load("baseline")?;
        let now = self.baseline()?;
        if now.original != initial.original {
            return Err(Error::RevisionConflict);
        }
        let mut expected = initial.target;
        let mut stage = proof.stage.clone();
        let mut undo = proof.undo.clone();
        let staged = inspect_tree(&self.path("Staged"))?;
        let held = inspect_tree(&self.path("Retained"))?;
        let mut published = 0;
        let mut withdrawn = 0;
        for key in NEW {
            let dest = format!("Content/{key}");
            let meta = &proof.stage.0[key];
            if now.target.0.contains_key(&dest) {
                expected.0.insert(dest, meta.clone());
                stage.0.remove(key);
                published += 1;
            } else if held.0.contains_key(key) {
                undo.0.insert(key.into(), meta.clone());
                stage.0.remove(key);
                withdrawn += 1;
            }
        }
        if staged != stage || held != undo || now.target != expected {
            return Err(Error::RevisionConflict);
        }
        Ok((proof, published, withdrawn))
    }
    fn inspect_project(&self, run: &Run) -> Result<State> {
        let b = self.binding(run)?;
        if !self.has("start")? {
            return if self.baseline()? == self.load("baseline")? {
                Ok(State::Accepted)
            } else {
                Err(Error::Blocked)
            };
        }
        if !self.has("plan")? {
            self.ensure_start(run)?;
            return Ok(State::Staging);
        }
        let (_, published, withdrawn) = self.locate(run)?;
        if !self.has("final")? {
            if withdrawn != 0 || self.has("undo")? {
                return Err(Error::Blocked);
            }
            return Ok(match published {
                0 => State::Prepared,
                3 => State::Published,
                _ => State::Publishing,
            });
        }
        if self.load::<Binding>("final")? != b || published + withdrawn != NEW.len() {
            return Err(Error::Blocked);
        }
        if !self.has("undo")? {
            if withdrawn != 0 {
                return Err(Error::Blocked);
            }
            return Ok(State::Committed);
        }
        if self.load::<Binding>("undo")? != b {
            return Err(Error::Blocked);
        }
        if self.has("undone")? {
            return if withdrawn == NEW.len() && self.load::<Binding>("undone")? == b {
                Ok(State::Undone)
            } else {
                Err(Error::Blocked)
            };
        }
        if !self.has("repair")? {
            return Ok(State::Undoing);
        }
        if self.load::<Binding>("repair")? != b {
            return Err(Error::Blocked);
        }
        if !self.has("repaired")? {
            return Ok(State::Restoring);
        }
        if withdrawn == 0 && self.load::<Binding>("repaired")? == b {
            Ok(State::Committed)
        } else {
            Err(Error::Blocked)
        }
    }
}
impl Publisher for Lab {
    fn facts(&self) -> Result<Input> {
        let s: Baseline = self.load("baseline")?;
        if self.baseline()? != s {
            return Err(Error::RevisionConflict);
        }
        let mut packages = BTreeMap::new();
        for (name, class) in [
            ("Lamp", Class::StaticMesh),
            ("Shade", Class::Material),
            ("Shared", Class::Texture),
        ] {
            let key = format!("/Game/{name}");
            let mut parts = Parts::from([(
                "uasset".into(),
                part(&s.original.0[&format!("{name}.uasset")]),
            )]);
            let mut edges = vec![];
            if name == "Lamp" {
                parts.insert("uexp".into(), part(&s.original.0["Lamp.uexp"]));
                edges = vec![
                    (Edge::Hard, "/Game/Shade".into()),
                    (Edge::Hard, "/Game/Shared".into()),
                ];
            }
            packages.insert(
                key.clone(),
                Package {
                    tag: key,
                    class,
                    parts,
                    complete: true,
                    edges,
                    modules: vec!["Engine".into()],
                    engine: (5, 9),
                },
            );
        }
        let g = SourceGraph {
            asset: AssetId("lamp".into()),
            identity: identity(&s.original.0[""]),
            revision: 1,
            entry: "/Game/Lamp".into(),
            packages,
        };
        let reused = part(&s.target.0["Content/Shared.uasset"]);
        let t = Target {
            identity: identity(&s.target.0[""]),
            descriptor: s.target.0["NightStreet.uproject"].hash,
            engine: (5, 9),
            content_id: identity(&s.target.0["Content"]),
            closed: !self.path("editor-open").exists(),
            existing: BTreeMap::from([(
                "/Game/Shared".into(),
                Parts::from([("uasset".into(), reused)]),
            )]),
        };
        Ok(Input {
            target: t,
            sources: vec![g],
            scene: "lab".into(),
            revision: 1,
        })
    }
    fn job(&self) -> Result<(String, [u8; 32])> {
        let base: Baseline = self.load("baseline")?;
        let bytes = serde_json::to_vec(&base).map_err(|_| Error::Storage)?;
        Ok((identity(&base.target.0[""]), digest(&bytes)?))
    }
    fn begin(&self, r: &Run, p: &CheckedPlan) -> Result<()> {
        p.static_only(&self.facts()?)?;
        if p.files() != NEW.len() || self.path("editor-open").exists() {
            return Err(Error::Blocked);
        }
        self.seal("start", &self.binding(r)?)?;
        for folder in ["Staged", "Retained"] {
            fs::create_dir(self.path(folder)).map_err(|_| Error::Blocked)?;
        }
        self.seal("stage-root", &stamp_at(&self.path("Staged"), true)?)
    }
    fn stage(&self, r: &Run, index: usize) -> Result<()> {
        let base = self.ensure_start(r)?;
        if stamp_at(&self.path("Staged"), true)? != self.load("stage-root")? {
            return Err(Error::Blocked);
        }
        let key = *NEW.get(index).ok_or(Error::InvalidInput)?;
        copy_one(
            &self.path("Input").join(key),
            &self.path("Staged").join(key),
            &base.original.0[key],
        )
    }
    fn prepare(&self, r: &Run) -> Result<()> {
        let base = self.ensure_start(r)?;
        let stage = inspect_tree(&self.path("Staged"))?;
        let undo = inspect_tree(&self.path("Retained"))?;
        if stage.0[""] != self.load("stage-root")?
            || stage.0.len() != NEW.len() + 1
            || undo.0.len() != 1
            || NEW.iter().any(|key| {
                !stage
                    .0
                    .get(*key)
                    .is_some_and(|m| matches(m, &base.original.0[*key]))
            })
        {
            return Err(Error::Blocked);
        }
        self.seal(
            "plan",
            &Prepared {
                job: self.binding(r)?,
                stage,
                undo,
            },
        )
    }
    fn move_in(&self, r: &Run, i: usize) -> Result<()> {
        let (proof, n, held) = self.locate(r)?;
        if i != n || held != 0 || self.path("editor-open").exists() {
            return Err(Error::Blocked);
        }
        let key = *NEW.get(i).ok_or(Error::InvalidInput)?;
        move_one(
            &self.path("Staged").join(key),
            &self.path("Target/Content").join(key),
            &proof.stage.0[key],
        )
    }
    fn progress(&self, r: &Run, i: usize) -> Result<()> {
        let (proof, n, _) = self.locate(r)?;
        if n != i + 1 {
            return Err(Error::Blocked);
        }
        self.seal(&format!("published-{i}"), &proof.job)
    }
    fn receipt(&self, r: &Run) -> Result<()> {
        let (proof, n, _) = self.locate(r)?;
        if n != NEW.len() {
            return Err(Error::Blocked);
        }
        for i in 0..n {
            if self.load::<Binding>(&format!("published-{i}"))? != proof.job {
                return Err(Error::Blocked);
            }
        }
        self.seal("final", &proof.job)
    }
    fn inspect(&self, r: &Run) -> Result<State> {
        Ok(self.inspect_project(r).unwrap_or(State::NeedsReview))
    }
    fn start_undo(&self, r: &Run) -> Result<usize> {
        if self.inspect_project(r)? != State::Committed || self.path("editor-open").exists() {
            return Err(Error::Blocked);
        }
        self.seal("undo", &self.binding(r)?)?;
        Ok(NEW.len())
    }
    fn withdraw(&self, r: &Run, i: usize) -> Result<()> {
        let (proof, n, held) = self.locate(r)?;
        if i != held
            || n == 0
            || self.inspect_project(r)? != State::Undoing
            || self.path("editor-open").exists()
        {
            return Err(Error::Blocked);
        }
        let key = NEW[n - 1];
        move_one(
            &self.path("Target/Content").join(key),
            &self.path("Retained").join(key),
            &proof.stage.0[key],
        )
    }
    fn end_undo(&self, r: &Run) -> Result<()> {
        let (proof, n, held) = self.locate(r)?;
        if n != 0 || held != NEW.len() || self.inspect_project(r)? != State::Undoing {
            return Err(Error::Blocked);
        }
        self.seal("undone", &proof.job)
    }
    fn start_repair(&self, r: &Run) -> Result<usize> {
        match self.inspect_project(r)? {
            State::Undoing => self.seal("repair", &self.binding(r)?)?,
            State::Restoring => (),
            _ => return Err(Error::Blocked),
        }
        Ok(self.locate(r)?.2)
    }
    fn restore(&self, r: &Run, _: usize) -> Result<()> {
        let (proof, n, held) = self.locate(r)?;
        if held == 0
            || self.inspect_project(r)? != State::Restoring
            || self.path("editor-open").exists()
        {
            return Err(Error::Blocked);
        }
        let key = NEW[n];
        move_one(
            &self.path("Retained").join(key),
            &self.path("Target/Content").join(key),
            &proof.stage.0[key],
        )
    }
    fn end_repair(&self, r: &Run) -> Result<()> {
        let (proof, n, held) = self.locate(r)?;
        if n != NEW.len() || held != 0 || self.inspect_project(r)? != State::Restoring {
            return Err(Error::Blocked);
        }
        self.seal("repaired", &proof.job)
    }
}

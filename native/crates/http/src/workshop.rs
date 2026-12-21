use super::{
    Api,
    production::{Scope, review, selected},
    wire,
};
use serde::Deserialize;
use serde_json::{Value, json};
use shijing_application::{
    production::Studio,
    workshop::{Proposal, Run},
};
use shijing_domain::{Error, Result, outputs::*};

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Lane {
    pick: Option<usize>,
    channel: String,
}
impl Lane {
    fn spec(self) -> Result<Source> {
        match (self.pick, self.channel.as_str()) {
            (None, "0") => Ok(Source::Zero),
            (None, "1") => Ok(Source::One),
            (None, "drop") => Ok(Source::Drop),
            (Some(pick), s) => Ok(Source::Read {
                pick,
                channel: ["R", "G", "B", "A"]
                    .iter()
                    .position(|&k| k == s)
                    .ok_or(Error::InvalidInput)? as u8,
            }),
            _ => Err(Error::InvalidInput),
        }
    }
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Pack {
    stem: String,
    channels: [Lane; 4],
    complementary: bool,
    resize: bool,
    linear: bool,
}
impl Pack {
    fn spec(self) -> Result<Masks> {
        let [a, b, c, d] = self.channels;
        Ok(Masks {
            stem: self.stem,
            channels: [a.spec()?, b.spec()?, c.spec()?, d.spec()?],
            complementary: self.complementary,
            resize: self.resize,
            linear: self.linear,
        })
    }
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Flip {
    pick: usize,
    from: String,
    to: String,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Draft {
    scope: Scope,
    label: String,
    copies: bool,
    masks: Option<Pack>,
    normal: Option<Flip>,
}
impl Draft {
    fn read(request: String, studio: &Studio) -> Result<Proposal> {
        if request.len() > 128 * 1024 {
            return Err(Error::InvalidInput);
        }
        let doc: Self = serde_json::from_str(&request).map_err(|_| Error::InvalidInput)?;
        let scope = doc.scope.checked()?;
        let policy = selected(studio, &scope.preset, scope.revision)?;
        let steps = Steps {
            label: doc.label,
            copies: doc.copies,
            masks: doc.masks.map(Pack::spec).transpose()?,
            normal: doc.normal.map(|v| Normal {
                pick: v.pick,
                from: v.from,
                to: v.to,
            }),
        };
        Ok(Proposal {
            scope,
            policy,
            steps,
            request,
        })
    }
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Control {
    step: String,
    action: String,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Confirm {
    ticket: String,
    confirm: bool,
    consent: bool,
}
fn hex(bytes: &[u8]) -> String {
    bytes.iter().map(|b| format!("{b:02x}")).collect()
}
fn artifact(a: &Artifact) -> Value {
    json!({"name":a.name,"role":a.role,"before":a.before,"input":a.input,"bytes":a.bytes.to_string(),
        "sha256":hex(&a.digest),"originalSha256":hex(&a.source_digest),"needs":a.needs,"note":a.note})
}
fn run(r: &Run) -> Value {
    json!({"id":r.id,"label":r.label,"phase":r.phase,"created":r.created.to_string(),"touched":r.touched.to_string(),
       "step":r.step.to_string(),"total":r.rows.len(),"done":r.done(),"proof":hex(&r.plan)})
}
impl Api {
    pub(super) fn workshop(
        &self,
        method: &str,
        path: &[&str],
        body: &[u8],
        op: &str,
        request: &str,
    ) -> Result<Value> {
        let lib = self.library.as_ref().ok_or(Error::CapabilityDenied)?;
        let studio = lib.studio.as_ref().ok_or(Error::CapabilityDenied)?;
        let bench = lib.workshop.as_ref().ok_or(Error::CapabilityDenied)?;
        match (method, path) {
            ("POST", ["preview"]) | ("POST", ["resume", _]) => {
                let existing = match path {
                    ["resume", id] if wire::identifier(id) => {
                        Some(bench.store.run(id)?.ok_or(Error::NotVisible)?)
                    }
                    ["preview"] => None,
                    _ => return Err(Error::InvalidInput),
                };
                let raw = if let Some(r) = &existing {
                    r.request.clone()
                } else {
                    let canonical: Value =
                        serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                    canonical.to_string()
                };
                let p = Draft::read(raw, studio)?;
                let ctx = p.scope.clone();
                let recipe = p.policy.clone();
                let label = p.steps.label.clone();
                let outcome = bench.preview(studio, p, request, existing)?;
                let files = outcome.files.iter().map(artifact).collect::<Vec<_>>();
                Ok(
                    json!({"ticket":outcome.ticket,"label":label,"reason":outcome.reason,"files":files,
                    "skipped":outcome.skipped,"bytes":outcome.total.to_string(),"before":hex(&outcome.before),
                    "after":hex(&outcome.after),"audit":review(&outcome.assessment,&ctx,&recipe)}),
                )
            }
            ("POST", ["accept"]) if wire::identifier(op) => {
                let c: Confirm = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                if !wire::identifier(&c.ticket) {
                    return Err(Error::InvalidInput);
                }
                let r = bench.accept(studio, &c.ticket, op, c.confirm && c.consent)?;
                Ok(json!({"run":run(&r)}))
            }
            ("POST", ["runs", id]) if wire::identifier(id) && wire::identifier(op) => {
                let c: Control = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                let step = c.step.parse().map_err(|_| Error::InvalidInput)?;
                let r = match c.action.as_str() {
                    "next" | "pause" => bench.step(studio, id, step, c.action == "pause")?,
                    "park" | "restore" | "check" => bench.maintain(studio, id, &c.action, step)?,
                    _ => return Err(Error::InvalidInput),
                };
                Ok(json!({"run":run(&r)}))
            }
            ("GET", ["runs"]) => {
                let rows = bench.store.runs()?.iter().map(run).collect::<Vec<_>>();
                Ok(json!({"items":rows}))
            }
            ("GET", ["runs", id]) if wire::identifier(id) => {
                let r = bench.store.run(id)?.ok_or(Error::NotVisible)?;
                let current = Draft::read(r.request.clone(), studio)
                    .is_ok_and(|v| studio.store.recheck(&v.scope).is_ok());
                let files = if current {
                    r.rows
                        .iter()
                        .map(|row| artifact(&row.item))
                        .collect::<Vec<_>>()
                } else {
                    vec![]
                };
                Ok(json!({"run":run(&r),"files":files,"verifiedScope":current}))
            }
            _ => Err(Error::InvalidInput),
        }
    }
}

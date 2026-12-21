//! Only target and plan identities flow from the UI. No client-supplied paths, evidence or overwrite options.
use super::{Api, inspection::hex, shipment::decode, wire::identifier};
use serde::Deserialize;
use serde_json::{Value, json};
use shijing_application::{
    imports::{Action, Context, Intent, Job, Review},
    publish::State,
};
use shijing_domain::{Error, Result, target::check_key};

#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Choice {
    action: String,
    original: Option<String>,
    load_proof: Option<String>,
    target_id: String,
    scene_id: String,
    revision: String,
    seal: String,
}
impl Choice {
    fn read(self) -> Result<Intent> {
        check_key(&self.target_id)?;
        if !identifier(&self.scene_id) {
            return Err(Error::InvalidInput);
        }
        let action = match self.action.as_str() {
            "commit" if self.original.is_none() => Action::Commit,
            "undo" if self.original.is_some() => Action::Undo,
            "repair" if self.original.is_some() => Action::Repair,
            _ => return Err(Error::InvalidInput),
        };
        if action != Action::Commit && self.load_proof.is_some() {
            return Err(Error::InvalidInput);
        }
        Ok(Intent {
            load_proof: self.load_proof.as_deref().map(decode).transpose()?,
            target: self.target_id,
            scene: self.scene_id,
            rev: self.revision.parse().map_err(|_| Error::InvalidInput)?,
            action,
            original: self.original,
            seal: decode(&self.seal)?,
        })
    }
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Activity {
    #[serde(rename = "targetId")]
    target: String,
    #[serde(rename = "sceneId")]
    scene: String,
    revision: String,
    handle: String,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Locate {
    operation: String,
    handle: String,
    proof: String,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Load {
    operation: String,
    handle: String,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Operation {
    operation: String,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Execute {
    intent: Choice,
    ticket: String,
    confirmed: bool,
}
fn view(r: Review) -> Value {
    let state = match r.state {
        State::Accepted => "accepted",
        State::Staging => "staging",
        State::Prepared => "prepared",
        State::Publishing | State::Published => "publishing",
        State::Committed => "committed",
        State::Undoing => "undoing",
        State::Restoring => "restoring",
        State::Undone => "undone",
        State::NeedsReview => "review",
    };
    let mut data =
        json!({"operation":r.run.op,"runId":r.run.id,"seal":hex(&r.run.hash),"state":state});
    if let Some(report) = r.report {
        data["targetId"] = json!(report.target);
        data["sceneId"] = json!(report.scene);
        data["revision"] = json!(report.revision.to_string());
        data["files"] = json!(report.count);
        data["bytes"] = json!(report.bytes.to_string());
        data["reused"] = json!(report.reuse);
        data["items"] = json!(report.items);
    }
    data
}
impl Api {
    pub(super) fn imports(&self, kind: &str, body: &[u8], operation: &str) -> Result<Value> {
        let library = self.library.as_ref().ok_or(Error::CapabilityDenied)?;
        let imports = library.imports.as_ref().ok_or(Error::CapabilityDenied)?;
        let context = Context {
            planner: library
                .shipments
                .as_deref()
                .ok_or(Error::CapabilityDenied)?,
            inspector: library.projects.as_ref().ok_or(Error::CapabilityDenied)?,
            selection: &self.selection,
        };
        match kind {
            "activity" => {
                let req: Activity =
                    serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                check_key(&req.target)?;
                if !identifier(&req.scene) || req.handle.len() != 36 {
                    return Err(Error::InvalidInput);
                }
                let revision = req
                    .revision
                    .parse::<u64>()
                    .map_err(|_| Error::InvalidInput)?;
                let observer = library.observer.as_ref().ok_or(Error::CapabilityDenied)?;
                let s =
                    context.activity(observer, &req.target, &req.handle, &req.scene, revision)?;
                Ok(
                    json!({"targetId":req.target,"sceneId":req.scene,"revision":req.revision,
                    "count":s.count,"loaded":s.loaded,"dirty":s.dirty,"newlyLoaded":s.added_loaded,
                    "conflicts":s.collisions,"exclusive":false,"writeAllowed":false}),
                )
            }
            "locate" => {
                let request: Locate =
                    serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                let observer = library.observer.as_ref().ok_or(Error::CapabilityDenied)?;
                let selected = imports.locate(
                    &context,
                    observer,
                    &request.operation,
                    &request.handle,
                    decode(&request.proof)?,
                )?;
                Ok(json!({"operation":request.operation,"proof":request.proof,"selected":selected}))
            }
            "load" => {
                let request: Load =
                    serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                let observer = library.observer.as_ref().ok_or(Error::CapabilityDenied)?;
                let proof =
                    imports.observe(&context, observer, &request.operation, &request.handle)?;
                Ok(
                    json!({"operation":request.operation,"proof":hex(&proof.proof),"count":proof.count,
                    "meshes":proof.meshes,"slots":proof.slots,"blueprints":proof.blueprints,"components":proof.components,"meshComponents":proof.mesh_components,"boundMeshes":proof.bound_meshes,"graphTemplates":proof.graph_templates, "scriptFunctions":proof.script_functions,"dynamicEntries":proof.dynamic_entries,"compileWarnings":proof.compile_warnings,"skeletonLinks":proof.skeleton_links,"caseChanges":proof.object_case_changes}),
                )
            }
            "history" => {
                Ok(json!({"items":imports.history()?.into_iter().map(view).collect::<Vec<_>>()}))
            }
            "progress" => {
                let p = imports.progress()?;
                Ok(json!({"operation":p.op,"phase":p.phase,"done":p.done,"total":p.total}))
            }
            "status" => {
                let request: Operation =
                    serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                imports.check(&request.operation).map(view)
            }
            "cancel" => {
                let request: Operation =
                    serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                if request.operation != operation || !identifier(operation) {
                    return Err(Error::InvalidInput);
                }
                imports.cancel(operation);
                Ok(json!({"cancelled":true}))
            }
            "arm" => {
                let choice: Choice =
                    serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                let intent = choice.read()?;
                let digest = hex(&intent.seal);
                let ticket = imports.arm(&context, intent, operation)?;
                Ok(json!({"operation":operation,"ticket":ticket,"seal":digest,"expiresIn":900}))
            }
            "execute" => {
                let cmd: Execute = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                imports
                    .perform(
                        &context,
                        Job {
                            request: cmd.intent.read()?,
                            op: operation,
                            ticket: &cmd.ticket,
                            yes: cmd.confirmed,
                        },
                    )
                    .map(view)
            }
            _ => Err(Error::InvalidInput),
        }
    }
}

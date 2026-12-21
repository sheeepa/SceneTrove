use super::{Api, wire::identifier};
use crate::inspection::{files, hex};
use serde::Deserialize;
use serde_json::{Value, json};
use shijing_application::shipment::Draft;
use shijing_domain::{Error, Result};

#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Request {
    scene_id: String,
    revision: String,
    target_id: String,
}
fn summary(d: Draft) -> Value {
    let plan = d.plan.as_ref();
    let e = &d.evidence;
    let seal = hex(&d.seal);
    let ledger=e.ledger.iter().map(|f|{
        let warnings:Vec<_>=f.warnings.iter().filter(|line| d.qualification.is_none() || !line.starts_with("模块待核实  ")).collect();
        let roots=e.input.sources.iter().filter(|g|g.identity==f.source.0 && g.packages.contains_key(&f.package))
            .map(|g|&g.asset.0).collect::<Vec<_>>();
        let chain=plan.and_then(|p|p.traces.get(&f.package)).cloned().unwrap_or_default();
        json!({"assetId":f.asset.id.0,"sourceId":f.source.0,"key":f.key,"package":f.package,
            "className":f.class,"mount":f.mount,"engine":f.engine,"comparison":f.comparison,
            "warnings":warnings,"hard":f.hard,"soft":f.soft,"source":files(&f.source_files),"target":files(&f.target_files),
            "chain":chain,"roots":roots})
    }).collect::<Vec<_>>();
    json!({"planId":seal,"planRev":e.input.revision.to_string(),"seal":seal,"targetId":d.target.id,
        "targetIdentity":d.target.identity,"sceneId":e.input.scene,"scope":e.version.scope.to_string(),"catalog":e.version.catalog.to_string(),
        "approved":e.approved.iter().map(|a|&a.0).collect::<Vec<_>>(),
        "status":if !d.issues.is_empty() || plan.is_none() || d.qualification.is_none(){"blocked"}else if !d.needs.is_empty(){"needsValidation"}else{"ready"},
        "loadProof":d.receipt.as_ref().map(|v|hex(&v.proof)),
        "dynamicEntries":d.receipt.as_ref().map_or(0,|v|v.dynamic_entries),
        "compileWarnings":d.receipt.as_ref().map_or(0,|v|v.compile_warnings),
        "runtime":d.qualification.as_ref().map(|q|hex(&q.runtime)),
        "engineFiles":d.qualification.as_ref().map_or(0,|q|q.assets),
        "modules":d.qualification.as_ref().map(|q|&q.modules),
        "issues":d.issues,"needs":d.needs,"ledger":ledger,"bytes":plan.map_or(0,|p|p.bytes()).to_string(),
        "files":plan.map_or(0,|p|p.files()),"reused":plan.map_or(0,|p|p.reused().len()),
        "additions":plan.map_or(0,|p|p.additions().len()),"shared":d.shared.to_string(),"peak":d.peak.to_string()})
}
impl Api {
    pub(super) fn shipment(&self, body: &[u8]) -> Result<Value> {
        self.draft(serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?)
            .map(summary)
    }
    fn draft(&self, request: Request) -> Result<Draft> {
        let l = self.library.as_ref().ok_or(Error::CapabilityDenied)?;
        if !identifier(&request.scene_id) {
            return Err(Error::InvalidInput);
        }
        let revision = request
            .revision
            .parse::<u64>()
            .map_err(|_| Error::InvalidInput)?;
        let planner = l.shipments.as_ref().ok_or(Error::CapabilityDenied)?;
        let inspect = l.projects.as_ref().ok_or(Error::CapabilityDenied)?;
        planner.plan(
            inspect,
            &self.selection,
            &request.target_id,
            &request.scene_id,
            revision,
        )
    }
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Prepare {
    plan: Request,
    seal: String,
    confirmed: bool,
}
#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Verify {
    target_id: String,
    handle: String,
    seal: String,
}
pub(super) fn decode(s: &str) -> Result<[u8; 32]> {
    if s.len() != 64 || !s.bytes().all(|v| v.is_ascii_hexdigit()) {
        return Err(Error::InvalidInput);
    }
    let mut d = [0u8; 32];
    for (i, c) in d.iter_mut().enumerate() {
        *c = u8::from_str_radix(&s[2 * i..2 * i + 2], 16).map_err(|_| Error::InvalidInput)?;
    }
    Ok(d)
}
impl Api {
    pub(super) fn rehearse(&self, body: &[u8], operation: &str) -> Result<Value> {
        let q: Prepare = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
        let d = self.draft(q.plan)?;
        if d.seal != decode(&q.seal)? {
            return Err(Error::RevisionConflict);
        }
        let owner = self
            .library
            .as_ref()
            .and_then(|l| l.shipments.as_ref())
            .ok_or(Error::CapabilityDenied)?;
        let p = owner.checks.prepare(&d, operation, q.confirmed)?;
        Ok(
            json!({"targetId":p.id,"hash":hex(&p.facts.digest),"descriptor":p.descriptor,"seal":q.seal,"identity":p.identity}),
        )
    }
    pub(super) fn observe_plan(&self, body: &[u8]) -> Result<Value> {
        let q: Verify = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
        let owner = self
            .library
            .as_ref()
            .and_then(|l| l.shipments.as_ref())
            .ok_or(Error::CapabilityDenied)?;
        let obs = owner
            .checks
            .verify(&q.target_id, &q.handle, decode(&q.seal)?)?;
        Ok(
            json!({"seal":q.seal,"proof":hex(&obs.proof),"count":obs.count,"meshes":obs.meshes,"slots":obs.slots,"blueprints":obs.blueprints,"components":obs.components,"meshComponents":obs.mesh_components,"boundMeshes":obs.bound_meshes,"graphTemplates":obs.graph_templates, "scriptFunctions":obs.script_functions,"dynamicEntries":obs.dynamic_entries,"compileWarnings":obs.compile_warnings,"skeletonLinks":obs.skeleton_links,"caseChanges":obs.object_case_changes}),
        )
    }
}

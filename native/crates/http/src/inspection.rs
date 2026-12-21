use super::{Api, wire::identifier};
use serde::Deserialize;
use serde_json::{Value, json};
use shijing_domain::{Error, Result, transfer::Parts};

#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Inspect {
    scene_id: String,
    revision: String,
    descriptor: String,
}
pub(super) fn hex(v: &[u8]) -> String {
    v.iter().map(|b| format!("{b:02x}")).collect()
}
pub(super) fn files(parts: &Parts) -> Vec<Value> {
    parts.iter().map(|(extension,p)|json!({"extension":extension,"bytes":p.bytes.to_string(),"digest":hex(&p.digest)})).collect()
}
fn issue_code(reason: shijing_domain::transfer::Reason) -> &'static str {
    use shijing_domain::transfer::Reason::*;
    match reason {
        Conflict => "conflict",
        Identity => "identity",
        InvalidPath => "path",
        UnknownClass => "class",
        UnknownModule => "module",
        WrongVersion => "version",
        MissingSoft => "missingSoft",
        MissingHard => "missingHard",
        Parent | ParentCycle => "inheritance",
        Truncated => "truncated",
        Part => "part",
        Overflow => "overflow",
        TargetOpen => "open",
    }
}
impl Api {
    pub(super) fn inspect(&self, body: &[u8]) -> Result<Value> {
        let project = self
            .library
            .as_ref()
            .and_then(|l| l.projects.as_ref())
            .ok_or(Error::CapabilityDenied)?;
        let request: Inspect = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
        if !identifier(&request.scene_id) || request.descriptor.is_empty() {
            return Err(Error::InvalidInput);
        }
        let revision = request
            .revision
            .parse::<u64>()
            .map_err(|_| Error::InvalidInput)?;
        let report = project.inspect(
            &self.selection,
            &request.scene_id,
            revision,
            &request.descriptor,
        )?;
        let conversion=report.conversion.into_iter().map(|a|json!({"assetId":a.id.0,"name":a.name,
                "format":shijing_domain::representation::Format::candidate(&a.key).map(|f|f.name())})).collect::<Vec<_>>();
        let t = report.info;
        let failure = report
            .issue
            .map(|issue| json!({"reason":issue_code(issue.reason),"chain":issue.chain}));
        let estimate = report.estimate.map(|c| {
            json!({"files":c.files,"bytes":c.bytes.to_string(),
            "shared":c.shared.to_string(),"reused":c.reused,"validations":c.validation.len()})
        });
        let ledger=report.ledger.into_iter().map(|item|json!({
            "assetId":item.asset.id.0,
            "comparison":item.comparison,"warnings":item.warnings,"sourceId":item.source.0,"key":item.key,"package":item.package,"className":item.class,"mount":item.mount,
            "checks":item.checks.iter().map(|c|json!({"kind":c.kind,"argument":c.argument})).collect::<Vec<_>>(),
            "engine":item.engine,"hard":item.hard,"soft":item.soft,"source":files(&item.source_files),"target":files(&item.target_files),
        })).collect::<Vec<_>>();
        let plugin_flags = t
            .plugins
            .into_iter()
            .map(|(n, v)| json!({"name":n,"enabled":v}))
            .collect::<Vec<_>>();
        Ok(
            json!({"sceneId":request.scene_id,"revision":revision.to_string(),"readOnly":true,"conversion":conversion,
            "scopeEpoch":report.version.scope.to_string(),"catalogRev":report.version.catalog.to_string(),
            "approved":report.approved.into_iter().map(|k|k.0).collect::<Vec<_>>(),
            "name":t.name,"engine":format!("{}.{}",t.engine.0,t.engine.1),
            "descriptorHash":hex(&t.digest),"contentIdentity":t.content,"plugins":plugin_flags,"modules":t.modules,
            "ambiguous":report.ambiguous,"failure":failure,"estimate":estimate,
            "status":report.status,"message":report.message,"notes":report.notes,"ledger":ledger}),
        )
    }
}

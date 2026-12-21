use crate::{Api, wire};
use serde::Deserialize;
use serde_json::{Value, json};
use shijing_application::indexer::Action;
use shijing_domain::{Error, Result};

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Command {
    action: String,
    config: Option<u64>,
    source: Option<String>,
    #[serde(rename = "expectedOperation")]
    expected_operation: Option<String>,
}
impl Api {
    pub(super) fn caption(&self, id: &str) -> Result<Value> {
        let lib = self.library.as_ref().ok_or(Error::CapabilityDenied)?;
        lib.verify_roots()?;
        let manager = lib.smart.as_ref().ok_or(Error::ProviderUnavailable)?;
        let label = manager.description(&shijing_domain::AssetId(id.to_owned()))?;
        Ok(json!({"assetId":id,"fields":label.map(|v|v.fields().map(str::to_string))}))
    }
    pub(super) fn search(&self, request: Option<(&[u8], &str)>) -> Result<Value> {
        let lib = self.library.as_ref().ok_or(Error::CapabilityDenied)?;
        let smart = lib.smart.as_ref().ok_or(Error::ProviderUnavailable)?;
        if let Some((body, op)) = request {
            if !wire::identifier(op) {
                return Err(Error::InvalidInput);
            }
            let cmd: Command = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
            if let Some(id) = cmd.source.as_ref()
                && (!wire::identifier(id)
                    || cmd.action != "build"
                    || cmd.config.is_none_or(|n| n & 16 == 0))
            {
                return Err(Error::InvalidInput);
            }
            if let Some(id) = cmd.expected_operation.as_deref()
                && (cmd.action != "pause" || !wire::identifier(id))
            {
                return Err(Error::InvalidInput);
            }
            match (cmd.action.as_str(), cmd.config) {
                ("build", Some(code)) => {
                    lib.verify_roots()?;
                    smart.start_in(op, code, Action::Build, cmd.source)?;
                }
                ("pause", None) => smart.pause_current(cmd.expected_operation.as_deref())?,
                ("disable", None) => smart.disable()?,
                ("rollback", None) => smart.start(op, 0, Action::Rollback)?,
                _ => return Err(Error::InvalidInput),
            }
        }
        let s = smart.status()?;
        let p = s.progress;
        Ok(
            json!({"phase":s.phase,"running":s.running,"operation":s.operation,"config":s.code,
        "covered":s.covered,"coveredImages":s.covered_images,"partial":s.partial,
        "previous":s.previous,"priorChanged":s.prior_changed,"active":s.active.map(|v|v.0),"indexRev":s.active.map(|v|v.1.to_string()),
        "fault":s.fault.map(|e|format!("{e:?}")),"assets":p.files,"previews":p.images,
        "done":p.done,"total":p.total,"reused":p.reused,"inferred":p.inferred,
        "encoded":s.encoded,"hits":s.hits,"repeated":s.repeated,"saved":s.checkpoint.map(|v|json!({"config":v.code,"source":v.source,"vectors":v.completed,"captions":v.generated})),
        "purpose":s.purpose,"captionSource":s.source,"examined":p.examined,
        "eligible":p.eligible,"acceleration":smart.acceleration(),"canCaption":smart.can_caption(),"checkedFiles":s.checks,"captioned":p.captioned,"generated":p.generated,"failures":p.failures}),
        )
    }
}

use super::{Api, wire};
use serde::Deserialize;
use serde_json::{Value, json};
use shijing_application::pack_edits::Request;
use shijing_domain::{Error, Result, SourceId};

#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Command {
    source_id: String,
    revision: String,
    catalog_rev: String,
    action: String,
    path: String,
    value: String,
}

impl Api {
    pub(super) fn pack_panel(&self, id: &str) -> Result<Value> {
        let mgmt = self
            .library
            .as_ref()
            .and_then(|l| l.management.as_ref())
            .ok_or(Error::CapabilityDenied)?;
        let v = mgmt.panel(&SourceId(id.to_owned()))?;
        Ok(
            json!({"revision":v.revision.to_string(),"catalogRev":v.catalog.to_string(),"sourceId":v.source.0,
        "watch":v.watch,"canUndo":v.can_undo,"folders":v.folders,"missing":v.missing,
        "rules":v.rules.iter().map(|r|json!({"action":r.action,"path":r.path,"value":r.value})).collect::<Vec<_>>()}),
        )
    }
    pub(super) fn edit_packs(&self, body: &[u8], op: &str, preview: bool) -> Result<Value> {
        let mgmt = self
            .library
            .as_ref()
            .and_then(|l| l.management.as_ref())
            .ok_or(Error::CapabilityDenied)?;
        let q: Command = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
        if !wire::identifier(&q.source_id) || !wire::identifier(op) {
            return Err(Error::InvalidInput);
        }
        let input = Request {
            source: SourceId(q.source_id),
            revision: q.revision.parse().map_err(|_| Error::InvalidInput)?,
            catalog: q.catalog_rev.parse().map_err(|_| Error::InvalidInput)?,
            action: q.action,
            path: q.path,
            value: q.value,
        };
        let result = mgmt.change(&input, op, body, preview)?;
        Ok(
            json!({"before":result.before,"after":result.after,"affected":result.affected,"plans":result.plans,"recheck":result.recheck}),
        )
    }
}

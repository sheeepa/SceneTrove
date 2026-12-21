//! Private adapter, deliberately not mounted on the standalone trial's router.
use serde::Deserialize;
use serde_json::{Value, json};
use shijing_application::bridge::Bridge;
use shijing_domain::{Error, Result};

#[derive(Deserialize)]
#[serde(deny_unknown_fields, rename_all = "camelCase")]
struct SceneRequest {
    major: u16,
    request_id: String,
    instance_id: String,
    scene_id: String,
    revision: String,
}
pub struct BridgeWire<'a> {
    pub app: Bridge<'a>,
    pub planned_additions: Vec<String>,
    pub planned_reuse: Vec<String>,
}

impl BridgeWire<'_> {
    pub fn read(&self, header: &str, body: &[u8], now: u64) -> Result<Value> {
        if header != self.app.pairing.editor.session || body.len() > 8192 {
            return Err(Error::CapabilityDenied);
        }
        let request: SceneRequest =
            serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
        if request.major != 1 || request.instance_id != self.app.pairing.editor.instance {
            return Err(Error::CapabilityDenied);
        }
        if !super::wire::identifier(&request.request_id)
            || !super::wire::identifier(&request.scene_id)
        {
            return Err(Error::InvalidInput);
        }
        let rev = request.revision.parse().map_err(|_| Error::InvalidInput)?;
        let ids = self.app.preview(
            &request.scene_id,
            rev,
            now,
            &self.planned_additions,
            &self.planned_reuse,
        )?;
        Ok(
            json!({"requestId":request.request_id,"instanceId":request.instance_id,"sceneId":request.scene_id,
            "revision":request.revision,"approved":ids.into_iter().map(|id|id.0).collect::<Vec<_>>()}),
        )
    }
}

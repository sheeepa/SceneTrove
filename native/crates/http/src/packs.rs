use super::{Api, wire};
use axum::response::{IntoResponse, Response};
use serde::Deserialize;
use serde_json::{Value, json};
use shijing_domain::{AssetId, Error, Result};

#[derive(Deserialize)]
#[serde(deny_unknown_fields, rename_all = "camelCase")]
struct Pin {
    asset_id: Option<String>,
    asset_revision: Option<String>,
    expected: String,
}

impl Api {
    pub(super) fn pack_for(&self, id: &str) -> Result<Value> {
        let lib = self
            .library
            .as_ref()
            .and_then(|l| l.covers.as_ref())
            .ok_or(Error::CapabilityDenied)?;
        Ok(json!({"packId":lib.catalog.containing(&AssetId(id.to_string()))?}))
    }
    pub(super) fn packs(&self) -> Result<Value> {
        let service = self
            .library
            .as_ref()
            .and_then(|l| l.covers.as_ref())
            .ok_or(Error::CapabilityDenied)?;
        let (scope, catalog, rows) = service.catalog.packs()?;
        Ok(
            json!({"scopeEpoch":scope.to_string(),"catalogRev":catalog.to_string(),"items":rows.into_iter().map(|p|
            json!({"packId":p.id,"category":p.category,"hidden":p.hidden,"paused":p.paused,"name":p.name,"path":p.path,"generation":p.generation.to_string(),"layout":p.boundary,"review":p.review,"counts":p.counts,"total":p.total,"sourceId":p.source.0,"meshes":p.meshes,"blueprints":p.blueprints,
            "images":p.images,"revision":p.revision.to_string(),"pinned":p.pinned})).collect::<Vec<_>>()}),
        )
    }
    pub(super) fn pin(&self, id: &str, body: &[u8], operation: &str) -> Result<Value> {
        if !wire::identifier(id) || !wire::identifier(operation) {
            return Err(Error::InvalidInput);
        }
        let lib = self.library.as_ref().ok_or(Error::CapabilityDenied)?;
        let cmd: Pin = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
        let choice = match (cmd.asset_id, cmd.asset_revision) {
            (Some(a), Some(v)) if wire::identifier(&a) => {
                Some((AssetId(a), v.parse().map_err(|_| Error::InvalidInput)?))
            }
            (None, None) => None,
            _ => return Err(Error::InvalidInput),
        };
        lib.covers.as_ref().ok_or(Error::CapabilityDenied)?.change(
            id,
            choice,
            cmd.expected.parse().map_err(|_| Error::InvalidInput)?,
            operation,
            lib.media.as_ref().ok_or(Error::CapabilityDenied)?,
        )?;
        Ok(json!({"changed":true}))
    }
    pub(super) fn cover(&self, id: &str, query: Option<&str>, request: &str) -> Result<Response> {
        if !wire::identifier(id) {
            return Err(Error::InvalidInput);
        }
        let (scope, version) = query
            .and_then(|s| s.strip_prefix("scope=")?.split_once("&rev="))
            .ok_or(Error::InvalidInput)?;
        let lib = self.library.as_ref().ok_or(Error::CapabilityDenied)?;
        let cover = lib.covers.as_ref().ok_or(Error::CapabilityDenied)?.render(
            id,
            scope.parse().map_err(|_| Error::InvalidInput)?,
            version.parse().map_err(|_| Error::InvalidInput)?,
            lib.media.as_ref().ok_or(Error::CapabilityDenied)?,
        )?;
        let origin = cover
            .origin
            .map_or_else(|| "Missing".into(), |o| format!("{o:?}"));
        let status = if cover.bytes.is_empty() {
            axum::http::StatusCode::NO_CONTENT
        } else {
            axum::http::StatusCode::OK
        };
        Ok((
            status,
            [
                ("Content-Type", "image/png"),
                ("Cache-Control", "no-store"),
                ("X-Instance", self.channel.instance.as_str()),
                ("Request-Id", request),
                ("X-Cover", origin.as_str()),
                ("X-Stale", if cover.stale { "1" } else { "0" }),
            ],
            cover.bytes,
        )
            .into_response())
    }
}

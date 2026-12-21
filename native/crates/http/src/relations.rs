use super::{
    Api,
    provenance::{Expected, stamp},
    wire,
};
use serde::Deserialize;
use serde_json::{Value, json};
use shijing_domain::{AssetId, Error, Result, relations::Decision};
#[derive(Deserialize)]
#[serde(deny_unknown_fields, rename_all = "camelCase")]
struct LinkEdit {
    revision: String,
    peer: String,
    peer_revision: String,
    expected: Expected,
    action: String,
}
impl Api {
    pub(super) fn relations(
        &self,
        verb: &str,
        path: &[&str],
        data: &[u8],
        op: &str,
    ) -> Result<Value> {
        let lib = self.library.as_ref().ok_or(Error::CapabilityDenied)?;
        let service = lib.curation.as_ref().ok_or(Error::CapabilityDenied)?;
        let [route, id] = path else {
            return Err(Error::InvalidInput);
        };
        if !wire::identifier(id) {
            return Err(Error::InvalidInput);
        }
        let root = AssetId((*id).into());
        match (verb, *route) {
            ("GET", "relations") => {
                let view = service.store.related(&root)?;
                let relations=view.items.iter().map(|item|json!({"item":item.other.as_ref().map(wire::item),
                    "kind":item.kind,"role":item.role,"preferred":item.preferred,"label":item.label})).collect::<Vec<_>>();
                let history=view.history.iter().map(|h|json!({"revision":h.revision.to_string(),"bytes":h.bytes.map(|b|b.to_string()),
                    "status":h.state,"format":h.format,"reason":h.reason,"known":h.content_known,
                    "sameMain":h.same_main,"sameInputs":h.same_inputs})).collect::<Vec<_>>();
                let uses = view
                    .uses
                    .iter()
                    .map(|u| {
                        json!({"title":u.title,"chosen":u.primary,"position":u.position,
                    "changed":u.changed})
                    })
                    .collect::<Vec<_>>();
                Ok(
                    json!({"stamp":stamp(view.stamp),"root":wire::item(&view.root),"work":view.work,"items":relations,
                    "history":history,"uses":uses,"truncated":view.truncated,"aliases":view.aliases,
                    "undo":view.undo.map(|(id,r)|json!({"assetId":id.0,"revision":r.to_string()}))}),
                )
            }
            ("GET", "duplicates") => {
                let findings =
                    service.compare(&root, lib.media.as_ref().ok_or(Error::CapabilityDenied)?)?;
                let rows=findings.rows.iter().map(|m|json!({"item":wire::item(&m.asset),"kind":m.kind,
                    "bytes":m.bytes.map(|n|n.to_string()),"distance":m.distance,"sameDependencies":m.same_dependencies,
                    "declined":m.declined,"grouped":m.grouped})).collect::<Vec<_>>();
                Ok(
                    json!({"stamp":stamp(findings.stamp),"items":rows,"scanned":findings.scanned,"skipped":findings.skipped,
                    "limited":findings.limited,"duplicates":findings.duplicates,"copyBytes":findings.potential.to_string(),
                    "comparedBytes":findings.review_bytes.to_string()}),
                )
            }
            ("POST", "relations") if wire::identifier(op) => {
                let input: LinkEdit =
                    serde_json::from_slice(data).map_err(|_| Error::InvalidInput)?;
                if !wire::identifier(&input.peer) {
                    return Err(Error::InvalidInput);
                }
                let decision = Decision {
                    root,
                    peer: AssetId(input.peer),
                    action: input.action,
                    stamp: input.expected.checked()?,
                    revision: input.revision.parse().map_err(|_| Error::InvalidInput)?,
                    peer_revision: input
                        .peer_revision
                        .parse()
                        .map_err(|_| Error::InvalidInput)?,
                };
                let hash = (service.fingerprint)(
                    &[b"relations/".as_slice(), id.as_bytes(), b"\0", data].concat(),
                )?;
                Ok(json!({"revision":service.store.decide(op,&hash,&decision)?.to_string()}))
            }
            _ => Err(Error::InvalidInput),
        }
    }
}

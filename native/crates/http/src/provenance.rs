use super::{Api, wire};
use serde::Deserialize;
use serde_json::{Value, json};
use shijing_domain::{AssetId, Error, Result, provenance::*};

fn origin(p: Option<&Origin>) -> Value {
    p.map_or(Value::Null,|v|json!({"creator":v.creator,"site":v.site,"received":v.received,
        "license":v.license,"proof":v.proof,"reviewer":v.reviewer,"reviewed":v.reviewed.to_string(),"uses":v.uses}))
}
pub(super) fn stamp(s: Stamp) -> Value {
    json!({"catalogRev":s.catalog.to_string(),"scopeEpoch":s.scope.to_string(),"revision":s.revision.to_string()})
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields, rename_all = "camelCase")]
pub(super) struct Expected {
    catalog_rev: String,
    scope_epoch: String,
    revision: String,
}
impl Expected {
    pub fn checked(self) -> Result<Stamp> {
        Ok(Stamp {
            catalog: self.catalog_rev.parse().map_err(|_| Error::InvalidInput)?,
            scope: self.scope_epoch.parse().map_err(|_| Error::InvalidInput)?,
            revision: self.revision.parse().map_err(|_| Error::InvalidInput)?,
        })
    }
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields, rename_all = "camelCase")]
struct Input {
    creator: String,
    site: String,
    received: String,
    license: String,
    proof: String,
    reviewer: String,
    uses: String,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields, rename_all = "camelCase")]
struct Edit {
    revision: String,
    expected: Expected,
    pack: bool,
    record: Option<Input>,
}
impl Api {
    pub(super) fn register(
        &self,
        verb: &str,
        path: &[&str],
        data: &[u8],
        op: &str,
    ) -> Result<Value> {
        let lib = self.library.as_ref().ok_or(Error::CapabilityDenied)?;
        lib.verify_roots()?;
        if matches!(path.first(), Some(&"relations" | &"duplicates")) {
            return self.relations(verb, path, data, op);
        }
        let ledger = lib.ledger.as_ref().ok_or(Error::CapabilityDenied)?;
        match (verb, path) {
            ("GET", ["rights", id]) if wire::identifier(id) => {
                let sheet = ledger.store.rights(&AssetId((*id).into()))?;
                let r = sheet.rights;
                Ok(
                    json!({"assetId":sheet.asset.0,"revision":sheet.revision.to_string(),"packId":sheet.pack_id,
                    "members":sheet.members,"stamp":stamp(sheet.stamp),"pack":origin(r.pack.as_ref()),
                    "file":origin(r.file.as_ref()),"outdated":r.outdated,"conflict":r.conflicts()}),
                )
            }
            ("POST", ["rights", id]) if wire::identifier(id) && wire::identifier(op) => {
                let edit: Edit = serde_json::from_slice(data).map_err(|_| Error::InvalidInput)?;
                let reviewed = std::time::SystemTime::now()
                    .duration_since(std::time::UNIX_EPOCH)
                    .map_err(|_| Error::Blocked)?
                    .as_secs();
                let record = edit.record.map(|v| Origin {
                    creator: v.creator,
                    site: v.site,
                    received: v.received,
                    license: v.license,
                    proof: v.proof,
                    reviewer: v.reviewer,
                    uses: v.uses,
                    reviewed,
                });
                let change = Change {
                    asset: AssetId((*id).into()),
                    revision: edit.revision.parse().map_err(|_| Error::InvalidInput)?,
                    pack: edit.pack,
                    stamp: edit.expected.checked()?,
                    record,
                };
                let hash = (ledger.fingerprint)(
                    &[b"rights/".as_slice(), id.as_bytes(), b"\0", data].concat(),
                )?;
                Ok(json!({"revision":ledger.store.update(op,&hash,&change)?.to_string()}))
            }
            ("GET", ["manifest", id, rev]) if wire::identifier(id) => {
                let report = ledger
                    .store
                    .summary(id, rev.parse().map_err(|_| Error::InvalidInput)?)?;
                let lines = report
                    .lines
                    .into_iter()
                    .map(|x| {
                        json!({"chosen":x.chosen,"visible":x.visible,"changed":x.changed,
                    "conflict":x.conflict,"file":x.file,"known":x.known,"uses":x.uses})
                    })
                    .collect::<Vec<_>>();
                Ok(json!({"stamp":stamp(report.stamp),"lines":lines}))
            }
            _ => Err(Error::InvalidInput),
        }
    }
}

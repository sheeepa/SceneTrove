use super::{Api, wire};
use serde::Deserialize;
use serde_json::{Value, json};
use shijing_domain::{
    AssetId, Error, Result,
    extensions::{Change, FIELDS, Manifest},
};

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Configure {
    expected: String,
    id: String,
    action: String,
    document: Option<String>,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields, rename_all = "camelCase")]
struct Validate {
    id: String,
    generation: String,
    asset_id: String,
    revision: String,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Stop {
    operation: String,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct File {
    document: String,
}

fn brief(m: &Manifest) -> Value {
    let rules = m
        .rules
        .iter()
        .map(|v| {
            json!({"field":FIELDS[v.field],"low":v.low,
        "high":v.high,"required":v.required})
        })
        .collect::<Vec<_>>();
    json!({"id":m.id,"publisher":m.publisher,"version":m.version,"major":1,"minor":m.minor,
        "capabilities":["validate"],"rules":rules,
        "digest":m.digest.iter().map(|n|format!("{n:02x}")).collect::<String>()})
}
impl Api {
    pub(super) fn extensions(
        &self,
        verb: &str,
        path: &[&str],
        data: &[u8],
        op: &str,
    ) -> Result<Value> {
        let lib = self.library.as_ref().ok_or(Error::CapabilityDenied)?;
        let host = lib.extensions.as_ref().ok_or(Error::CapabilityDenied)?;
        match (verb, path) {
            ("GET", []) => {
                let rows=host.store.installed()?.into_iter().map(|v|{
                    let info=host.protocol.parse(&v.document).ok().filter(|m| m.digest.as_slice()==v.digest && m.id==v.id &&
                        m.publisher==v.publisher && m.version==v.version);
                    json!({"id":v.id,"version":v.version,"enabled":v.enabled && info.is_some(),"info":info.as_ref().map(brief),
                       "generation":v.generation.to_string(),"failures":v.failures})
                }).collect::<Vec<_>>();
                Ok(json!({"items":rows}))
            }
            ("POST", ["preview"]) => {
                let file: File = serde_json::from_slice(data).map_err(|_| Error::InvalidInput)?;
                Ok(json!({"info":brief(&host.protocol.parse(&file.document)?)}))
            }
            ("POST", ["configure"]) if wire::identifier(op) => {
                let input: Configure =
                    serde_json::from_slice(data).map_err(|_| Error::InvalidInput)?;
                let change = Change {
                    action: input.action,
                    id: input.id,
                    expected: input.expected.parse().map_err(|_| Error::InvalidInput)?,
                    manifest: input
                        .document
                        .as_deref()
                        .map(|v| host.protocol.parse(v))
                        .transpose()?,
                };
                Ok(json!({"revision":host.configure(op,data,&change)?.to_string()}))
            }
            ("POST", ["cancel"]) => {
                let input: Stop = serde_json::from_slice(data).map_err(|_| Error::InvalidInput)?;
                Ok(json!({"cancelled":host.cancel(&input.operation)?}))
            }
            ("POST", ["validate"]) if wire::identifier(op) => {
                let input: Validate =
                    serde_json::from_slice(data).map_err(|_| Error::InvalidInput)?;
                if !wire::identifier(&input.asset_id) || !shijing_domain::extensions::key(&input.id)
                {
                    return Err(Error::InvalidInput);
                }
                lib.verify_roots()?;
                let results = host.check(
                    op,
                    &input.id,
                    input.generation.parse().map_err(|_| Error::InvalidInput)?,
                    &AssetId(input.asset_id.clone()),
                    input.revision.parse().map_err(|_| Error::InvalidInput)?,
                )?;
                let notes = results
                    .into_iter()
                    .map(|r| {
                        json!({"field":r.field,"value":r.value,
                    "low":r.low,"high":r.high,"status":r.note})
                    })
                    .collect::<Vec<_>>();
                Ok(
                    json!({"operation":op,"id":input.id,"generation":input.generation,
                    "assetId":input.asset_id,"revision":input.revision,"notes":notes}),
                )
            }
            _ => Err(Error::InvalidInput),
        }
    }
}

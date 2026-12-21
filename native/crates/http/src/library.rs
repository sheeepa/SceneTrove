use super::{Api, wire};
use serde::Deserialize;
use serde_json::{Value, json};
use shijing_domain::{Error, Result};

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Check {
    path: String,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Choice {
    ticket: String,
}

#[derive(Deserialize)]
#[serde(deny_unknown_fields, rename_all = "camelCase")]
struct Start {
    source_id: String,
    revision: String,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Step {
    step: String,
    pause: bool,
}
fn progress(p: shijing_application::discovery::Progress) -> Value {
    json!({"operation":p.op,"sourceId":p.source.0,"revision":p.revision.to_string(),"step":p.step.to_string(),
        "seen":p.seen,"updated":p.updated,"blocked":p.blocked,"phase":p.phase})
}

#[derive(Deserialize)]
#[serde(deny_unknown_fields, rename_all = "camelCase")]
struct Directory {
    source_id: Option<String>,
    folder: Option<String>,
    objects_only: bool,
}
impl Api {
    pub(super) fn folders_route(&self, body: &[u8]) -> Result<Value> {
        let q: Directory = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
        if q.source_id.as_ref().is_some_and(|s| !wire::identifier(s))
            || q.folder.as_ref().is_some_and(|s| {
                q.source_id.is_none() || !shijing_domain::catalog::directory_key(s)
            })
        {
            return Err(Error::InvalidInput);
        }
        let level = self.read.folders(
            q.source_id.map(shijing_domain::SourceId).as_ref(),
            q.folder.as_deref().unwrap_or_default(),
            q.objects_only,
        )?;
        Ok(
            json!({"scopeEpoch":level.version.scope.to_string(),"catalogRev":level.version.catalog.to_string(),
            "nodes":level.nodes.into_iter().map(|n|json!({"sourceId":n.source.0,"name":n.name,
                "folder":n.path,"count":n.count,"children":n.children})).collect::<Vec<_>>() }),
        )
    }
    pub(super) fn library_route(
        &self,
        method: &str,
        path: &[&str],
        body: &[u8],
        request: &str,
        operation: &str,
    ) -> Result<Value> {
        let library = self.library.as_ref().ok_or(Error::CapabilityDenied)?;
        let now = self.started.elapsed().as_secs();
        match (method, path) {
            ("GET", [id, "health"]) if wire::identifier(id) => {
                let (scope, catalog, h) = library
                    .health
                    .as_ref()
                    .ok_or(Error::CapabilityDenied)?
                    .health(&shijing_domain::SourceId((*id).into()))?;
                let groups = h
                    .groups
                    .into_iter()
                    .map(|((engine, kind), g)| {
                        json!({"engine":engine,"kind":kind,
                    "files":g.files,"previews":g.previews,"selectable":g.selectable})
                    })
                    .collect::<Vec<_>>();
                Ok(
                    json!({"scopeEpoch":scope.to_string(),"catalogRev":catalog.to_string(),"sourceId":id,
                    "discovered":h.discovered,"visible":h.visible,"matched":h.matched,"previews":h.previews,
                    "selectable":h.selectable,"unknown":h.unknown,"levelOwned":h.level_owned,"stale":h.stale,
                    "absent":h.absent,"skipped":h.skipped,"conflict":h.conflict,"uncertainMount":h.uncertain_mount,
                    "pending":h.pending,"unresolved":h.unresolved,"groups":groups,"reasons":h.reasons}),
                )
            }
            ("POST", ["backup"])
                if operation.len() == 32 && operation.bytes().all(|b| b.is_ascii_hexdigit()) =>
            {
                let empty: Value = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                if empty != json!({}) {
                    return Err(Error::InvalidInput);
                }
                let size = library
                    .care
                    .as_ref()
                    .ok_or(Error::CapabilityDenied)?
                    .backup
                    .save(operation)?;
                Ok(json!({"folder":operation,"bytes":size.to_string()}))
            }
            ("POST", [action @ ("reconnect" | "disconnect")])
                if operation.len() == 32 && operation.bytes().all(|b| b.is_ascii_hexdigit()) =>
            {
                let input: Start = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                library.connection(
                    &shijing_domain::SourceId(input.source_id),
                    input.revision.parse().map_err(|_| Error::InvalidInput)?,
                    *action == "reconnect",
                    operation,
                )?;
                Ok(json!({"changed":true}))
            }
            ("POST", ["parse"]) if wire::identifier(operation) => {
                let input: Start = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                let n = library
                    .packages
                    .as_ref()
                    .ok_or(Error::CapabilityDenied)?
                    .next(
                        &shijing_domain::SourceId(input.source_id),
                        input.revision.parse().map_err(|_| Error::InvalidInput)?,
                    )?;
                Ok(json!({"completed":n}))
            }
            ("POST", ["enrich"]) if wire::identifier(operation) => {
                let input: Start = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                let result = library
                    .media
                    .as_ref()
                    .ok_or(Error::CapabilityDenied)?
                    .next(
                        &shijing_domain::SourceId(input.source_id),
                        input.revision.parse().map_err(|_| Error::InvalidInput)?,
                    )?;
                Ok(json!({"completed":result.completed,"images":result.images}))
            }
            ("POST", ["scan"]) if wire::identifier(operation) => {
                let input: Start = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                let scanner = library.scanner.as_ref().ok_or(Error::CapabilityDenied)?;
                Ok(progress(scanner.start(
                    &shijing_domain::SourceId(input.source_id),
                    input.revision.parse().map_err(|_| Error::InvalidInput)?,
                    operation,
                )?))
            }
            ("POST", ["step"]) if wire::identifier(operation) => {
                let input: Step = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                let scanner = library.scanner.as_ref().ok_or(Error::CapabilityDenied)?;
                Ok(progress(scanner.step(
                    operation,
                    input.step.parse().map_err(|_| Error::InvalidInput)?,
                    input.pause,
                )?))
            }
            ("GET", []) => {
                let (rev, links) = library.store.overview()?;
                Ok(
                    json!({"catalogRev":rev.to_string(),"items":links.into_iter().map(|(s,work)| json!({
                    "seen":work.seen,"files":work.files,"pendingPackages":work.pending_packages,"pendingPreviews":work.pending_previews,
                    "sourceId":s.id.0,"name":s.origin.name,"parent":s.root.rsplit(['\\','/']).nth(1).unwrap_or_default(),"state":s.state,"layout":s.layout,
                    "revision":s.revision.to_string(),"phase":s.phase
                })).collect::<Vec<_>>() }),
                )
            }
            ("POST", ["check"])
                if request.len() == 32 && request.bytes().all(|b| b.is_ascii_hexdigit()) =>
            {
                let c: Check = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                let p = library.preview(&c.path, request, now)?;
                Ok(
                    json!({"ticket":request,"name":p.chosen.origin.name,"layout":p.chosen.layout,
                    "relatedSource":p.related.map(|id|id.0),"nested":p.chosen.nested,"ignored":p.chosen.ignored,"descriptors":p.chosen.descriptor_count,
                    "loose":p.chosen.loose,"relation":format!("{:?}",p.relation),"revision":p.revision.to_string()}),
                )
            }
            ("POST", [verb @ ("confirm" | "cancel")]) => {
                let c: Choice = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                if !wire::identifier(&c.ticket) {
                    return Err(Error::InvalidInput);
                }
                if *verb == "cancel" {
                    library.cancel(&c.ticket)?;
                    return Ok(json!({"cancelled":true}));
                }
                if operation != c.ticket {
                    return Err(Error::OperationMismatch);
                }
                Ok(json!({"sourceId":library.confirm(&c.ticket,now)?.0}))
            }
            _ => Err(Error::InvalidInput),
        }
    }
}

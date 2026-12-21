#![forbid(unsafe_code)]
#[cfg(feature = "controlled-review")]
mod delivery;
mod extensions;
mod imports;
mod inspection;
mod library;
mod pack_edits;
mod packs;
mod production;
mod provenance;
mod queries;
mod reference;
mod relations;
mod selection;
mod shipment;
mod smart;
mod targets;
mod wire;
mod workshop;
use axum::{
    Json, Router,
    body::{Body, to_bytes},
    extract::State,
    http::{Request, StatusCode},
    response::{IntoResponse, Response},
};
use serde_json::{Value, json};
use shijing_application::{
    browse::{Browse, Position},
    catalog::CatalogRead,
};
use shijing_domain::{AssetId, Error, Result};
use std::{sync::Arc, time::Instant};
use tokio::sync::Semaphore;

pub struct Channel {
    pub profile: String,
    pub instance: String,
    pub key: String,
    pub port: u16,
}
struct Api {
    channel: Channel,
    read: Arc<dyn CatalogRead>,
    jobs: Arc<dyn shijing_application::work::JobStore>,
    selection: shijing_application::selection::Selection,
    provider: Arc<dyn shijing_application::rank::RankProvider>,
    review: Option<Arc<dyn shijing_application::plan::ProjectReview>>,
    library: Option<Arc<shijing_application::library::Library>>,
    browser: Browse,
    slots: Arc<Semaphore>,
    queries: queries::Queries,
    started: Instant,
}
pub fn router(
    channel: Channel,
    read: Arc<dyn CatalogRead>,
    jobs: Arc<dyn shijing_application::work::JobStore>,
    selection: shijing_application::selection::Selection,
    provider: Arc<dyn shijing_application::rank::RankProvider>,
    review: Option<Arc<dyn shijing_application::plan::ProjectReview>>,
    library: Option<Arc<shijing_application::library::Library>>,
) -> Router {
    let mut browser = Browse::new(read.clone(), channel.instance.clone());
    if library.as_ref().is_some_and(|l| l.smart.is_some()) {
        browser.active = Some(provider.clone());
    }
    let api = Arc::new(Api {
        channel,
        read,
        browser,
        provider,
        review,
        library,
        selection,
        jobs,
        slots: Arc::new(Semaphore::new(32)),
        queries: Default::default(),
        started: Instant::now(),
    });
    Router::new().fallback(serve).with_state(api)
}

fn fail(e: Error, id: &str) -> Response {
    let (code, value) = wire::fault(e, id);
    (
        StatusCode::from_u16(code).unwrap_or(StatusCode::INTERNAL_SERVER_ERROR),
        Json(value),
    )
        .into_response()
}
async fn serve(State(api): State<Arc<Api>>, request: Request<Body>) -> Response {
    let (parts, body) = request.into_parts();
    let header = |name: &str| {
        parts
            .headers
            .get(name)
            .and_then(|v| v.to_str().ok())
            .unwrap_or_default()
    };
    let c = &api.channel;
    if header("host") != format!("127.0.0.1:{}", c.port)
        || parts.headers.contains_key("origin")
        || parts.headers.contains_key("sec-fetch-site")
        || header("authorization") != format!("Bearer {}", c.key)
        || header("x-client") != "desktop"
        || header("x-profile") != c.profile
        || header("x-instance") != c.instance
        || header("x-major") != "1"
    {
        return fail(Error::CapabilityDenied, "");
    }
    let Ok(slot) = api.slots.clone().try_acquire_owned() else {
        return fail(Error::Busy, "");
    };
    let picture = parts.method == "POST" && parts.uri.path() == "/v1/search/references";
    let limit = if picture {
        8 * 1024 * 1024 + 4096
    } else {
        2 * 1024 * 1024
    };
    let Ok(bytes) = to_bytes(body, limit).await else {
        return fail(Error::InvalidInput, "");
    };
    let id = match header("request-id") {
        "" => serde_json::from_slice::<Value>(&bytes)
            .ok()
            .and_then(|v| v.get("requestId")?.as_str().map(str::to_owned))
            .unwrap_or_default(),
        s => s.to_owned(),
    };
    if !wire::identifier(&id) {
        return fail(Error::InvalidInput, "");
    }
    let operation = header("operation-id").to_owned();
    // Keep the lease in this async future, outside spawn_blocking. A disconnected
    // HTTP client drops it even while a synchronous encoder is finishing a frame.
    let _lease = if picture || parts.method == "POST" && parts.uri.path() == "/v1/lists" {
        match api.queries.begin(&id) {
            Ok(l) => Some(l),
            Err(e) => return fail(e, &id),
        }
    } else {
        None
    };
    let request_id = id.clone();
    let result = tokio::task::spawn_blocking(move || {
        let _guard = slot;
        let path = parts.uri.path().split('/').collect::<Vec<_>>();
        if let ["", "v1", "packs", source, "cover"] = path.as_slice()
            && parts.method == "GET"
            && bytes.is_empty()
        {
            return api.cover(source, parts.uri.query(), &request_id);
        }
        if let ["", "v1", "assets", asset, "thumb"] = path.as_slice() {
            if parts.method != "GET" || !bytes.is_empty() || !wire::identifier(asset) {
                return Err(Error::InvalidInput);
            }
            let rev = parts
                .uri
                .query()
                .and_then(|s| s.strip_prefix("rev="))
                .and_then(|s| s.parse().ok())
                .ok_or(Error::InvalidInput)?;
            let id = AssetId((*asset).into());
            let png = if let Some(library) = &api.library {
                library
                    .media
                    .as_ref()
                    .ok_or(Error::CapabilityDenied)?
                    .thumbnail(&id, rev)?
            } else {
                api.read.thumbnail(&id, rev)?
            };
            return Ok((
                [
                    ("Content-Type", "image/png"),
                    ("Cache-Control", "no-store"),
                    ("X-Instance", &api.channel.instance),
                    ("Request-Id", &request_id),
                ],
                png,
            )
                .into_response());
        }
        let dispatch_start = Instant::now();
        let mut out = api.dispatch(
            parts.method.as_str(),
            &path,
            parts.uri.query(),
            &bytes,
            &request_id,
            &operation,
        )?;
        let elapsed = dispatch_start.elapsed().as_micros();
        let fields = out.as_object_mut().ok_or(Error::Storage)?;
        let projection = fields
            .remove("projectionUs")
            .and_then(|v| v.as_u64())
            .unwrap_or(0);
        let filter = fields
            .remove("filterUs")
            .and_then(|v| v.as_u64())
            .unwrap_or(0);
        out["requestId"] = json!(request_id);
        out["instanceId"] = json!(api.channel.instance);
        if parts
            .headers
            .get("x-measure")
            .is_some_and(|s| s == "elapsed")
        {
            Ok((
                [
                    ("X-Dispatch-Us", elapsed.to_string()),
                    ("X-Projection-Us", projection.to_string()),
                    ("X-Filter-Us", filter.to_string()),
                ],
                Json(out),
            )
                .into_response())
        } else {
            Ok(Json(out).into_response())
        }
    })
    .await
    .unwrap_or(Err(Error::Storage));
    match result {
        Ok(v) => v,
        Err(e) => fail(e, &id),
    }
}
impl Api {
    fn dispatch(
        &self,
        method: &str,
        path: &[&str],
        query: Option<&str>,
        body: &[u8],
        request: &str,
        operation: &str,
    ) -> Result<Value> {
        let c = &self.channel;
        let now = self.started.elapsed().as_secs();
        if method == "GET" && !body.is_empty() {
            return Err(Error::InvalidInput);
        }
        // A library with no project adapter can inspect an explicit descriptor only.
        // This also covers the selection endpoint for single-file transfer tickets.
        if let ["", "v1", "projects", operation, ..] = path
            && *operation != "inspect"
            && self
                .library
                .as_ref()
                .is_some_and(|lib| lib.targets.is_none())
        {
            return Err(Error::CapabilityDenied);
        }
        match (method, path, query) {
            (verb, ["", "v1", "production", rest @ ..], None) => {
                self.production(verb, rest, body, operation, request)
            }
            (verb, ["", "v1", "extensions", rest @ ..], None) => {
                self.extensions(verb, rest, body, operation)
            }
            ("GET", ["", "v1", kind @ ("session" | "state")], None) => {
                if let Some(lib) = &self.library {
                    lib.verify_roots()?;
                }
                let state = self.read.state()?;
                let v = state.version;
                let mut out = if *kind == "session" {
                    json!({"major":1,"minor":0,"build":env!("CARGO_PKG_VERSION"),"capabilities":["list","detail","events","randomPage","thumb","jobs","selection",if self.review.is_some() {"syntheticReview"} else {"localLibrary"}]})
                } else {
                    json!({"catalogRev":v.catalog.to_string(),"indexRev":null,"sourceCount":state.source_count,"visibleCount":state.visible_count,"recoveryCount":0})
                };
                if *kind == "session" && self.library.as_ref().is_some_and(|l| l.projects.is_some())
                {
                    out["capabilities"]
                        .as_array_mut()
                        .ok_or(Error::Storage)?
                        .push(json!("staticReview"));
                }
                #[cfg(feature = "controlled-review")]
                if *kind == "session" && self.library.as_ref().is_some_and(|l| l.delivery.is_some())
                {
                    out["capabilities"]
                        .as_array_mut()
                        .ok_or(Error::Storage)?
                        .push(json!("controlledReview"));
                }
                if let Some(search) = self.library.as_ref().and_then(|lib| lib.smart.as_ref()) {
                    if *kind == "session" {
                        out["capabilities"]
                            .as_array_mut()
                            .ok_or(Error::Storage)?
                            .push(json!("localSearch"));
                        out["capabilities"]
                            .as_array_mut()
                            .ok_or(Error::Storage)?
                            .push(json!("referenceSearch"));
                    } else {
                        out["indexRev"] = json!(search.status()?.active.map(|v| v.1.to_string()));
                    }
                }
                if *kind == "session" && self.library.as_ref().is_some_and(|l| l.targets.is_some())
                {
                    out["capabilities"]
                        .as_array_mut()
                        .ok_or(Error::Storage)?
                        .push(json!("isolatedProjects"));
                }
                if *kind == "session"
                    && self
                        .library
                        .as_ref()
                        .and_then(|l| l.shipments.as_ref())
                        .is_some_and(|p| p.checks.supported())
                {
                    out["capabilities"]
                        .as_array_mut()
                        .ok_or(Error::Storage)?
                        .push(json!("isolatedObserver"));
                }
                if *kind == "session" && self.library.as_ref().is_some_and(|l| l.imports.is_some())
                {
                    out["capabilities"]
                        .as_array_mut()
                        .ok_or(Error::Storage)?
                        .push(json!("isolatedImport"));
                }
                out["eventSeq"] = json!(v.sequence.to_string());
                out["scopeEpoch"] = json!(v.scope.to_string());
                out["profileId"] = json!(c.profile);
                Ok(out)
            }
            ("POST", ["", "v1", "search", "references"], None) => self.prepare_image(body, request),
            ("DELETE", ["", "v1", "search", "references", token], None) if body.is_empty() => {
                self.release_image(token)
            }
            ("GET", ["", "v1", "search"], None) => self.search(None),
            ("POST", ["", "v1", "search"], None) => self.search(Some((body, operation))),
            ("GET", ["", "v1", "jobs"], None) => {
                let jobs = self.jobs.jobs()?;
                let active = jobs
                    .iter()
                    .filter(|j| j.eligibility == shijing_domain::work::Eligibility::Ready)
                    .collect::<Vec<_>>();
                let failed = shijing_application::work::failures(&jobs)
                    .values()
                    .sum::<usize>();
                Ok(
                    json!({"total":active.len(),"failed":failed,"jobs":active.into_iter().map(|j|json!({"assetId":j.id.0,"state":j.state,"attempts":j.attempts,"error":j.error,"generation":j.generation.to_string()})).collect::<Vec<_>>()}),
                )
            }
            ("GET", ["", "v1", "assets", id, "caption"], None) if wire::identifier(id) => {
                self.caption(id)
            }
            ("GET", ["", "v1", "assets", id, "package"], None) if wire::identifier(id) => {
                let asset = self.read.detail(&AssetId((*id).into()))?;
                let store = &self
                    .library
                    .as_ref()
                    .and_then(|l| l.packages.as_ref())
                    .ok_or(Error::CapabilityDenied)?
                    .store;
                if let Some((facts, refs)) = store.exchange(&asset)? {
                    let refs = refs
                        .into_iter()
                        .map(|r| json!({"role":r.role,"key":r.path,"available":r.digest.is_some()}))
                        .collect::<Vec<_>>();
                    let parts = facts
                        .parts
                        .into_iter()
                        .map(|(role, label)| json!({"role":role,"label":label}))
                        .collect::<Vec<_>>();
                    return Ok(json!({
                        "revision":asset.rev.0.to_string(),"status":facts.status,"xyzMm":facts.axes,
                        "triangles":facts.triangles,"slots":facts.slots,"lods":null,
                        "mount":"","candidate":"","raw":"","registered":"","exported":"","engine":"",
                        "ue4":0,"ue5":0,"names":0,"imports":0,"exports":0,"registrations":0,
                        "hard":[],"soft":[],"components":facts.instances.unwrap_or_default(),"scripted":false,"tags":{},"meshes":[],
                        "representation":{"format":facts.format,"version":facts.version,"unit":facts.unit,"basis":facts.basis,
                            "width":facts.width,"height":facts.height,"depth":facts.depth,"alpha":facts.alpha,"space":facts.space,
                            "references":refs,"parts":parts}
                    }));
                }
                let m = store.metadata(&asset)?.ok_or(Error::NotVisible)?;
                let geo = m.geometry();
                Ok(
                    json!({"xyzMm":geo.axes,"lods":geo.lods,"triangles":geo.triangles,"slots":geo.slots,"revision":asset.rev.0.to_string(),"status":m.status,"mount":m.mount,"candidate":m.candidate,
                    "raw":m.raw,"registered":m.registered,"exported":m.exported,"engine":m.engine,"ue4":m.ue4,"ue5":m.ue5,
                    "names":m.names,"imports":m.imports,"exports":m.exports,"registrations":m.registrations,
                    "hard":m.hard,"soft":m.soft,"components":m.components,"scripted":m.scripts,"tags":m.tags,"meshes":m.mesh_refs}),
                )
            }
            ("GET", ["", "v1", "assets", id], None) if wire::identifier(id) => {
                let a = self.read.detail(&AssetId((*id).into()))?;
                let evidence = if let Some(library) = &self.library {
                    let media = library.media.as_ref().ok_or(Error::CapabilityDenied)?;
                    vec![media.index.status(&a)?.0]
                } else {
                    vec![]
                };
                Ok(json!({"item":wire::item(&a),"evidence":evidence,"actions":[]}))
            }
            ("GET", ["", "v1", "packs", "for", id], None) if wire::identifier(id) => {
                self.pack_for(id)
            }
            ("GET", ["", "v1", "packs", "manage", source], None) if wire::identifier(source) => {
                self.pack_panel(source)
            }
            ("POST", ["", "v1", "packs", edit @ ("preview" | "change")], None) => self.edit_packs(
                body,
                if *edit == "preview" {
                    request
                } else {
                    operation
                },
                *edit == "preview",
            ),
            ("GET", ["", "v1", "packs", "poll"], None) => {
                let scanner = self
                    .library
                    .as_ref()
                    .and_then(|l| l.scanner.as_ref())
                    .ok_or(Error::CapabilityDenied)?;
                Ok(
                    match scanner.poll(self.started.elapsed().as_millis() as u64, request)? {
                        Some(hint) => {
                            json!({"sourceId":hint.source.0,"revision":hint.revision.to_string(),"ticket":hint.ticket,"reason":hint.reason})
                        }
                        None => {
                            json!({"sourceId":null,"revision":null,"ticket":null,"reason":null})
                        }
                    },
                )
            }
            ("GET", ["", "v1", "packs"], None) => self.packs(),
            ("PUT", ["", "v1", "packs", id, "cover"], None) => self.pin(id, body, operation),
            #[cfg(feature = "controlled-review")]
            ("POST", ["", "v1", "delivery"], None) => self.transfer(body, operation, request, now),
            ("POST", ["", "v1", "projects", "rehearse"], None) => self.rehearse(body, operation),
            ("POST", ["", "v1", "projects", "verify"], None) => self.observe_plan(body),
            ("GET", ["", "v1", "projects", kind @ ("history" | "progress")], None)
            | (
                "POST",
                [
                    "",
                    "v1",
                    "projects",
                    kind @ ("arm" | "execute" | "status" | "cancel" | "load" | "activity"
                    | "locate"),
                ],
                None,
            ) => self.imports(kind, body, operation),
            ("POST", ["", "v1", "projects", "plan"], None) => self.shipment(body),
            ("POST", ["", "v1", "projects", "pair"], None) => self.pair(body),
            ("GET", ["", "v1", "projects", "targets"], None) => self.targets(None),
            ("POST", ["", "v1", "projects", "targets"], None) => {
                self.targets(Some((body, operation)))
            }
            ("POST", ["", "v1", "projects", "inspect"], None) => self.inspect(body),
            ("POST", ["", "v1", "folders"], None) => self.folders_route(body),
            ("DELETE", ["", "v1", "search", "requests", target], None)
                if body.is_empty() && wire::identifier(target) =>
            {
                Ok(json!({"cancelled":self.queries.cancel(target)?}))
            }
            ("POST", ["", "v1", "lists"], None) => {
                let (spec, limit) = wire::read(body, request, self.review.is_some())?;
                if spec.description && self.library.is_some() {
                    let stop = self.queries.signal(request)?;
                    self.browser
                        .semantic(
                            &spec,
                            limit,
                            request,
                            self.provider.as_ref(),
                            || self.started.elapsed().as_millis() as u64,
                            || stop.load(std::sync::atomic::Ordering::Acquire),
                        )
                        .map(wire::page)
                } else if spec.description {
                    self.browser
                        .ranked(&spec, limit, request, self.provider.as_ref(), || {
                            self.started.elapsed().as_millis() as u64
                        })
                        .map(wire::page)
                } else {
                    self.browser.open(&spec, limit, now).map(wire::page)
                }
            }
            ("GET", ["", "v1", "lists", id, "positions", asset], None)
                if wire::identifier(id) && wire::identifier(asset) =>
            {
                let position = self.browser.locate(id, asset, now)?;
                Ok(json!({"listId":id,"position":position}))
            }
            ("GET", ["", "v1", "lists", id, "pages"], Some(q)) => {
                let pos = match q.split_once('=') {
                    Some(("start", s)) => {
                        Position::Start(s.parse().map_err(|_| Error::InvalidInput)?)
                    }
                    Some(("cursor", s)) if wire::identifier(s) => Position::Cursor(s.into()),
                    _ => return Err(Error::InvalidInput),
                };
                self.browser.page(id, pos, now).map(wire::page)
            }
            ("GET", ["", "v1", "events"], Some(q)) => {
                let mut after = None;
                let mut instance = None;
                for part in q.split('&') {
                    match part.split_once('=') {
                        Some(("after", s)) if after.is_none() => {
                            after = Some(s.parse::<u64>().map_err(|_| Error::InvalidInput)?)
                        }
                        Some(("instanceId", s)) if instance.is_none() => instance = Some(s),
                        _ => return Err(Error::InvalidInput),
                    }
                }
                if let Some(lib) = &self.library {
                    lib.verify_roots()?;
                }
                let mut events = self.read.changes(after.ok_or(Error::InvalidInput)?)?;
                if instance.ok_or(Error::InvalidInput)? != c.instance {
                    events.changes.clear();
                    events.reset = true;
                    events.through = self.read.state()?.version.sequence;
                }
                Ok(
                    json!({"throughSeq":events.through.to_string(),"resetRequired":events.reset,
                "events":events.changes.iter().map(|e|json!({"seq":e.seq.to_string(),"topic":e.topic,"revision":e.revision.to_string()})).collect::<Vec<_>>()}),
                )
            }
            (verb, ["", "v1", "library", tail @ ..], None) => {
                self.register(verb, tail, body, operation)
            }
            (verb, ["", "v1", "sources", tail @ ..], None) => {
                self.library_route(verb, tail, body, request, operation)
            }
            (verb, ["", "v1", tail @ ..], None) => {
                self.selection_route(verb, tail, body, operation)
            }
            _ => Err(Error::InvalidInput),
        }
    }
}

pub async fn serve_until(
    listener: tokio::net::TcpListener,
    app: Router,
    done: tokio::sync::oneshot::Receiver<()>,
) -> std::io::Result<()> {
    axum::serve(listener, app)
        .with_graceful_shutdown(async {
            let _ = done.await;
        })
        .await
}
pub mod bridge;

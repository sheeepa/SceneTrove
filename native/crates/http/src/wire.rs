use serde::Deserialize;
use serde_json::{Value, json};
use shijing_application::browse::Page;
use shijing_domain::{
    Error, Result, SourceId,
    catalog::{Asset, ScopeSpec, SearchMode},
};

#[derive(Default, Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Filter {
    #[serde(default)]
    objects_only: bool,
    #[serde(default)]
    name: String,
    kind: Option<String>,
    max_height_mm: Option<u32>,
    #[serde(default)]
    height_exclusive: bool,
    #[serde(default)]
    require_known: bool,
    #[serde(default)]
    exclude_parts: bool,
    #[serde(default)]
    description: bool,
    folder: Option<String>,
    ids: Option<Vec<String>>,
    #[serde(default)]
    exclude_ids: Vec<String>,
    mode: Option<String>,
    reference: Option<String>,
    #[serde(default)]
    without: String,
}
#[derive(Default, Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Scope {
    packs: Option<Vec<PackScope>>,
    #[serde(default)]
    source_ids: Vec<String>,
}
#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct PackScope {
    pack_id: String,
    generation: String,
}
#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Request {
    request_id: String,
    #[serde(default)]
    scope: Scope,
    #[serde(default)]
    filter: Filter,
    sort: Option<String>,
    limit: usize,
}
pub fn read(body: &[u8], request: &str, demo: bool) -> Result<(ScopeSpec, usize)> {
    let q: Request = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
    let mode = match q.filter.mode.as_deref().unwrap_or("raw") {
        "raw" => SearchMode::Raw,
        "documents" => SearchMode::Documents,
        "pictures" => SearchMode::Pictures,
        "rrf" => SearchMode::Reciprocal,
        "fast" => SearchMode::Fast,
        "deep" => SearchMode::Deep,
        _ => return Err(Error::InvalidInput),
    };
    let reference = q
        .filter
        .reference
        .as_deref()
        .map(crate::reference::token)
        .transpose()?;
    if q.request_id != request
        || (reference.is_some()
            && (demo || !q.filter.description || (!mode.assessed() && mode != SearchMode::Raw)))
        || q.filter.exclude_ids.len() > 512
        || q.filter.exclude_ids.iter().any(|id| !identifier(id))
        || (mode != SearchMode::Raw && (!q.filter.description || demo))
        || q.filter.without.len() > 512
        || (!q.filter.without.is_empty()
            && (!mode.assessed() || q.filter.without.trim().is_empty()))
        || q.sort.is_some_and(|s| s != "nameAsc")
        || q.scope.source_ids.len() > 128
        || q.scope.packs.as_ref().is_some_and(|p| p.len() > 128)
        || q.filter
            .ids
            .as_ref()
            .is_some_and(|v| v.len() > 512 || v.iter().any(|id| !identifier(id)))
        || q.filter
            .folder
            .as_ref()
            .is_some_and(|s| !shijing_domain::catalog::directory_key(s))
        || q.filter.name.len() > 512
        || q.filter.max_height_mm == Some(0)
        || q.scope.source_ids.iter().any(|s| !identifier(s))
    {
        return Err(Error::InvalidInput);
    }
    let mut spec = ScopeSpec {
        objects_only: q.filter.objects_only,
        sources: q.scope.source_ids.into_iter().map(SourceId).collect(),
        packs: q
            .scope
            .packs
            .map(|xs| {
                xs.into_iter()
                    .map(|p| {
                        if !identifier(&p.pack_id) {
                            return Err(Error::InvalidInput);
                        }
                        Ok((
                            p.pack_id,
                            p.generation.parse().map_err(|_| Error::InvalidInput)?,
                        ))
                    })
                    .collect::<Result<Vec<_>>>()
            })
            .transpose()?,
        name: q.filter.name,
        kind: q.filter.kind,
        max_height_mm: q.filter.max_height_mm,
        height_exclusive: q.filter.height_exclusive,
        require_known: q.filter.require_known,
        exclude_parts: q.filter.exclude_parts,
        folder: q.filter.folder,
        unknown_exclusion: false,
        description: q.filter.description,
        excluded: q
            .filter
            .exclude_ids
            .into_iter()
            .map(shijing_domain::AssetId)
            .collect(),
        mode,
        without: q.filter.without,
        reference,
        ids: q
            .filter
            .ids
            .map(|v| v.into_iter().map(shijing_domain::AssetId).collect()),
    };
    if spec.description && demo {
        shijing_domain::search::describe(&mut spec)?;
    }
    Ok((spec, q.limit))
}
pub fn identifier(s: &str) -> bool {
    (1..=96).contains(&s.len())
        && s.bytes()
            .all(|b| b.is_ascii_alphanumeric() || b == b'-' || b == b'_')
}
pub fn item(a: &Asset) -> Value {
    let reason = if a.height_mm.is_some() {
        "heightKnown"
    } else {
        "heightUnknown"
    };
    json!({"assetId":a.id.0,"sourceId":a.source.0,"rev":a.rev.0.to_string(),"name":a.name,
    "kind":a.kind,"form":a.form,"components":a.components,"objectKey":a.key,"variant":a.variant.map(|v|v.to_string()),"heightMm":a.height_mm,"reason":[reason]})
}
pub fn page(p: Page) -> Value {
    let evidence = p.trace.as_ref().map(|t| {
        json!({
            "mode":format!("{:?}",t.mode),"screened":t.screened,"reference":t.reference.map(|m|format!("{m:?}")),"removed":t.removed,"candidates":t.candidates,
            "excluded":t.excluded,"insufficient":t.insufficient,"refined":t.refined,
            "items":p.items.iter().map(|a|t.signals.get(&a.id).map(|v|json!({
                "assetId":a.id.0,"rank":v.rank,"score":v.score,"document":v.document,
                "picture":v.picture,"subject":v.subject,"visual":v.visual,"margin":v.contrast,
                "predicted":v.predicted
            }))).collect::<Vec<_>>()
        })
    });
    json!({"evidence":evidence,"listId":p.list,"offset":p.offset,"total":p.total,"unknown":p.unknown,"tooTall":p.too_tall,"projectionUs":p.projection_us,"filterUs":p.filter_us,
        "catalogRev":p.version.catalog.to_string(),"scopeEpoch":p.version.scope.to_string(),
        "indexRev":p.index.map(|n|n.to_string()),"coverage":format!("{:?}",p.coverage),"items":p.items.iter().map(item).collect::<Vec<_>>(),"nextCursor":p.next})
}
pub fn fault(error: Error, request: &str) -> (u16, Value) {
    use Error::*;
    let (status, retry, message) = match error {
        InvalidInput => (400, "correct", "请核对输入。"),
        CapabilityDenied => (403, "reconnect", "当前会话不可用。"),
        NotVisible => (404, "refreshScope", "此物件不可见。"),
        ScopeChanged => (409, "refreshScope", "来源范围已变化，请重新载入列表。"),
        ListExpired => (410, "reopen", "列表已过期，请刷新。"),
        RevisionConflict | OperationMismatch => (409, "reload", "资料已变化，请重新读取。"),
        Busy => (429, "retry", "工作台繁忙，请稍后重试。"),
        Blocked => (422, "review", "需要先核对原件。"),
        ProviderUnavailable => (503, "browse", "请改用名称搜索。"),
        Storage => (500, "review", "本机资料暂不可用。"),
    };
    (
        status,
        json!({"requestId":request,"error":{"code":format!("{error:?}"),"retry":retry,"message":message,"fields":[]}}),
    )
}

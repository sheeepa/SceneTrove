use super::{
    Api,
    provenance::{Expected, stamp},
    wire,
};
use serde::Deserialize;
use serde_json::{Value, json};
use shijing_application::production::Studio;
use shijing_domain::{AssetId, Error, Result, production::*};

#[derive(Deserialize)]
#[serde(deny_unknown_fields, rename_all = "camelCase")]
struct Template {
    host: u32,
    label: String,
    engine: String,
    units: String,
    axis: String,
    root: String,
    naming: String,
    variant: String,
    number: bool,
    allowed: Vec<String>,
    master: String,
    params: [String; 9],
    max_mm: u32,
    max_triangles: u32,
    max_slots: u32,
    max_edge: u32,
    normal: String,
    layout: String,
    exception: String,
    steps: Vec<String>,
}
fn policy(v: Value) -> Result<Recipe> {
    let t: Template = serde_json::from_value(v).map_err(|_| Error::InvalidInput)?;
    let recipe = Recipe {
        host: t.host,
        label: t.label,
        engine: t.engine,
        units: t.units,
        axis: t.axis,
        root: t.root,
        naming: t.naming,
        variant: t.variant,
        number: t.number,
        allowed: t.allowed,
        master: t.master,
        params: t.params,
        max_mm: t.max_mm,
        max_triangles: t.max_triangles,
        max_slots: t.max_slots,
        max_edge: t.max_edge,
        normal: t.normal,
        layout: t.layout,
        exception: t.exception,
        steps: t.steps,
    };
    recipe.validate()?;
    Ok(recipe)
}
fn rules(t: &Recipe) -> Value {
    json!({"host":t.host,"label":t.label,"engine":t.engine,"units":t.units,"axis":t.axis,
        "root":t.root,"naming":t.naming,"variant":t.variant,"number":t.number,"allowed":t.allowed,
        "master":t.master,"params":t.params,"maxMm":t.max_mm,"maxTriangles":t.max_triangles,"maxSlots":t.max_slots,
        "maxEdge":t.max_edge,"normal":t.normal,"layout":t.layout,"exception":t.exception,"steps":t.steps})
}
pub(super) fn selected(studio: &Studio, id: &str, version: u64) -> Result<Recipe> {
    if id == "builtin" && version == 1 {
        return Ok(Recipe::default());
    }
    let p = studio.store.recipe(id, version)?;
    policy(serde_json::from_str(&p.document).map_err(|_| Error::Blocked)?)
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Save {
    id: String,
    revision: String,
    policy: Value,
}

#[derive(Deserialize)]
#[serde(deny_unknown_fields, rename_all = "camelCase")]
struct Input {
    asset_id: String,
    revision: String,
    #[serde(default)]
    stem: String,
    #[serde(default)]
    usage: String,
    #[serde(default)]
    skip: bool,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields, rename_all = "camelCase")]
pub(super) struct Scope {
    stamp: Expected,
    preset: String,
    revision: String,
    #[serde(default)]
    scene: String,
    scene_revision: String,
    picks: Vec<Input>,
}
impl Scope {
    pub fn checked(self) -> Result<Context> {
        let number = |v: &str| v.parse().map_err(|_| Error::InvalidInput);
        if !wire::identifier(&self.preset)
            || (!self.scene.is_empty() && !wire::identifier(&self.scene))
            || self.picks.len() > MAX_ITEMS
        {
            return Err(Error::InvalidInput);
        }
        let picks = self
            .picks
            .into_iter()
            .map(|p| {
                if !wire::identifier(&p.asset_id) {
                    return Err(Error::InvalidInput);
                }
                Ok(Pick {
                    id: AssetId(p.asset_id),
                    revision: number(&p.revision)?,
                    stem: p.stem,
                    usage: p.usage,
                    skip: p.skip,
                })
            })
            .collect::<Result<_>>()?;
        let ctx = Context {
            stamp: self.stamp.checked()?,
            preset: self.preset,
            revision: number(&self.revision)?,
            scene: self.scene,
            scene_revision: number(&self.scene_revision)?,
            picks,
        };
        ctx.validate()?;
        Ok(ctx)
    }
}
pub(super) fn review(rows: &[Check], ctx: &Context, recipe: &Recipe) -> Value {
    let items=rows.iter().map(|row|{
        let flags=row.notes.iter().map(|msg|json!({"severity":msg.severity,"code":msg.code,"value":msg.value})).collect::<Vec<_>>();
        let role=USES.iter().position(|role|*role==row.role);
        let bindings=row.facts.parts.iter().filter(|(k,_)|USES.contains(&k.as_str())||k=="usage"||k=="metalRough")
            .take(96).map(|(k,label)|json!({"role":k,"label":label})).collect::<Vec<_>>();
        json!({"asset":wire::item(&row.asset),"format":row.format,"version":row.version,"stem":row.stem,
            "width":row.facts.width,"height":row.facts.height,"depth":row.facts.depth,"alpha":row.facts.alpha,"space":row.facts.space,
            "xyzMm":row.facts.axes,"triangles":row.facts.triangles,"slots":row.facts.slots,
            "usage":row.role,"origin":row.role_source,"parameter":role.map(|i|&recipe.params[i]),
            "materials":row.materials,"suggestions":row.instances,"references":bindings,
            "plans":row.uses,"verifiedUse":row.producer,"links":row.dependencies,"skip":row.skipped,"issues":flags})
    }).collect::<Vec<_>>();
    json!({"stamp":stamp(ctx.stamp),"preset":ctx.preset,"revision":ctx.revision.to_string(),"master":recipe.master,
        "readOnly":true,"items":items,"blocked":rows.iter().filter(|r|r.blocked()).count(),
        "unknown":rows.iter().filter(|r|r.notes.iter().any(|m|m.severity=="unknown")).count(),
        "skipped":rows.iter().filter(|r|r.skipped).count()})
}
impl Api {
    pub(super) fn production(
        &self,
        method: &str,
        path: &[&str],
        body: &[u8],
        op: &str,
        request: &str,
    ) -> Result<Value> {
        let lib = self.library.as_ref().ok_or(Error::CapabilityDenied)?;
        lib.verify_roots()?;
        if path
            .first()
            .is_some_and(|s| matches!(*s, "preview" | "accept" | "resume" | "runs"))
        {
            return self.workshop(method, path, body, op, request);
        }
        let studio = lib.studio.as_ref().ok_or(Error::CapabilityDenied)?;
        match (method, path) {
            ("GET", []) => {
                let (v, docs) = studio.store.settings()?;
                let mut items =
                    vec![json!({"id":"builtin","revision":"1","policy":rules(&Recipe::default())})];
                for p in docs {
                    let t = policy(serde_json::from_str(&p.document).map_err(|_| Error::Blocked)?)?;
                    items.push(
                        json!({"id":p.id,"revision":p.revision.to_string(),"policy":rules(&t)}),
                    )
                }
                Ok(json!({"stamp":stamp(v),"items":items}))
            }
            ("GET", ["templates", id, version]) if wire::identifier(id) => {
                let t = selected(
                    studio,
                    id,
                    version.parse().map_err(|_| Error::InvalidInput)?,
                )?;
                Ok(json!({"id":id,"revision":version,"policy":rules(&t)}))
            }
            ("POST", ["templates"]) if wire::identifier(op) => {
                let command: Save =
                    serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                if !wire::identifier(&command.id) {
                    return Err(Error::InvalidInput);
                }
                let document = rules(&policy(command.policy)?).to_string();
                let rev = studio.store.save_recipe(
                    op,
                    &Preset {
                        id: command.id,
                        revision: command.revision.parse().map_err(|_| Error::InvalidInput)?,
                        document,
                        created: std::time::SystemTime::now()
                            .duration_since(std::time::UNIX_EPOCH)
                            .map_err(|_| Error::Blocked)?
                            .as_secs(),
                    },
                )?;
                Ok(json!({"revision":rev.to_string()}))
            }
            ("POST", ["audit"]) => {
                let scope: Scope = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
                let ctx = scope.checked()?;
                let t = selected(studio, &ctx.preset, ctx.revision)?;
                let results = studio.assess(&ctx, &t)?;
                Ok(review(&results, &ctx, &t))
            }
            _ => Err(Error::InvalidInput),
        }
    }
}

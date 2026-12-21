use super::{Api, wire::identifier};
use serde::Deserialize;
use serde_json::{Value, json};
use shijing_application::selection::Receipt;
use shijing_domain::{
    AssetId, Error, Result,
    selection::{Annotation, Batch, Command, Edit, Entry, Scene, Shelf, Slot},
};

fn id(s: String) -> Result<String> {
    if identifier(&s) {
        Ok(s)
    } else {
        Err(Error::InvalidInput)
    }
}
fn asset(s: String) -> Result<AssetId> {
    id(s).map(AssetId)
}
fn decode<'a, T: Deserialize<'a>>(bytes: &'a [u8]) -> Result<T> {
    serde_json::from_slice(bytes).map_err(|_| Error::InvalidInput)
}
fn rev(s: &str) -> Result<u64> {
    s.parse().map_err(|_| Error::InvalidInput)
}

macro_rules! input {
    ($t:ident {$($f:ident:$v:ty),*})=>{
        #[derive(Deserialize)]
        #[serde(rename_all="camelCase",deny_unknown_fields)]
        struct $t { $($f:$v),* }
    };
}
input!(Plan {
    scene_id: String,
    revision: String,
    target_id: String
});
input!(Basket{expected_rev:String,items:Vec<String>});
input!(MemberBatch{expected_rev:String,scope_epoch:String,catalog_rev:String,shelf:String,insert:bool,members:Vec<Member>});
input!(Member {
    asset_id: String,
    position: usize
});
input!(NotesBatch{expected_rev:String,scope_epoch:String,catalog_rev:String,items:Vec<Note>});
input!(Note{asset_id:String,note:Value,form:Option<String>});
input!(Favorite {
    expected_rev: String,
    selected: bool
});
input!(Correction {
    expected_rev: String,
    form:Option<String>,
    note: Value
});
input!(FileRequest {
    scene_id: String,
    entry_id: String,
    asset_id: String,
    revision: String
});
input!(Draft{expected_rev:String,scene_id:String,title:String,note:String,entries:Vec<Row>});
input!(Row {
    entry_id: String,
    asset_id: String,
    chosen: bool,
    note: String
});
input!(Patch{expected_rev:String,edits:Vec<Choice>});
input!(Choice {
    entry_id: String,
    chosen: bool
});

fn scene_json(s: &Scene) -> Value {
    json!({"projectFile":s.project_file,"sceneId":s.id,"revision":s.revision.to_string(),"title":s.title,"note":s.note,
    "entries":s.entries.iter().map(|e|json!({"entryId":e.id,"assetId":e.asset.as_ref().map(|a|&a.0),"chosen":e.chosen,"note":e.note})).collect::<Vec<_>>()})
}
fn outcome(r: Receipt) -> Value {
    json!({"revision":r.revision.to_string(),"eventSeq":r.sequence.to_string(),"approved":r.approved.into_iter().map(|a|a.0).collect::<Vec<_>>()})
}
impl Api {
    pub(super) fn selection_route(
        &self,
        method: &str,
        path: &[&str],
        body: &[u8],
        op: &str,
    ) -> Result<Value> {
        let (expected, edit) = match (method, path) {
            ("POST", ["plans"]) => {
                let q: Plan = decode(body)?;
                let plan = shijing_application::plan::preflight(
                    &self.selection,
                    self.review.as_deref().ok_or(Error::CapabilityDenied)?,
                    &q.scene_id,
                    rev(&q.revision)?,
                    &q.target_id,
                )?;
                return Ok(
                    json!({"sceneId":q.scene_id,"targetId":q.target_id,"revision":q.revision,"approved":plan.approved.into_iter().map(|a|a.0).collect::<Vec<_>>(),
                    "status":plan.estimate.status,"message":plan.estimate.message,"facts":plan.estimate.facts}),
                );
            }
            ("GET", ["operations", key]) => return Ok(outcome(self.selection.lookup(key)?)),
            ("GET", ["scenes", key]) => {
                let b = self.selection.board()?;
                return b
                    .scenes
                    .iter()
                    .find(|s| s.id == *key)
                    .map(scene_json)
                    .ok_or(Error::NotVisible);
            }
            ("GET", ["desk"] | ["scenes"]) => {
                let b = self.selection.board()?;
                return Ok(
                    json!({"eventSeq":b.seq.to_string(),"scopeEpoch":b.scope.to_string(),
                    "catalogRev":b.catalog.to_string(), "basketRev":b.basket_rev.to_string(),"favoriteRev":b.favorite_rev.to_string(),"correctionRev":b.correction_rev.to_string(),
                    "basket":b.basket.into_iter().map(|a|a.0).collect::<Vec<_>>(),"unavailable":b.unavailable,
                    "favorites":b.favorites.into_iter().map(|a|a.0).collect::<Vec<_>>(),
                    "corrections":b.corrections.into_iter().map(|(a,n)| (a.0,n)).collect::<std::collections::BTreeMap<_,_>>(),
                    "scenes":b.scenes.iter().map(scene_json).collect::<Vec<_>>()}),
                );
            }
            ("PUT", ["selection", "members"]) => {
                let b: MemberBatch = decode(body)?;
                let shelf = match b.shelf.as_str() {
                    "basket" => Shelf::Basket,
                    "favorites" => Shelf::Favorites,
                    _ => return Err(Error::InvalidInput),
                };
                let members = b
                    .members
                    .into_iter()
                    .map(|item| {
                        Ok(Slot {
                            asset: asset(item.asset_id)?,
                            position: item.position,
                        })
                    })
                    .collect::<Result<_>>()?;
                (
                    rev(&b.expected_rev)?,
                    Edit::Apply {
                        scope: rev(&b.scope_epoch)?,
                        catalog: rev(&b.catalog_rev)?,
                        batch: Batch::Members {
                            shelf,
                            insert: b.insert,
                            members,
                        },
                    },
                )
            }
            ("PUT", ["selection", "annotations"]) => {
                let b: NotesBatch = decode(body)?;
                let rows = b
                    .items
                    .into_iter()
                    .map(|item| {
                        Ok(Annotation {
                            asset: asset(item.asset_id)?,
                            form: item.form,
                            note: match item.note {
                                Value::Null => None,
                                Value::String(value) => Some(value),
                                _ => return Err(Error::InvalidInput),
                            },
                        })
                    })
                    .collect::<Result<_>>()?;
                (
                    rev(&b.expected_rev)?,
                    Edit::Apply {
                        scope: rev(&b.scope_epoch)?,
                        catalog: rev(&b.catalog_rev)?,
                        batch: Batch::Annotations(rows),
                    },
                )
            }
            ("PUT", ["basket"]) => {
                let b: Basket = decode(body)?;
                (
                    rev(&b.expected_rev)?,
                    Edit::Basket(b.items.into_iter().map(asset).collect::<Result<_>>()?),
                )
            }
            ("PUT", ["favorites", key]) => {
                let b: Favorite = decode(body)?;
                (
                    rev(&b.expected_rev)?,
                    Edit::Favorite(asset(key.to_string())?, b.selected),
                )
            }
            ("PUT", ["corrections", key]) => {
                let b: Correction = decode(body)?;
                (
                    rev(&b.expected_rev)?,
                    Edit::Correct(
                        asset(key.to_string())?,
                        match b.note {
                            Value::Null => None,
                            Value::String(s) => Some(s),
                            _ => return Err(Error::InvalidInput),
                        },
                        b.form,
                    ),
                )
            }
            ("POST", ["projects", "file"]) => {
                let b: FileRequest = decode(body)?;
                if !self.library.as_ref().is_some_and(|l| l.imports.is_some()) {
                    return Err(Error::CapabilityDenied);
                }
                (
                    0,
                    Edit::SaveFile {
                        scene: id(b.scene_id)?,
                        entry: id(b.entry_id)?,
                        asset: asset(b.asset_id)?,
                        revision: rev(&b.revision)?,
                    },
                )
            }
            ("POST", ["scenes"]) => {
                let b: Draft = decode(body)?;
                let expected = rev(&b.expected_rev)?;
                let entries = b
                    .entries
                    .into_iter()
                    .map(|r| {
                        Ok(Entry {
                            id: id(r.entry_id)?,
                            asset: Some(asset(r.asset_id)?),
                            chosen: r.chosen,
                            note: r.note,
                        })
                    })
                    .collect::<Result<_>>()?;
                (
                    expected,
                    Edit::Save(Scene {
                        project_file: false,
                        id: id(b.scene_id)?,
                        revision: expected,
                        note: b.note,
                        title: b.title,
                        entries,
                    }),
                )
            }
            ("PATCH", ["scenes", key]) => {
                let b: Patch = decode(body)?;
                (
                    rev(&b.expected_rev)?,
                    Edit::Choose(
                        id(key.to_string())?,
                        b.edits
                            .into_iter()
                            .map(|e| Ok((id(e.entry_id)?, e.chosen)))
                            .collect::<Result<_>>()?,
                    ),
                )
            }
            _ => return Err(Error::InvalidInput),
        };
        if !identifier(op) {
            return Err(Error::InvalidInput);
        }
        if matches!(edit, Edit::Apply { .. })
            && let Some(lib) = &self.library
        {
            lib.verify_roots()?;
        }
        let scene = match &edit {
            Edit::SaveFile { scene, .. } => Some(scene.clone()),
            Edit::Save(s) => Some(s.id.clone()),
            Edit::Choose(s, _) => Some(s.clone()),
            _ => None,
        };
        let mut result = outcome(self.selection.change(op, &Command { expected, edit })?);
        if let Some(scene) = scene {
            result["sceneId"] = json!(scene);
        }
        Ok(result)
    }
}

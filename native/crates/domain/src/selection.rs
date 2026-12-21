use crate::{AssetId, Error, Result};
use std::collections::HashSet;

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Entry {
    pub id: String,
    pub asset: Option<AssetId>,
    pub chosen: bool,
    pub note: String,
}
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Scene {
    pub project_file: bool,
    pub id: String,
    pub title: String,
    pub note: String,
    pub revision: u64,
    pub entries: Vec<Entry>,
}
impl Scene {
    pub fn approved(&self, revision: u64) -> Result<Vec<AssetId>> {
        if revision != self.revision {
            return Err(Error::RevisionConflict);
        }
        let ids = self
            .entries
            .iter()
            .filter(|e| e.chosen)
            .map(|e| e.asset.clone().ok_or(Error::Blocked))
            .collect::<Result<Vec<_>>>()?;
        if ids.is_empty() {
            Err(Error::Blocked)
        } else {
            Ok(ids)
        }
    }
}

#[derive(Default, Debug, Clone)]
pub struct Board {
    pub seq: u64,
    pub scope: u64,
    pub catalog: u64,
    pub basket_rev: u64,
    pub basket: Vec<AssetId>,
    pub unavailable: usize,
    pub favorite_rev: u64,
    pub favorites: Vec<AssetId>,
    pub correction_rev: u64,
    pub corrections: Vec<(AssetId, String)>,
    pub scenes: Vec<Scene>,
}
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Shelf {
    Basket,
    Favorites,
}
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Slot {
    pub asset: AssetId,
    pub position: usize,
}
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Annotation {
    pub asset: AssetId,
    pub note: Option<String>,
    pub form: Option<String>,
}
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum Batch {
    Members {
        shelf: Shelf,
        insert: bool,
        members: Vec<Slot>,
    },
    Annotations(Vec<Annotation>),
}
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum Edit {
    Apply {
        scope: u64,
        catalog: u64,
        batch: Batch,
    },
    Basket(Vec<AssetId>),
    Favorite(AssetId, bool),
    Correct(AssetId, Option<String>, Option<String>),
    Save(Scene),
    SaveFile {
        scene: String,
        entry: String,
        asset: AssetId,
        revision: u64,
    },
    Choose(String, Vec<(String, bool)>),
}
#[derive(Debug)]
pub struct Command {
    pub expected: u64,
    pub edit: Edit,
}

pub struct Checked {
    edit: Edit,
    expected: u64,
    scope: u64,
}
impl Checked {
    pub fn edit(&self) -> &Edit {
        &self.edit
    }
    pub fn expected(&self) -> u64 {
        self.expected
    }
    pub fn scope(&self) -> u64 {
        self.scope
    }
}

fn unique<T: Eq + std::hash::Hash>(values: impl Iterator<Item = T>) -> bool {
    let mut seen = HashSet::new();
    values.into_iter().all(|v| seen.insert(v))
}
pub fn decide(board: &Board, cmd: &Command) -> Result<Checked> {
    let (current, edit) = match &cmd.edit {
        Edit::Apply {
            scope,
            catalog,
            batch,
        } => {
            if *scope != board.scope || *catalog != board.catalog {
                return Err(Error::ScopeChanged);
            }
            (batch_revision(board, batch)?, cmd.edit.clone())
        }
        Edit::Basket(ids) => {
            if ids.len() > 512 || !unique(ids.iter()) {
                return Err(Error::InvalidInput);
            }
            if board.unavailable > 0 {
                return Err(Error::Blocked);
            }
            (board.basket_rev, cmd.edit.clone())
        }
        Edit::Favorite(_, _) => (board.favorite_rev, cmd.edit.clone()),
        Edit::Correct(_, note, form) => {
            validate_annotation(note, form)?;
            (board.correction_rev, cmd.edit.clone())
        }
        Edit::SaveFile {
            scene,
            entry,
            revision,
            ..
        } => {
            if scene.is_empty()
                || entry.is_empty()
                || *revision == 0
                || board.scenes.iter().any(|s| s.id == *scene)
            {
                return Err(Error::RevisionConflict);
            }
            (0, cmd.edit.clone())
        }
        Edit::Save(scene) => {
            if scene.project_file
                || board
                    .scenes
                    .iter()
                    .any(|s| s.id == scene.id && s.project_file)
            {
                return Err(Error::Blocked);
            }
            if scene.title.trim().is_empty()
                || scene.title.len() > 128
                || scene.note.len() > 2048
                || scene.entries.is_empty()
                || scene.entries.len() > 512
                || scene
                    .entries
                    .iter()
                    .any(|e| e.note.len() > 1024 || e.asset.is_none())
                || !unique(scene.entries.iter().map(|e| &e.id))
                || !unique(scene.entries.iter().map(|e| &e.asset))
            {
                return Err(Error::InvalidInput);
            }
            let rev = board
                .scenes
                .iter()
                .find(|s| s.id == scene.id)
                .map_or(0, |s| s.revision);
            (rev, cmd.edit.clone())
        }
        Edit::Choose(scene_id, changes) => {
            let mut scene = board
                .scenes
                .iter()
                .find(|s| &s.id == scene_id)
                .cloned()
                .ok_or(Error::NotVisible)?;
            if scene.project_file {
                return Err(Error::Blocked);
            }
            if changes.is_empty() || !unique(changes.iter().map(|(id, _)| id)) {
                return Err(Error::InvalidInput);
            }
            for (id, chosen) in changes {
                let entry = scene
                    .entries
                    .iter_mut()
                    .find(|e| &e.id == id)
                    .ok_or(Error::NotVisible)?;
                if entry.asset.is_none() {
                    return Err(Error::Blocked);
                }
                entry.chosen = *chosen;
            }
            (
                scene.revision,
                Edit::Choose(scene_id.clone(), changes.clone()),
            )
        }
    };
    if current != cmd.expected {
        return Err(Error::RevisionConflict);
    }
    Ok(Checked {
        edit,
        expected: current,
        scope: board.scope,
    })
}

fn validate_annotation(note: &Option<String>, form: &Option<String>) -> Result<()> {
    if form
        .as_deref()
        .is_some_and(|f| !matches!(f, "part" | "whole" | "group" | "unknown"))
        || note
            .as_ref()
            .is_some_and(|n| n.trim().is_empty() || n.len() > 512)
    {
        return Err(Error::InvalidInput);
    }
    Ok(())
}
fn batch_revision(board: &Board, batch: &Batch) -> Result<u64> {
    match batch {
        Batch::Members {
            shelf,
            insert,
            members,
        } => {
            let (current, rev) = match shelf {
                Shelf::Basket => {
                    if board.unavailable != 0 {
                        return Err(Error::Blocked);
                    }
                    if *insert && board.basket.len().saturating_add(members.len()) > 512 {
                        return Err(Error::InvalidInput);
                    }
                    (&board.basket, board.basket_rev)
                }
                Shelf::Favorites => (&board.favorites, board.favorite_rev),
            };
            if members.is_empty()
                || members.len() > 512
                || !unique(members.iter().map(|s| &s.asset))
                || members.windows(2).any(|p| p[0].position >= p[1].position)
            {
                return Err(Error::InvalidInput);
            }
            let present: HashSet<_> = current.iter().collect();
            for (i, item) in members.iter().enumerate() {
                if *insert {
                    if present.contains(&item.asset) || item.position > current.len() + i {
                        return Err(Error::RevisionConflict);
                    }
                } else if current.get(item.position) != Some(&item.asset) {
                    return Err(Error::RevisionConflict);
                }
            }
            Ok(rev)
        }
        Batch::Annotations(rows) => {
            if rows.is_empty() || rows.len() > 512 || !unique(rows.iter().map(|r| &r.asset)) {
                return Err(Error::InvalidInput);
            }
            for item in rows {
                validate_annotation(&item.note, &item.form)?;
            }
            Ok(board.correction_rev)
        }
    }
}

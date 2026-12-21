use crate::{AssetId, Revision, SourceId};

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum SourceState {
    Active,
    Offline,
    Disabled,
    Review,
}

#[derive(Clone, Debug, Eq, PartialEq)]
pub struct Asset {
    pub id: AssetId,
    pub source: SourceId,
    pub key: String,
    pub name: String,
    pub kind: String,
    pub form: String,
    pub components: Option<u32>,
    pub variant: Option<u64>,
    pub height_mm: Option<u32>,
    pub evidence: Vec<u8>,
    pub rev: Revision,
}

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub enum SearchMode {
    #[default]
    Raw,
    Documents,
    Pictures,
    Reciprocal,
    Fast,
    Deep,
}
impl SearchMode {
    pub fn assessed(self) -> bool {
        matches!(self, Self::Fast | Self::Deep)
    }
}
#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct ScopeSpec {
    pub objects_only: bool,
    pub sources: Vec<SourceId>,
    /// None means all packs; an explicitly empty set never widens a query.
    pub packs: Option<Vec<(String, u64)>>,
    pub name: String,
    pub kind: Option<String>,
    pub max_height_mm: Option<u32>,
    pub height_exclusive: bool,
    pub require_known: bool,
    pub exclude_parts: bool,
    pub unknown_exclusion: bool,
    pub folder: Option<String>,
    pub ids: Option<Vec<AssetId>>,
    pub description: bool,
    pub excluded: std::collections::BTreeSet<AssetId>,
    pub mode: SearchMode,
    pub reference: Option<crate::binding::Digest>,
    /// An independent, explicitly supplied negative example. Never extracted from the query.
    pub without: String,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Visibility {
    Included,
    Unknown,
    Excluded,
    TooTall,
}

pub fn selection_item(key: &str, kind: &str) -> bool {
    matches!(kind, "staticMesh" | "blueprint" | "model" | "image")
        && !key
            .rsplit_once('.')
            .is_some_and(|(_, e)| e.eq_ignore_ascii_case("umap"))
}
pub fn directory_key(path: &str) -> bool {
    path.len() <= 131072
        && !path.contains(['\\', ':', '\0'])
        && path
            .strip_suffix('/')
            .is_some_and(|s| s.split('/').all(|part| !matches!(part, "" | "." | "..")))
}
impl ScopeSpec {
    pub fn visibility(
        &self,
        a: &Asset,
        source: SourceState,
        available: bool,
        masked: bool,
    ) -> Visibility {
        use Visibility::*;
        if (self.objects_only && !selection_item(&a.key, &a.kind))
            || source != SourceState::Active
            || !available
            || masked
            || (!self.sources.is_empty() && !self.sources.contains(&a.source))
            || self.excluded.contains(&a.id)
            || self.ids.as_ref().is_some_and(|v| !v.contains(&a.id))
            || self.folder.as_ref().is_some_and(|s| !a.key.starts_with(s))
            || (self.exclude_parts && a.form == "part")
            || self.kind.as_ref().is_some_and(|k| *k != a.kind)
            || (!self.name.is_empty()
                && !a.name.to_lowercase().contains(&self.name.to_lowercase())
                && !a.key.to_lowercase().contains(&self.name.to_lowercase()))
        {
            return Excluded;
        }
        if self.unknown_exclusion || (self.exclude_parts && a.form == "unknown") {
            return Unknown;
        }
        match (a.height_mm, self.max_height_mm) {
            (None, _) if self.require_known || self.max_height_mm.is_some() => Unknown,
            (Some(h), Some(max)) if h > max || (self.height_exclusive && h == max) => TooTall,
            _ => Included,
        }
    }
}

//! Static evidence is descriptive. No package path by itself grants permission to deploy.
use std::collections::{BTreeMap, BTreeSet};

#[derive(Debug, Clone, Default, PartialEq, Eq)]
pub struct Metadata {
    pub engine: String,
    pub ue4: i32,
    pub ue5: i32,
    pub raw: String,
    pub names: u32,
    pub imports: u32,
    pub exports: u32,
    pub registrations: u32,
    pub registered: String,
    pub exported: String,
    pub components: u32,
    pub scripts: bool,
    pub status: String,
    pub candidate: String,
    pub mount: String,
    pub hard: BTreeSet<String>,
    pub soft: BTreeSet<String>,
    pub mesh_refs: BTreeSet<String>,
    pub tags: BTreeMap<String, String>,
}

pub fn package_path(path: &str) -> bool {
    path.starts_with('/')
        && path.matches('/').count() >= 2
        && path[1..].split('/').all(|p| {
            !p.is_empty()
                && !p.contains(['.', '\\', ':', '<', '>', '"', '|', '*', '?'])
                && !p.chars().any(char::is_control)
        })
}

impl Metadata {
    pub fn resolve(&mut self, key: &str, root_name: &str, layout: &str) {
        self.candidate.clear();
        self.mount = "unknown".into();
        let Some((base, _)) = key.rsplit_once('.') else {
            return;
        };
        let segments = base.split('/').collect::<Vec<_>>();
        let mut roots = segments
            .iter()
            .enumerate()
            .filter(|(_, s)| s.eq_ignore_ascii_case("Content"))
            .map(|(i, _)| i + 1)
            .collect::<Vec<_>>();
        if root_name.eq_ignore_ascii_case("Content") {
            roots.insert(0, 0);
        }
        let mut choices = BTreeSet::new();
        for &n in &roots {
            if n >= segments.len() {
                continue;
            }
            let mount = if n >= 3
                && segments[..n - 2]
                    .iter()
                    .any(|part| part.eq_ignore_ascii_case("Plugins"))
            {
                segments[n - 2]
            } else if n == 1 && layout == "plugin" {
                root_name
            } else {
                "Game"
            };
            let path = format!("/{mount}/{}", segments[n..].join("/"));
            if package_path(&path) {
                choices.insert(path);
            }
        }
        if let Some(known) = choices.iter().find(|s| s.eq_ignore_ascii_case(&self.raw)) {
            self.candidate = known.clone();
            self.mount = "matched".into();
        } else if choices.len() == 1 {
            self.candidate = choices.pop_first().unwrap_or_default();
            self.mount = if self.raw.is_empty() || self.raw.eq_ignore_ascii_case("None") {
                "relative"
            } else {
                "conflict"
            }
            .into();
        } else if choices.len() > 1 {
            self.mount = "ambiguous".into();
        } else if package_path(&self.raw) {
            self.candidate = self.raw.clone();
            self.mount = "declared".into();
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn roots_are_candidates() {
        let mut m = Metadata {
            raw: "None".into(),
            ..Default::default()
        };
        m.resolve("City/Lamp.uasset", "Content", "content");
        assert_eq!((&*m.candidate, &*m.mount), ("/Game/City/Lamp", "relative"));
        m.resolve("Plugins/Shared/Content/City/Lamp.uasset", "Game", "project");
        assert_eq!(m.candidate, "/Shared/City/Lamp");
        m.resolve("Content/City/Lamp.uasset", "Addon", "plugin");
        assert_eq!(m.candidate, "/Addon/City/Lamp");
        m.resolve("Content/Nested/Content/Lamp.uasset", "Loose", "loose");
        assert_eq!(m.mount, "ambiguous");
        m.raw = "/Game/Lamp".into();
        m.resolve("Content/Nested/Content/Lamp.uasset", "Loose", "loose");
        assert_eq!(m.mount, "matched");
        m.resolve("Content/Other.uasset", "Loose", "loose");
        assert_eq!(m.mount, "conflict");
        assert!(!package_path("/Game/../Private"));
    }
}

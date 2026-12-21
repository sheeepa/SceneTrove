//! Presentation boundaries are independent of source permissions and physical mounts.
use std::collections::{BTreeMap, BTreeSet};

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Root {
    /// Source-relative directory with trailing slash, empty for the selected folder.
    pub prefix: String,
    pub physical: String,
    pub label: String,
    pub reason: &'static str,
    pub uncertain: bool,
}

pub fn parent(key: &str) -> &str {
    key.rfind('/').map_or("", |i| &key[..=i])
}
pub fn enclosing(folder: &str) -> &str {
    parent(folder.trim_end_matches('/'))
}
pub fn leaf(folder: &str) -> &str {
    folder
        .trim_end_matches('/')
        .rsplit('/')
        .next()
        .unwrap_or("")
}
fn collection(s: &str) -> bool {
    matches!(
        s.to_ascii_lowercase().as_str(),
        "meshes"
            | "staticmeshes"
            | "staticmesh"
            | "mesh"
            | "models"
            | "materials"
            | "textures"
            | "material"
            | "texture"
            | "blueprints"
            | "maps"
            | "map"
            | "animations"
            | "fx"
            | "particles"
            | "audio"
            | "sounds"
            | "geometry"
            | "levels"
            | "ui"
            | "vfx"
            | "props"
            | "sm"
    )
}
fn content(folder: &str) -> bool {
    leaf(folder).eq_ignore_ascii_case("Content")
}

#[derive(Default)]
pub struct Tree {
    source: String,
    descriptors: BTreeMap<String, &'static str>,
    // Content directories which enclose another evidenced Content root.
    wrappers: BTreeSet<String>,
    boundaries: BTreeSet<String>,
    groups: BTreeSet<String>,
}
impl Tree {
    pub fn new(name: &str) -> Self {
        Self {
            source: name.to_owned(),
            ..Self::default()
        }
    }
    pub fn descriptor(&mut self, key: &str, kind: &str) {
        let reason = match kind {
            "project" => "project",
            "plugin" => "plugin",
            _ => "ambiguous",
        };
        self.descriptors
            .entry(parent(key).to_owned())
            .and_modify(|r| *r = "ambiguous")
            .or_insert(reason);
    }
    pub fn observe(&mut self, key: &str) {
        let mut dir = parent(key);
        let mut inside = false;
        while !dir.is_empty() {
            let above = enclosing(dir);
            if content(dir) {
                if inside {
                    self.wrappers.insert(dir.to_string());
                }
                self.boundaries.insert(dir.to_string());
                inside = true;
            }
            if collection(leaf(dir)) {
                self.groups.insert(above.to_string());
            }
            dir = above;
        }
    }
    fn root(&self, dir: &str, reason: &'static str, uncertain: bool) -> Root {
        let mut label = dir;
        while content(label) {
            label = enclosing(label);
        }
        let name = if label.is_empty() {
            &self.source
        } else {
            leaf(label)
        };
        Root {
            prefix: dir.into(),
            physical: dir.into(),
            label: name.into(),
            reason,
            uncertain,
        }
    }
    /// Prefer a descriptor over incidental Content folders inside an existing project.
    /// An embedded plugin with its own descriptor is a separate physical mount.
    pub fn resolve(&self, key: &str) -> Root {
        let mut dir = parent(key);
        let mut nearest = None;
        let mut declared = None;
        let mut grouped = None;
        let mut top = "";
        let mut loose_root = false;
        while !dir.is_empty() {
            let above = enclosing(dir);
            if content(dir) {
                nearest.get_or_insert(dir);
                if let Some(&kind) = self.descriptors.get(above) {
                    if kind == "plugin" {
                        return self.root(dir, kind, false);
                    }
                    if kind == "ambiguous" {
                        return self.root(dir, kind, true);
                    }
                    if declared.replace(dir).is_some() {
                        return self.root(nearest.unwrap_or(dir), "ambiguous", true);
                    }
                }
            }
            if self.groups.contains(dir) {
                grouped = Some(dir)
            }
            if collection(leaf(dir)) && above.is_empty() {
                loose_root = true;
            }
            top = dir;
            dir = above;
        }
        if let Some(root) = declared {
            return self.root(root, "project", false);
        }
        if let Some(root) = nearest {
            let pending = self.wrappers.contains(root);
            return self.root(root, if pending { "mixed" } else { "content" }, pending);
        }
        if self.source.eq_ignore_ascii_case("Content") {
            let mixed = !self.boundaries.is_empty();
            return self.root("", if mixed { "mixed" } else { "content" }, mixed);
        }
        let chosen = grouped.unwrap_or(if loose_root { "" } else { top });
        let mixed = self
            .boundaries
            .range(chosen.to_owned()..)
            .next()
            .is_some_and(|k| k.starts_with(chosen));
        let pending = mixed
            || self.descriptors.contains_key(chosen)
            || (grouped.is_none() && !loose_root && !top.is_empty() && top != parent(key));
        self.root(chosen, if pending { "mixed" } else { "loose" }, pending)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn boundaries_are_exclusive_and_evidence_based() {
        let mut t = Tree::new("Library");
        let files = [
            "Buildings/Castle/Content/Meshes/X.uasset",
            "Buildings/Castle/Content/Textures/Y.uasset",
            "Forest/Content/Content/Props/A.uasset",
            "Content/Wrapped/Content/M.uasset",
            "Content/Direct.uasset",
            "Market/Models/Food/F.uasset",
            "Market/Textures/F.uasset",
            "Shelf/Table/Content/x.uasset",
            "Shelf/Spare.uasset",
            "root.uasset",
        ];
        for key in files.iter().rev() {
            t.observe(key)
        }
        assert_eq!(t.resolve(files[0]), t.resolve(files[1]));
        assert_eq!(t.resolve(files[0]).label, "Castle");
        assert_eq!(t.resolve(files[2]).label, "Forest");
        assert_eq!(t.resolve(files[3]).prefix, "Content/Wrapped/Content/");
        assert!(t.resolve(files[4]).uncertain);
        assert_eq!(t.resolve(files[5]), t.resolve(files[6]));
        assert_eq!(t.resolve(files[5]).prefix, "Market/");
        assert!(t.resolve(files[8]).uncertain && t.resolve(files[9]).uncertain);
    }
    #[test]
    fn explicit_mount_and_plugin_win() {
        let mut t = Tree::new("Decor");
        t.descriptor("House.uproject", "project");
        t.descriptor("Plugins/Glass/Glass.uplugin", "plugin");
        let a = "Content/Design/Content/Chair.uasset";
        t.observe(a);
        assert_eq!(t.resolve(a).prefix, "Content/");
        assert_eq!(
            t.resolve("Plugins/Glass/Content/Any.uasset").reason,
            "plugin"
        );
        t.descriptor("Clash.uproject", "project");
        assert!(t.resolve(a).uncertain);
        assert_eq!(Tree::new("Content").resolve("Props/x.uasset").prefix, "");
    }
}

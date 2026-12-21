//! The directory projection holds only one level and its recursive counts.
use crate::catalog::Version;
use shijing_domain::{SourceId, catalog::selection_item};
use std::collections::BTreeMap;

#[derive(Debug, PartialEq, Eq)]
pub struct Node {
    pub source: SourceId,
    pub name: String,
    pub path: Option<String>,
    pub count: usize,
    pub children: bool,
}
pub struct Level {
    pub version: Version,
    pub nodes: Vec<Node>,
}
pub struct Projection<'a> {
    source: Option<&'a SourceId>,
    parent: &'a str,
    objects: bool,
    rows: BTreeMap<(String, String), Node>,
}
impl<'a> Projection<'a> {
    pub fn new(source: Option<&'a SourceId>, parent: &'a str, objects: bool) -> Self {
        Self {
            source,
            parent,
            objects,
            rows: BTreeMap::new(),
        }
    }
    pub fn file(&mut self, src: &str, key: &str, kind: &str) {
        if !self.objects || selection_item(key, kind) {
            self.add(src, key, true)
        }
    }
    pub fn folder(&mut self, src: &str, key: &str) {
        if !self.objects {
            self.add(src, key, false)
        }
    }
    fn add(&mut self, src: &str, key: &str, file: bool) {
        let (name, path, children) = if let Some(id) = self.source {
            if id.0 != src {
                return;
            }
            let Some((part, rest)) = key
                .strip_prefix(self.parent)
                .and_then(|r| r.split_once('/'))
            else {
                return;
            };
            if part.is_empty() {
                return;
            }
            (
                part,
                Some(format!("{}{part}/", self.parent)),
                rest.contains('/'),
            )
        } else {
            (src, None, key.contains('/'))
        };
        let row = self
            .rows
            .entry((src.into(), name.into()))
            .or_insert_with(|| Node {
                source: SourceId(src.into()),
                name: name.into(),
                path,
                count: 0,
                children: false,
            });
        row.count += usize::from(file);
        row.children |= children;
    }
    pub fn finish(self, version: Version) -> Level {
        Level {
            version,
            nodes: self.rows.into_values().collect(),
        }
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn direct_only_with_consistent_view() {
        let s = SourceId("A".into());
        for objects in [true, false] {
            let mut p = Projection::new(Some(&s), "Set/", objects);
            p.file("B", "Set/f/x", "staticMesh");
            p.file("A", "Set2/g/y", "staticMesh");
            p.file("A", "Set/h/x", "staticMesh");
            p.file("A", "Set/h/i/yy", "blueprint");
            p.file("A", "Set/h/a.umap", "unknown");
            p.folder("A", "Set/empty/");
            let mut nodes = p
                .finish(Version {
                    scope: 0,
                    sequence: 0,
                    catalog: 0,
                })
                .nodes;
            assert_eq!(nodes.len(), if objects { 1 } else { 2 });
            let h = nodes.pop().unwrap();
            assert!(h.children && h.path.as_deref() == Some("Set/h/"));
            assert_eq!(h.count, if objects { 2 } else { 3 })
        }
    }
}

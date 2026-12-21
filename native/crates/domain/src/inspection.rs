//! Read-only project evidence. These types cannot authorize a publication.
use crate::{
    Error, Result,
    library::Origin,
    object::class_path,
    packages::Metadata,
    transfer::{Class, Edge, Package, Parts},
};
use std::collections::BTreeMap;

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Descriptor {
    pub name: String,
    pub origin: Origin,
    pub content: String,
    pub digest: [u8; 32],
    pub engine: (u8, u8),
    pub plugins: BTreeMap<String, bool>,
    pub modules: Vec<String>,
}
pub fn engine_version(value: &str) -> Result<(u8, u8)> {
    let parts: Vec<_> = value.split('.').collect();
    if !(2..=3).contains(&parts.len())
        || parts
            .iter()
            .any(|s| s.is_empty() || !s.bytes().all(|c| c.is_ascii_digit()) || s.len() > 3)
    {
        return Err(Error::InvalidInput);
    }
    let major = parts[0].parse::<u8>().map_err(|_| Error::InvalidInput)?;
    let minor = parts[1].parse::<u8>().map_err(|_| Error::InvalidInput)?;
    if !matches!((major, minor), (4, 0..=27) | (5, 0..=9)) {
        return Err(Error::Blocked);
    }
    Ok((major, minor))
}
pub fn safe_component(name: &str) -> bool {
    let base = name
        .split('.')
        .next()
        .unwrap_or_default()
        .to_ascii_uppercase();
    !name.is_empty()
        && name.len() <= 255
        && name.chars().all(|c| c.is_alphanumeric() || c == '_')
        && !matches!(&*base, "CON" | "NUL" | "AUX" | "PRN")
        && !["COM", "LPT"].iter().any(|p| {
            base.strip_prefix(p).is_some_and(|s| {
                s.chars().count() == 1
                    && matches!(s.chars().next(), Some('0'..='9' | '¹' | '²' | '³'))
            })
        })
}
pub fn game_path(name: &str) -> bool {
    name.strip_prefix("/Game/")
        .is_some_and(|s| name.len() <= 512 && s.split('/').all(safe_component))
}
fn asset_class(m: &Metadata) -> Class {
    if m.status != "matched" {
        return Class::Unknown;
    }
    match m.classification() {
        "staticMesh" => Class::StaticMesh,
        "texture" => Class::Texture,
        "material" => Class::Material,
        "blueprint" | "blueprintClass"
            if m.tags
                .get("BlueprintType")
                .is_some_and(|v| v == "BPTYPE_Normal") =>
        {
            let attr = |key: &str| m.tags.get(key).and_then(|v| class_path(v));
            let base = attr("NativeParentClass")
                .and_then(|s| s.strip_prefix("/Script/Engine."))
                .unwrap_or_default();
            let parent = match attr("ParentClass") {
                Some(n) if Some(n) == attr("NativeParentClass") => None,
                Some(n) if n.starts_with("/Game/") => match n.split_once('.') {
                    Some((path, name)) if name.ends_with("_C") && game_path(path) => {
                        Some(path.to_owned())
                    }
                    _ => return Class::Unknown,
                },
                _ => return Class::Unknown,
            };
            Class::Actor {
                generated: attr("GeneratedClass").unwrap_or_default().to_owned(),
                parent,
                base: base.into(),
            }
        }
        "other"
            if matches!(
                m.exported.as_str(),
                "PhysicsAsset" | "UserDefinedEnum" | "UserDefinedStruct"
            ) =>
        {
            Class::Standalone {
                registered: m.registrations == 1,
            }
        }
        "map" | "levelObject" | "other" | "unverified" | "redirector" | "blueprintClass" => {
            Class::Unknown
        }
        _ => Class::Standalone {
            registered: m.registrations > 0,
        },
    }
}

pub fn describe(m: &Metadata, parts: Parts) -> Package {
    let mut modules = vec![];
    let mut edges = vec![];
    for (kind, links) in [(Edge::Hard, &m.hard), (Edge::Soft, &m.soft)] {
        for name in links {
            if let Some(s) = name.strip_prefix("/Script/") {
                modules.push(s.to_owned());
            } else if !name.starts_with("/Engine/") {
                edges.push((kind, name.clone()));
            }
        }
    }
    Package {
        tag: m.candidate.clone(),
        class: asset_class(m),
        parts,
        complete: m.status == "matched" && matches!(m.mount.as_str(), "relative" | "matched"),
        edges,
        modules,
        engine: engine_version(&m.engine).unwrap_or_default(),
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn descriptor_versions_and_mounts_are_strict() {
        assert_eq!(engine_version("5.8.0"), Ok((5, 8)));
        assert_eq!(engine_version("4.21"), Ok((4, 21)));
        for bad in ["", "5.10", "5", "5.0.0.0", "5.1+x", "5.-1", "guid", "6.0"] {
            assert!(engine_version(bad).is_err());
        }
        assert!(game_path("/Game/中文/模型_1"));
        for path in [
            "/Game/a.b",
            "/Game/../a",
            "/Game/NUL",
            "/Game/COM1",
            "/Game/lpt²",
            "/Plugin/A",
            "/Game/a:b",
            "/Game/a\\b",
            "/Game/",
        ] {
            assert!(!game_path(path))
        }
    }
}

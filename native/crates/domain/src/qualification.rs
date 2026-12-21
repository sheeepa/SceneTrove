//! Class and dependency policy for the isolated, explicitly measured editor build.
use crate::{
    Error, Result,
    object::class_path,
    packages::Metadata,
    transfer::{Class, Package, verifiable_module},
};

pub fn class_allowed(kind: &str) -> bool {
    matches!(
        kind,
        "StaticMesh"
            | "Blueprint"
            | "Material"
            | "MaterialInstanceConstant"
            | "MaterialFunction"
            | "MaterialParameterCollection"
            | "Texture2D"
            | "TextureCube"
            | "Skeleton"
            | "SkeletalMesh"
            | "PhysicsAsset"
            | "AnimSequence"
            | "UserDefinedStruct"
            | "UserDefinedEnum"
    )
}

/// These are independent project files, never scene objects, parts, or search candidates.
pub fn file_entry(kind: &str, class: &str) -> bool {
    class_allowed(class)
        && matches!(
            (kind, class),
            ("texture", "Texture2D" | "TextureCube")
                | (
                    "material",
                    "Material"
                        | "MaterialInstanceConstant"
                        | "MaterialFunction"
                        | "MaterialParameterCollection"
                )
                | ("skeleton", "Skeleton")
                | ("skeletalMesh", "SkeletalMesh")
                | ("animation", "AnimSequence")
                | ("other", "PhysicsAsset")
        )
}

/// Static-only accepts an ordinary UE5 StaticMesh chain. Other classes may only proceed
/// with an additional live, matching type/parent/slot observation.
pub fn inspect(m: &Metadata, p: &Package, entry: bool) -> Result<bool> {
    if m.status != "matched"
        || m.registrations != 1
        || !class_allowed(&m.exported)
        || (m.registered != m.exported && m.registered != format!("/Script/Engine.{}", m.exported))
        || !["Engine", "CoreUObject"]
            .iter()
            .all(|s| p.modules.iter().any(|v| v == s))
        || p.modules.iter().any(|s| !verifiable_module(s))
        || p.tag != m.candidate
        || !p.complete
        || matches!(p.class, Class::Unknown)
    {
        return Err(Error::Blocked);
    }
    if m.exported == "Blueprint" {
        if !matches!(p.class, Class::Actor { .. })
            || m.tags.get("BlueprintType").map(String::as_str) != Some("BPTYPE_Normal")
            || m.tags.get("GeneratedClass").and_then(|s| class_path(s))
                != Some(&format!(
                    "{}.{}_C",
                    m.candidate,
                    m.candidate.rsplit('/').next().ok_or(Error::Blocked)?
                ))
        {
            return Err(Error::Blocked);
        }
        if let Class::Actor {
            parent: Some(ref parent),
            ..
        } = p.class
        {
            let expected = format!(
                "{parent}.{}_C",
                parent.rsplit('/').next().ok_or(Error::Blocked)?
            );
            if m.tags.get("ParentClass").and_then(|s| class_path(s)) != Some(&expected) {
                return Err(Error::Blocked);
            }
        }
        return Ok(true);
    }
    if m.exported == "StaticMesh" && !matches!(p.class, Class::StaticMesh) {
        return Err(Error::Blocked);
    }
    Ok(p.engine.0 != 5
        || (entry && !matches!(p.class, Class::StaticMesh))
        || !matches!(
            m.exported.as_str(),
            "StaticMesh"
                | "Material"
                | "MaterialInstanceConstant"
                | "MaterialFunction"
                | "MaterialParameterCollection"
                | "Texture2D"
                | "TextureCube"
        )
        || p.modules.iter().any(|s| {
            !matches!(
                s.as_str(),
                "Engine" | "CoreUObject" | "UnrealEd" | "NavigationSystem"
            )
        }))
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn registered_class_is_not_a_module_or_version_waiver() {
        use crate::inspection::describe;
        let mut m = Metadata {
            engine: "5.1.0".into(),
            candidate: "/Game/A".into(),
            mount: "matched".into(),
            exported: "StaticMesh".into(),
            registered: "StaticMesh".into(),
            status: "matched".into(),
            registrations: 1,
            hard: [
                "/Script/Engine".into(),
                "/Script/CoreUObject".into(),
                "/Script/NavigationSystem".into(),
            ]
            .into(),
            ..Default::default()
        };
        let qualifies = |m: &Metadata| inspect(m, &describe(m, Default::default()), true);
        assert_eq!(qualifies(&m), Ok(false));
        m.registered = "Wrong".into();
        assert_eq!(qualifies(&m), Err(Error::Blocked));
        m.registered = m.exported.clone();
        m.soft.insert("/Script/CustomGame".into());
        assert_eq!(qualifies(&m), Err(Error::Blocked));
        m.soft.clear();
        m.engine = "4.21.2".into();
        assert_eq!(qualifies(&m), Ok(true));
        m.exported = "ParticleSystem".into();
        m.registered = m.exported.clone();
        assert_eq!(qualifies(&m), Err(Error::Blocked));
    }
}

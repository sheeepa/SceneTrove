//! File class, placement evidence and user-confirmed form are separate judgements.
use crate::packages::Metadata;
pub fn class_path(value: &str) -> Option<&str> {
    if let Some((prefix, tail)) = value.split_once('\'') {
        if !matches!(
            prefix,
            "Class"
                | "/Script/CoreUObject.Class"
                | "BlueprintGeneratedClass"
                | "/Script/Engine.BlueprintGeneratedClass"
        ) {
            return None;
        }
        let path = tail.strip_suffix('\'')?;
        (!path.contains('\'') && path.starts_with('/')).then_some(path)
    } else {
        value.starts_with('/').then_some(value)
    }
}
impl Metadata {
    pub fn classification(&self) -> &'static str {
        if self.status == "levelOwned" {
            return "levelObject";
        }
        if self.status != "matched" {
            return "unverified";
        }
        match self.exported.as_str() {
            "StaticMesh" => "staticMesh",
            "Blueprint" if self.composition() => "blueprint",
            "Blueprint" => "blueprintClass",
            "World" => "map",
            "Material"
            | "MaterialInstance"
            | "MaterialInstanceConstant"
            | "MaterialFunction"
            | "MaterialFunctionMaterialLayer"
            | "MaterialFunctionMaterialLayerInstance"
            | "MaterialParameterCollection" => "material",
            "Texture"
            | "TextureCube"
            | "Texture2D"
            | "Texture2DArray"
            | "TextureRenderTarget2D"
            | "RuntimeVirtualTexture" => "texture",
            "Skeleton" => "skeleton",
            "SkeletalMesh" => "skeletalMesh",
            "AnimSequence" | "AnimMontage" | "BlendSpace" | "BlendSpace1D" | "AnimBlueprint"
            | "PoseAsset" => "animation",
            "ObjectRedirector" => "redirector",
            _ => "other",
        }
    }
    pub fn composition(&self) -> bool {
        let path = |k: &str| self.tags.get(k).and_then(|s| class_path(s));
        self.exported == "Blueprint"
            && self.status == "matched"
            && self.components >= 2
            && self
                .tags
                .get("BlueprintType")
                .is_some_and(|s| s == "BPTYPE_Normal")
            && matches!(
                path("NativeParentClass"),
                Some("/Script/Engine.Actor" | "/Script/Engine.StaticMeshActor")
            )
            && path("ParentClass").is_some()
            && path("GeneratedClass").is_some_and(|s| s.ends_with("_C"))
            && !self.mesh_refs.is_empty()
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    use crate::catalog::selection_item;
    #[test]
    fn components_do_not_prove_completeness() {
        let mut m = Metadata {
            exported: "Blueprint".into(),
            status: "matched".into(),
            components: 3,
            ..Default::default()
        };
        assert!(!selection_item("x", m.classification()));
        for (key, value) in [
            ("ParentClass", "Class'/Script/Engine.Actor'"),
            ("NativeParentClass", "/Script/Engine.Actor"),
            ("BlueprintType", "BPTYPE_Normal"),
            ("GeneratedClass", "BlueprintGeneratedClass'/Game/X.X_C'"),
        ] {
            m.tags.insert(key.into(), value.into());
        }
        assert!(!m.composition());
        m.mesh_refs.insert("/Game/Mesh".into());
        assert!(m.composition());
        m.components = 1;
        assert!(!m.composition());
        m.exported = "SkeletalMesh".into();
        assert_eq!(m.classification(), "skeletalMesh");
        assert!(!selection_item("static.uasset", m.classification()));
        m.status = "classConflict".into();
        m.exported = "StaticMesh".into();
        assert_eq!(m.classification(), "unverified");
    }
}

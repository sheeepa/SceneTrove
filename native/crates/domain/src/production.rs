//! A preset describes a project; choices, permissions and output locations are run inputs.
use crate::{
    AssetId, Error, Result,
    catalog::Asset,
    inspection::{engine_version, game_path, safe_component},
    provenance::{Rights, Stamp},
    representation::{Facts, Format},
};
use std::collections::HashSet;

pub const PROCESSOR: u32 = 1;
pub const MAX_ITEMS: usize = 32;
pub const MAX_BYTES: u64 = 128 << 20;
pub const USES: [&str; 9] = [
    "baseColor",
    "normal",
    "roughness",
    "smoothness",
    "metallic",
    "occlusion",
    "height",
    "opacity",
    "orm",
];
pub const TEXTURE_PARAMS: [&str; 9] = [
    "BaseColor",
    "Normal",
    "Roughness",
    "Smoothness",
    "Metallic",
    "AO",
    "Height",
    "Opacity",
    "ORM",
];
pub const ACCEPT: [&str; 10] = [
    "ue", "glTF", "GLB", "OBJ", "FBX", "PNG", "JPEG", "TGA", "EXR", "HDR",
];

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Recipe {
    pub host: u32,
    pub label: String,
    pub engine: String,
    pub units: String,
    pub axis: String,
    pub root: String,
    pub naming: String,
    pub variant: String,
    pub number: bool,
    pub allowed: Vec<String>,
    pub master: String,
    pub params: [String; 9],
    pub max_mm: u32,
    pub max_triangles: u32,
    pub max_slots: u32,
    pub max_edge: u32,
    pub normal: String,
    pub layout: String,
    pub exception: String,
    pub steps: Vec<String>,
}
impl Default for Recipe {
    fn default() -> Self {
        Self {
            host: PROCESSOR,
            label: "Studio".into(),
            engine: "5.9".into(),
            units: "cm".into(),
            axis: "Z+".into(),
            root: "new-copy".into(),
            naming: "typed".into(),
            variant: String::new(),
            number: true,
            allowed: ACCEPT.map(str::to_owned).to_vec(),
            master: "/Game/Materials/M_Surface".into(),
            params: TEXTURE_PARAMS.map(str::to_owned),
            max_mm: 5000,
            max_triangles: 150000,
            max_slots: 8,
            max_edge: 4096,
            normal: "keep".into(),
            layout: "ORM".into(),
            exception: String::new(),
            steps: ["review", "channels", "names", "references", "publish"]
                .map(str::to_owned)
                .to_vec(),
        }
    }
}
impl Recipe {
    pub fn validate(&self) -> Result<()> {
        let distinct = |items: &[String]| {
            items
                .iter()
                .map(|v| v.to_lowercase())
                .collect::<HashSet<_>>()
                .len()
                == items.len()
        };
        if self.host != PROCESSOR
            || self.label.trim().is_empty()
            || self.label.chars().count() > 64
            || self.label.chars().any(char::is_control)
            || engine_version(&self.engine).is_err()
            || self.units != "cm"
            || self.axis != "Z+"
            || self.root != "new-copy"
            || !matches!(self.naming.as_str(), "typed" | "keep")
            || (!self.variant.is_empty() && !safe_stem(&self.variant))
            || self.allowed.is_empty()
            || !distinct(&self.allowed)
            || self.allowed.iter().any(|s| !ACCEPT.contains(&s.as_str()))
            || !game_path(&self.master)
            || self
                .params
                .iter()
                .any(|s| !safe_component(s) || s.len() > 80)
            || !distinct(&self.params)
            || !(1..=100_000_000).contains(&self.max_mm)
            || self.max_triangles == 0
            || self.max_triangles > 500_000_000
            || !(1..=4096).contains(&self.max_slots)
            || !(1..=16384).contains(&self.max_edge)
            || !matches!(self.normal.as_str(), "keep" | "DX" | "GL")
            || !matches!(self.layout.as_str(), "ORM" | "RMA" | "MRA")
            || self.exception.chars().count() > 240
            || self.exception.chars().any(char::is_control)
            || !matches!(self.steps.as_slice(),[a,b,c,d,e] if a=="review" && b=="channels" && c=="names" && d=="references" && e=="publish")
        {
            return Err(Error::InvalidInput);
        }
        Ok(())
    }
}
#[derive(Clone)]
pub struct Preset {
    pub id: String,
    pub revision: u64,
    pub document: String,
    pub created: u64,
}
#[derive(Clone, Debug, Eq, PartialEq)]
pub struct Pick {
    pub id: AssetId,
    pub revision: u64,
    pub stem: String,
    pub usage: String,
    pub skip: bool,
}
#[derive(Clone, Debug, Eq, PartialEq)]
pub struct Context {
    pub stamp: Stamp,
    pub preset: String,
    pub revision: u64,
    pub scene: String,
    pub scene_revision: u64,
    pub picks: Vec<Pick>,
}
impl Context {
    pub fn validate(&self) -> Result<()> {
        let mut seen = HashSet::new();
        if self.picks.is_empty()
            || self.picks.len() > MAX_ITEMS
            || self.picks.iter().any(|p| {
                !seen.insert(&p.id)
                    || p.revision == 0
                    || p.stem.len() > 512
                    || (!p.usage.is_empty() && !USES.contains(&p.usage.as_str()))
            })
            || self.scene.is_empty() != (self.scene_revision == 0)
        {
            return Err(Error::InvalidInput);
        }
        Ok(())
    }
}

pub fn safe_stem(s: &str) -> bool {
    !s.is_empty()
        && s.encode_utf16().count() <= 100
        && s.len() <= 240
        && s.trim() == s
        && !s.ends_with('.')
        && s.chars()
            .all(|c| c.is_alphanumeric() || matches!(c, '-' | '_' | ' '))
        && safe_component(&s.replace(['-', ' '], "_"))
}
pub fn safe_filename(s: &str) -> bool {
    s.rsplit_once('.').is_some_and(|(stem, ext)| {
        safe_stem(stem)
            && matches!(
                ext,
                "png"
                    | "jpg"
                    | "jpeg"
                    | "tga"
                    | "hdr"
                    | "exr"
                    | "obj"
                    | "mtl"
                    | "bin"
                    | "fbx"
                    | "glb"
                    | "gltf"
            )
    })
}
pub fn token(raw: &str) -> String {
    raw.split(|c: char| !c.is_alphanumeric())
        .filter(|word| !word.is_empty())
        .collect::<Vec<_>>()
        .join("_")
}
pub fn hint(name: &str) -> Option<&'static str> {
    let key = name.to_ascii_lowercase();
    let word = key.rsplit(['.', ' ', '-', '_']).find(|p| {
        !p.is_empty()
            && !p.bytes().all(|c| c.is_ascii_digit())
            && !p
                .strip_suffix('k')
                .is_some_and(|s| !s.is_empty() && s.bytes().all(|c| c.is_ascii_digit()))
    })?;
    Some(match word {
        "diffuse" | "albedo" | "basecolor" | "diff" | "color" => "baseColor",
        "normal" | "normaldx" | "normalgl" | "nrm" | "nor" => "normal",
        "metal" | "metallic" | "metalness" => "metallic",
        "rough" | "roughness" => "roughness",
        "smoothness" | "glossiness" => "smoothness",
        "ao" | "occlusion" => "occlusion",
        "opacity" | "alpha" => "opacity",
        "height" | "displacement" => "height",
        "orm" | "arm" => "orm",
        _ => return None,
    })
}
pub fn proposed(a: &Asset, p: &Pick, j: usize, policy: &Recipe) -> String {
    if !p.stem.is_empty() {
        return p.stem.clone();
    }
    if policy.naming == "keep" {
        return a.name.clone();
    }
    let prefix = match a.kind.as_str() {
        "model" | "staticMesh" => "SM",
        "image" | "mapImage" | "texture" => "T",
        "material" => "MI",
        "blueprint" => "BP",
        "skeletalMesh" => "SK",
        "map" => "L",
        _ => "A",
    };
    let stem = token(&a.name);
    let mut name = if stem.starts_with(&format!("{prefix}_")) {
        stem
    } else {
        format!("{prefix}_{stem}")
    };
    if !policy.variant.is_empty() {
        name.push('_');
        name.push_str(&policy.variant);
    }
    if policy.number {
        name.push_str(&format!("_{:02}", j + 1))
    }
    if let Some(i) = USES.iter().position(|&role| role == p.usage) {
        name.push('_');
        name.push_str(TEXTURE_PARAMS[i]);
    }
    name
}
#[derive(Clone, Debug)]
pub struct Issue {
    pub severity: &'static str,
    pub code: &'static str,
    pub value: String,
}
pub struct Check {
    pub asset: Asset,
    pub format: String,
    pub version: String,
    pub stem: String,
    pub role: String,
    pub role_source: &'static str,
    pub facts: Facts,
    pub notes: Vec<Issue>,
    pub materials: Vec<String>,
    pub instances: Vec<String>,
    pub uses: usize,
    pub producer: bool,
    pub dependencies: usize,
    pub skipped: bool,
}
impl Check {
    pub fn mark(&mut self, severity: &'static str, code: &'static str, value: impl ToString) {
        self.notes.push(Issue {
            severity,
            code,
            value: value.to_string(),
        })
    }
    pub fn blocked(&self) -> bool {
        self.notes.iter().any(|v| v.severity == "block")
    }
    pub fn analyze(&mut self, policy: &Recipe, rights: &Rights) {
        if self.skipped {
            return;
        }
        if !policy.allowed.contains(&self.format) {
            self.mark("block", "type", self.format.clone())
        }
        if !safe_stem(&self.stem) {
            self.mark("block", "name", self.stem.clone())
        } else if self.stem != self.asset.name {
            self.mark("suggest", "rename", self.stem.clone())
        }
        self.producer = rights
            .current()
            .is_some_and(|r| r.uses.as_bytes()[1] == b'+')
            && !rights.conflicts()
            && !rights.outdated;
        if rights.conflicts()
            || rights
                .current()
                .is_some_and(|r| r.uses.as_bytes()[1] == b'-')
        {
            self.mark("block", "noRights", "")
        } else if !self.producer {
            self.mark("unknown", "rights", "")
        }
        if self.format == "ue" {
            if self.facts.status != "matched" {
                self.mark("warning", "ueEvidence", self.facts.status.clone())
            }
            let version = engine_version(&self.version);
            if version.is_err() {
                self.mark("unknown", "engine", "")
            } else if version.ok() != engine_version(&policy.engine).ok() {
                self.mark("warning", "version", self.version.clone())
            }
            self.mark("suggest", "bridgeOnly", "");
        } else {
            self.mark("suggest", "conversion", "");
            if self.asset.kind == "unverified"
                || self.facts.status == "missingTexture"
                || self.facts.status == "missingMaterial"
                || self.facts.status == "blockedReference"
            {
                self.mark("block", "incomplete", self.facts.status.clone())
            } else if !matches!(self.facts.status.as_str(), "ready" | "implicitScene") {
                self.mark("warning", "incomplete", self.facts.status.clone())
            }
        }
        if matches!(
            self.asset.kind.as_str(),
            "staticMesh" | "model" | "blueprint" | "skeletalMesh"
        ) {
            for (value, max, code) in [
                (self.facts.axes[2], policy.max_mm, "height"),
                (self.facts.triangles, policy.max_triangles, "triangles"),
                (self.facts.slots, policy.max_slots, "slots"),
            ] {
                match value {
                    None => self.mark("unknown", code, ""),
                    Some(n) if n > max => self.mark("warning", code, n),
                    _ => (),
                }
            }
            self.mark("unknown", "engineChecks", "");
            for i in 0..self.facts.slots.unwrap_or_default().min(64) {
                self.instances.push(format!(
                    "MI_{}_{:02}",
                    self.stem.trim_start_matches("SM_"),
                    i + 1
                ))
            }
            if self.facts.slots.is_some_and(|s| s > 64) {
                self.mark("warning", "partial", "64")
            }
        }
        if self
            .facts
            .width
            .max(self.facts.height)
            .is_some_and(|v| v > policy.max_edge)
        {
            self.mark("warning", "pixels", policy.max_edge)
        }
        if Format::candidate(&self.asset.key).is_some_and(|f| f.picture()) && self.role.is_empty() {
            self.mark("unknown", "usage", "")
        }
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn no_engine_overwrite_or_cyclic_rules() {
        assert!(Recipe::default().validate().is_ok());
        let mut policy = Recipe::default();
        policy.steps.reverse();
        assert!(policy.validate().is_err());
        for v in ["../out", "NUL", "COM²", "CON", "T. ", "bad/p", "  "] {
            assert!(!safe_stem(v), "{v}")
        }
        assert!(!safe_filename("SM_Mesh.uasset"));
        assert!(!safe_filename("loader.exe"));
        assert!(safe_filename("T_墙体_01.png"));
        assert_eq!(hint("tile_roughness_2k"), Some("roughness"));
        assert_eq!(hint("stone"), None);
    }
}

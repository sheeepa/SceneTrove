//! Format, evidence and explicit capabilities. A suffix is only a routing hint.
use crate::{Error, Result};

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Format {
    Unreal,
    Gltf,
    Glb,
    Obj,
    Fbx,
    Png,
    Jpeg,
    Tga,
    Exr,
    Hdr,
}
impl Format {
    pub fn candidate(key: &str) -> Option<Self> {
        Some(
            match key.rsplit_once('.')?.1.to_ascii_lowercase().as_str() {
                "umap" | "uasset" => Self::Unreal,
                "gltf" => Self::Gltf,
                "glb" => Self::Glb,
                "obj" => Self::Obj,
                "fbx" => Self::Fbx,
                "png" => Self::Png,
                "jpg" | "jpeg" => Self::Jpeg,
                "tga" => Self::Tga,
                "exr" => Self::Exr,
                "hdr" => Self::Hdr,
                _ => return None,
            },
        )
    }
    pub fn name(self) -> &'static str {
        match self {
            Self::Unreal => "ue",
            Self::Gltf => "glTF",
            Self::Glb => "GLB",
            Self::Obj => "OBJ",
            Self::Fbx => "FBX",
            Self::Png => "PNG",
            Self::Jpeg => "JPEG",
            Self::Tga => "TGA",
            Self::Exr => "EXR",
            Self::Hdr => "HDR",
        }
    }
    pub fn picture(self) -> bool {
        matches!(
            self,
            Self::Png | Self::Jpeg | Self::Tga | Self::Exr | Self::Hdr
        )
    }
    pub fn enabled(self) -> bool {
        match self {
            Self::Unreal
            | Self::Gltf
            | Self::Glb
            | Self::Obj
            | Self::Fbx
            | Self::Png
            | Self::Jpeg
            | Self::Tga
            | Self::Exr
            | Self::Hdr => true,
        }
    }
}
pub const INSPECT: u8 = 1;
pub const PREVIEW: u8 = 2;
pub const DEPENDENCIES: u8 = 4;
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub struct Contract {
    pub major: u16,
    pub minor: u16,
    pub capabilities: u8,
}
impl Contract {
    pub const BUILTIN: Self = Self {
        major: 1,
        minor: 0,
        capabilities: INSPECT | PREVIEW | DEPENDENCIES,
    };
    pub fn negotiate(self, other: Self, required: u8) -> Result<Self> {
        let capabilities = self.capabilities & other.capabilities;
        if self.major != other.major || capabilities & required != required {
            return Err(Error::CapabilityDenied);
        }
        Ok(Self {
            major: self.major,
            minor: self.minor.min(other.minor),
            capabilities,
        })
    }
}

pub struct UnitChoice {
    pub id: crate::AssetId,
    pub catalog: u64,
    pub revision: u64,
    pub unit: String,
}
pub fn scaled(raw: [f64; 3], unit: &str) -> Result<[Option<u32>; 3]> {
    let mm = match unit {
        "" => return Ok([None; 3]),
        "mm" => 1.,
        "cm" => 10.,
        "m" => 1000.,
        "in" => 25.4,
        "ft" => 304.8,
        _ => return Err(Error::InvalidInput),
    };
    if raw
        .iter()
        .any(|v| !v.is_finite() || *v < 0. || v * mm > i32::MAX as f64)
    {
        return Err(Error::Blocked);
    }
    Ok(raw.map(|n| Some((n * mm).round() as u32)))
}
#[derive(Default, Debug, Clone)]
pub struct Facts {
    pub format: String,
    pub version: String,
    pub status: String,
    pub unit: String,
    pub basis: String,
    pub axes: [Option<u32>; 3],
    pub raw: Option<[f64; 3]>,
    pub triangles: Option<u32>,
    pub instances: Option<u32>,
    pub slots: Option<u32>,
    pub width: Option<u32>,
    pub height: Option<u32>,
    pub depth: Option<u32>,
    pub alpha: Option<bool>,
    pub space: String,
    pub parts: Vec<(String, String)>,
}
impl Facts {
    pub fn kind(&self) -> &'static str {
        if self.triangles.is_some_and(|t| t > 0) {
            "model"
        } else if self.width.is_some() && self.height.is_some() {
            "image"
        } else {
            "unverified"
        }
    }
}
#[derive(Clone, Debug)]
pub struct Dependency {
    pub path: String,
    pub role: String,
    pub stamp: Option<Vec<u8>>,
    pub digest: Option<Vec<u8>>,
    pub bytes: Option<u64>,
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn no_implicit_capabilities() {
        let f = Contract::BUILTIN;
        let demo = Contract {
            major: 1,
            minor: 6,
            capabilities: INSPECT | 128,
        };
        assert_eq!(
            f.negotiate(demo, INSPECT).unwrap(),
            Contract {
                capabilities: INSPECT,
                ..f
            }
        );
        assert!(f.negotiate(demo, PREVIEW).is_err());
        assert!(f.negotiate(Contract { major: 2, ..demo }, INSPECT).is_err());
        assert!(Format::candidate("a.BIN").is_none());
    }
}

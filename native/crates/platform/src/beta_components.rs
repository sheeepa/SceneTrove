//! Public installations accept a pinned content manifest and a local slot ID, never a path
//! from the user profile, a desktop request, the environment or the working directory.
use super::{digest, hex, open, pin, small, win};
use serde::Deserialize;
use shijing_domain::{Error, Result};
use std::path::{Path, PathBuf};

const RELEASE: &[u8] = include_bytes!("../../../../release/PublicComponents.json");

#[derive(Deserialize)]
pub(super) struct Spec {
    pub role: String,
    pub seal: String,
    format: u8,
    requires: Vec<String>,
}

pub(super) struct Packages {
    pub search: Spec,
    pub caption: Spec,
    pub accelerator: Spec,
}

fn slot(marker: &str) -> Result<&str> {
    let id = marker
        .strip_prefix("on:")
        .ok_or(Error::ProviderUnavailable)?;
    if id.len() != 32
        || !id
            .bytes()
            .all(|b| b.is_ascii_digit() || (b'a'..=b'f').contains(&b))
    {
        return Err(Error::Blocked);
    }
    Ok(id)
}

impl Packages {
    pub fn known() -> Result<Self> {
        let [search, caption, accelerator]: [Spec; 3] =
            serde_json::from_slice(RELEASE).map_err(|_| Error::Blocked)?;
        if search.role != "Search"
            || caption.role != "Caption"
            || accelerator.role != "Accelerator"
            || [&search, &caption, &accelerator]
                .iter()
                .any(|v| v.format != 1 || v.seal.len() != 64)
            || !search.requires.is_empty()
            || caption.requires != ["Search"]
            || accelerator.requires != ["Search"]
            || search.seal == caption.seal
            || search.seal == accelerator.seal
            || caption.seal == accelerator.seal
        {
            return Err(Error::Blocked);
        }
        Ok(Self {
            search,
            caption,
            accelerator,
        })
    }
}

impl Spec {
    pub fn location(&self, base: &Path) -> Result<PathBuf> {
        let _parent = pin(base)?;
        win::local_volume(base)?;
        let id = small(
            &mut open(&base.join(format!("{}.current", self.role)), false)?,
            64,
        )?;
        let value = slot(std::str::from_utf8(&id).map_err(|_| Error::Blocked)?)?;
        let path = base.join(format!("{}-{}", self.role, value));
        let _guard = pin(&path)?;
        let content = small(
            &mut open(&path.join("SHA256SUMS.txt"), false)?,
            8 * 1024 * 1024,
        )?;
        if hex(&digest(&content)?) != self.seal {
            return Err(Error::Blocked);
        }
        Ok(path)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn only_an_enabled_release_slot_is_addressable() {
        let p = Packages::known().unwrap();
        assert_eq!(p.caption.role, "Caption");
        let good = "025f".repeat(8);
        assert_eq!(slot(&format!("on:{good}")).unwrap(), good);
        for v in [
            format!("off:{good}"),
            format!("on:{good}\n"),
            "on:..".into(),
            format!("on:{}", "A".repeat(32)),
            format!("on:../{}", "a".repeat(29)),
            format!("on:{good}:other"),
        ] {
            assert!(slot(&v).is_err())
        }
    }
}

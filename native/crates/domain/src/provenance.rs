//! Local evidence only. An incomplete record never implies permission.
use crate::{AssetId, Error, Result};
#[derive(Debug, Clone, Default, PartialEq, Eq)]
pub struct Origin {
    pub creator: String,
    pub site: String,
    pub received: String,
    pub license: String,
    pub proof: String,
    pub reviewer: String,
    pub reviewed: u64,
    /// Browse, production, presentation, redistribution and training. Each value is independent.
    pub uses: String,
}
impl Origin {
    pub fn validate(&self) -> Result<()> {
        if self.uses.len() != 5
            || !self.uses.bytes().all(|v| matches!(v, b'?' | b'+' | b'-'))
            || self.reviewed == 0
            || [
                &self.creator,
                &self.site,
                &self.received,
                &self.license,
                &self.proof,
                &self.reviewer,
            ]
            .iter()
            .any(|value| value.chars().count() > 512 || value.chars().any(char::is_control))
        {
            return Err(Error::InvalidInput);
        }
        if !self.site.is_empty()
            && (!self.site.starts_with("https://") && !self.site.starts_with("http://")
                || self.site.contains(['@', '?', '#', '\\', ' '])
                || self
                    .site
                    .split_once("://")
                    .is_none_or(|(_, s)| s.is_empty() || s.starts_with('/')))
        {
            return Err(Error::InvalidInput);
        }
        if self.uses.contains(['+', '-'])
            && (self.reviewer.trim().is_empty()
                || (self.proof.trim().is_empty() && self.license.trim().is_empty()))
        {
            return Err(Error::InvalidInput);
        }
        Ok(())
    }
}
#[derive(Clone, Debug, Default)]
pub struct Rights {
    pub pack: Option<Origin>,
    pub file: Option<Origin>,
    pub outdated: bool,
}
impl Rights {
    pub fn current(&self) -> Option<&Origin> {
        self.file.as_ref().or(self.pack.as_ref())
    }
    pub fn conflicts(&self) -> bool {
        self.file
            .as_ref()
            .zip(self.pack.as_ref())
            .is_some_and(|(a, b)| {
                a.uses
                    .bytes()
                    .zip(b.uses.bytes())
                    .any(|(x, y)| x != b'?' && y != b'?' && x != y)
            })
    }
}
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Stamp {
    pub catalog: u64,
    pub scope: u64,
    pub revision: u64,
}
pub struct Sheet {
    pub asset: AssetId,
    pub revision: u64,
    pub stamp: Stamp,
    pub pack_id: String,
    pub members: u64,
    pub rights: Rights,
}
pub struct Change {
    pub asset: AssetId,
    pub revision: u64,
    pub stamp: Stamp,
    pub pack: bool,
    pub record: Option<Origin>,
}
pub struct Summary {
    pub stamp: Stamp,
    pub lines: Vec<Line>,
}
pub struct Line {
    pub chosen: bool,
    pub visible: bool,
    pub changed: bool,
    pub conflict: bool,
    pub file: bool,
    pub known: bool,
    pub uses: String,
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn rights_are_explicit_and_independent() {
        let mut p = Origin {
            uses: "++???".into(),
            reviewed: 15,
            ..Default::default()
        };
        assert!(p.validate().is_err());
        p.license = "document".into();
        p.reviewer = "person".into();
        assert!(p.validate().is_ok());
        let mut other = p.clone();
        other.uses = "?-???".into();
        let rights = Rights {
            file: Some(other),
            pack: Some(p.clone()),
            outdated: false,
        };
        assert!(rights.conflicts());
        assert_eq!(rights.current().unwrap().uses, "?-???");
        for s in ["https://x?token=1", "http://who@local/path", "file://data"] {
            p.site = s.into();
            assert!(p.validate().is_err())
        }
        assert!(Rights::default().current().is_none())
    }
}

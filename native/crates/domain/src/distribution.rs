//! The current local image uses UTF-8, forward slashes and lower-case SHA-256.
use crate::{Error, Result};
use std::collections::BTreeSet;
pub type Hash = [u8; 32];
pub struct Entry {
    pub path: String,
    pub digest: Hash,
}
pub fn decode(s: &str) -> Result<Hash> {
    if s.len() != 64
        || !s
            .bytes()
            .all(|b| b.is_ascii_digit() || matches!(b, b'a'..=b'f'))
    {
        return Err(Error::InvalidInput);
    }
    let mut out = [0; 32];
    for (k, x) in out.iter_mut().enumerate() {
        *x = u8::from_str_radix(&s[k * 2..k * 2 + 2], 16).map_err(|_| Error::InvalidInput)?;
    }
    Ok(out)
}
pub const SMART_VERSION: &str = "1.0.0-beta.12";

// These are verified archive identities, not model selection rules. No other member
// gets a larger size allowance. The runtime also verifies the inner file manifests.
const OFFLINE: [(&str, u64, &str); 2] = [
    (
        "Try/Offline/Shijing-Search-2.sjpack",
        1_837_296_913,
        "237345f311ed949d6c015db3036884c5deb8167a3aa1bd5d02bcee57ccab2c9a",
    ),
    (
        "Try/Offline/Shijing-Caption-2.sjpack",
        1_946_919_829,
        "44a36588eed07f0f0a32fdb181def0c7c02575a658124bb3d0c490313ea2adcd",
    ),
];

fn offline(version: &str, entry: &Entry) -> Result<Option<u64>> {
    let key = entry.path.to_ascii_lowercase();
    if !key.starts_with("try/offline/") && !key.ends_with(".sjpack") {
        return Ok(None);
    }
    if version == SMART_VERSION {
        for (name, size, hash) in OFFLINE {
            if entry.path == name && entry.digest == decode(hash)? {
                return Ok(Some(size));
            }
        }
    }
    Err(Error::Blocked)
}

pub fn check_edition(version: &str, entries: &[Entry]) -> Result<()> {
    let mut count = 0;
    for entry in entries {
        if offline(version, entry)?.is_some() {
            count += 1;
        }
    }
    if version == SMART_VERSION
        && (count != OFFLINE.len()
            || !OFFLINE
                .iter()
                .all(|(path, _, _)| entries.iter().any(|entry| entry.path == *path)))
    {
        return Err(Error::Blocked);
    }
    Ok(())
}

// Charge ordinary program files against their unchanged budget.
pub fn program_bytes(version: &str, entry: &Entry, len: u64) -> Result<u64> {
    match offline(version, entry)? {
        Some(exact) if len == exact => Ok(0),
        None if len <= 512 * 1024 * 1024 => Ok(len),
        _ => Err(Error::Blocked),
    }
}

pub fn valid_name(name: &str) -> bool {
    let root = name
        .split('.')
        .next()
        .unwrap_or_default()
        .to_ascii_uppercase();
    !matches!(name, "" | "." | "..")
        && name.len() <= 240
        && !name.ends_with([' ', '.'])
        && !name.chars().any(|c| {
            c.is_control() || matches!(c, '\\' | '/' | ':' | '?' | '*' | '|' | '"' | '<' | '>')
        })
        && !matches!(
            root.as_str(),
            "CON" | "PRN" | "AUX" | "NUL" | "CONIN$" | "CONOUT$"
        )
        && !["LPT", "COM"].iter().any(|p| {
            root.strip_prefix(p).is_some_and(|s| {
                s.chars().count() == 1
                    && matches!(s.chars().next(), Some('0'..='9' | '¹' | '²' | '³'))
            })
        })
}
pub fn manifest(data: &str) -> Result<Vec<Entry>> {
    let mut names = BTreeSet::new();
    let mut entries = vec![];
    for line in data.lines() {
        let (hash, key) = line.split_once("  ").ok_or(Error::InvalidInput)?;
        if entries.len() >= 4096
            || key.len() > 1024
            || !key.split('/').all(valid_name)
            || !(key.starts_with("Try/")
                || key.starts_with("Notices/")
                || matches!(key, "VERSION" | "使用与回退.md"))
            || key
                .to_ascii_lowercase()
                .split('/')
                .any(|p| matches!(p, "librarydata" | "trialdata" | "backups"))
            || !names.insert(key.to_lowercase())
        {
            return Err(Error::InvalidInput);
        }
        entries.push(Entry {
            path: key.to_owned(),
            digest: decode(hash)?,
        });
    }
    for key in [
        "version",
        "try/shijing-core.exe",
        "try/shijing.wpf.exe",
        "notices/components.txt",
        "使用与回退.md",
    ] {
        if !names.contains(key) {
            return Err(Error::Blocked);
        }
    }
    Ok(entries)
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn large_members_only_for_the_exact_pair() {
        let mut entries = OFFLINE.map(|(name, _, hash)| Entry {
            path: name.into(),
            digest: decode(hash).unwrap(),
        });
        assert!(check_edition(SMART_VERSION, &entries).is_ok());
        assert!(check_edition("1.0.0-beta.9", &entries).is_err());
        for release in [
            "1.0.0-beta.14.preview",
            "1.0.0-beta.14",
            "1.0.0-beta.15.preview",
            "1.0.0-beta.15",
        ] {
            assert!(check_edition(release, &entries).is_err());
            assert!(check_edition(release, &entries[..1]).is_err());
        }
        assert!(check_edition(SMART_VERSION, &entries[..1]).is_err());
        for (entry, (_, size, _)) in entries.iter().zip(OFFLINE) {
            assert_eq!(program_bytes(SMART_VERSION, entry, size), Ok(0));
            assert!(program_bytes(SMART_VERSION, entry, size + 1).is_err());
            assert!(program_bytes(SMART_VERSION, entry, size - 1).is_err());
        }
        let normal = Entry {
            path: "Try/Other.dll".into(),
            digest: [1; 32],
        };
        assert!(program_bytes(SMART_VERSION, &normal, 512 * 1024 * 1024 + 1).is_err());
        entries[0].digest[0] ^= 1;
        assert!(check_edition(SMART_VERSION, &entries).is_err());
        entries[0].path = "Try/Offline/Accelerator.sjpack".into();
        assert!(check_edition(SMART_VERSION, &entries).is_err());
    }

    #[test]
    fn only_relative_unique_programs() {
        let digest = "ac".repeat(32);
        let mut s = String::new();
        for key in [
            "VERSION",
            "Try/shijing-core.exe",
            "Try/Shijing.Wpf.exe",
            "Notices/Components.txt",
            "使用与回退.md",
        ] {
            s.push_str(&format!("{digest}  {key}\n"))
        }
        assert_eq!(manifest(&s).unwrap().len(), 5);
        for key in [
            "Try/SHIJING-CORE.exe",
            "Try/C:/x",
            "Try/..",
            "Try/App:alt",
            "Try/aux.txt",
            "Try/Lpt²",
            "Try/CON",
            "Try/./a",
            "Try//a",
            "Try/LibraryData/a.db",
            "Try/X.",
            "Try/a\\b",
            "User/db",
        ] {
            assert!(manifest(&format!("{s}{digest}  {key}\n")).is_err(), "{key}");
        }
        assert!(decode(&"A1".repeat(32)).is_err());
    }
}

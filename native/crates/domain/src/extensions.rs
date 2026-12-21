//! Validation-only language. No filesystem operations or executable entry points.
use crate::{Error, Result};
pub const MAJOR: u16 = 1;
pub const MINOR: u16 = 0;
pub const HOST: u16 = 1;
pub const MESSAGE: usize = 16 * 1024;
pub const PACKAGE: usize = 32 * 1024;
pub const DEADLINE: u64 = 3000;
pub const FIELDS: [&str; 7] = [
    "widthMm",
    "depthMm",
    "heightMm",
    "triangles",
    "slots",
    "widthPx",
    "heightPx",
];
pub type Values = [Option<u32>; 7];
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Check {
    pub field: usize,
    pub low: u32,
    pub high: u32,
    pub required: bool,
}
impl Check {
    pub fn outcome(&self, values: &Values) -> &'static str {
        match values[self.field] {
            None if self.required => "unknown",
            Some(v) if v > self.high => "high",
            Some(v) if v < self.low => "low",
            Some(_) => "ok",
            None => "skip",
        }
    }
}
#[derive(Clone)]
pub struct Manifest {
    pub id: String,
    pub publisher: String,
    pub version: u32,
    pub minor: u16,
    pub rules: Vec<Check>,
    pub data: String,
    pub digest: [u8; 32],
}
pub fn key(s: &str) -> bool {
    (3..=52).contains(&s.len())
        && s.starts_with(|c: char| c.is_ascii_lowercase())
        && !s.contains("..")
        && !s.ends_with('.')
        && s.bytes()
            .all(|c| c.is_ascii_lowercase() || c.is_ascii_digit() || c == b'-' || c == b'.')
}
impl Manifest {
    pub fn validate(&self) -> Result<()> {
        let mut seen = [false; 7];
        if !key(&self.id)
            || !key(&self.publisher)
            || self.version == 0
            || self.data.len() > PACKAGE
            || self.rules.is_empty()
            || self.rules.len() > FIELDS.len()
        {
            return Err(Error::InvalidInput);
        }
        for r in &self.rules {
            if r.field >= seen.len() || seen[r.field] || r.low > r.high || r.high > i32::MAX as u32
            {
                return Err(Error::InvalidInput);
            }
            seen[r.field] = true;
        }
        Ok(())
    }
}
pub struct Status {
    pub id: String,
    pub publisher: String,
    pub version: u32,
    pub document: String,
    pub digest: Vec<u8>,
    pub generation: u64,
    pub enabled: bool,
    pub failures: u32,
}
pub struct Change {
    pub action: String,
    pub id: String,
    pub expected: u64,
    pub manifest: Option<Manifest>,
}
pub struct Request {
    pub operation: String,
    pub token: String,
    pub scope: u64,
    pub catalog: u64,
    pub revision: u64,
    pub generation: u64,
    pub values: Values,
}
pub struct Response {
    pub field: &'static str,
    pub value: Option<u32>,
    pub low: u32,
    pub high: u32,
    pub note: &'static str,
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn only_numeric_evidence() {
        let r = Check {
            field: 2,
            low: 4,
            high: 8,
            required: true,
        };
        let mut input = [None; 7];
        assert_eq!(r.outcome(&input), "unknown");
        input[2] = Some(9);
        assert_eq!(r.outcome(&input), "high");
        input[2] = Some(4);
        assert_eq!(r.outcome(&input), "ok");
        for name in ["../bad", "C:/drive", "-bad", "abc..def", "a b", "%x"] {
            assert!(!key(name))
        }
    }
}

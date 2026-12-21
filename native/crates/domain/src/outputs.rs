use crate::{
    Error, Result,
    catalog::Asset,
    production::{MAX_BYTES, safe_stem},
};
pub const MAX_OUTPUTS: usize = 128;
pub type Digest = [u8; 32];

#[derive(Clone, Debug, PartialEq, Eq)]
pub enum Source {
    Zero,
    One,
    Drop,
    Read { pick: usize, channel: u8 },
}
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Masks {
    pub stem: String,
    pub channels: [Source; 4],
    pub complementary: bool,
    pub resize: bool,
    pub linear: bool,
}
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Normal {
    pub pick: usize,
    pub from: String,
    pub to: String,
}
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Steps {
    pub label: String,
    pub copies: bool,
    pub masks: Option<Masks>,
    pub normal: Option<Normal>,
}
impl Steps {
    pub fn validate(&self) -> Result<()> {
        if !safe_stem(&self.label)
            || self.label.encode_utf16().count() > 60
            || (!self.copies && self.masks.is_none() && self.normal.is_none())
        {
            return Err(Error::InvalidInput);
        }
        if let Some(c) = &self.masks
            && (!safe_stem(&c.stem)
                || c.channels[..3].iter().any(|s| matches!(s, Source::Drop))
                || !c.channels[..3]
                    .iter()
                    .any(|s| matches!(s, Source::Read { .. }))
                || (c.complementary && !matches!(c.channels[1], Source::Read { .. })))
        {
            return Err(Error::InvalidInput);
        }
        if let Some(n) = &self.normal
            && (!matches!(n.from.as_str(), "DX" | "GL")
                || !matches!(n.to.as_str(), "DX" | "GL")
                || n.from == n.to)
        {
            return Err(Error::InvalidInput);
        }
        Ok(())
    }
}
#[derive(Clone)]
pub struct Blob {
    pub key: String,
    pub role: String,
    pub content: Vec<u8>,
    pub digest: Digest,
}
pub struct Input {
    pub pick: usize,
    pub asset: Asset,
    pub original: Blob,
    pub dependencies: Vec<Blob>,
    pub stem: String,
}
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Artifact {
    pub role: String,
    pub name: String,
    pub before: String,
    pub source_digest: Digest,
    pub input: usize,
    pub digest: Digest,
    pub bytes: u64,
    pub needs: Vec<String>,
    pub note: String,
}
pub struct Output {
    pub item: Artifact,
    pub data: Vec<u8>,
}
#[derive(Default)]
pub struct Bundle {
    pub files: Vec<Output>,
    pub total: u64,
    pub before: Vec<u8>,
    pub after: Vec<u8>,
    pub skipped: Vec<usize>,
}
impl Bundle {
    pub fn insert(&mut self, out: Output) -> Result<()> {
        if self.files.len() >= MAX_OUTPUTS
            || out.item.bytes == 0
            || out.item.bytes != out.data.len() as u64
            || out.item.bytes > 48 << 20
            || self.total + out.item.bytes > MAX_BYTES
        {
            return Err(Error::Blocked);
        }
        self.total += out.item.bytes;
        self.files.push(out);
        Ok(())
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn no_implicit_alpha_or_direction() {
        let mut plan = Steps {
            label: "Run".into(),
            copies: false,
            masks: None,
            normal: None,
        };
        assert!(plan.validate().is_err());
        plan.normal = Some(Normal {
            pick: 0,
            from: "".into(),
            to: "DX".into(),
        });
        assert!(plan.validate().is_err());
        plan.normal = None;
        plan.masks = Some(Masks {
            stem: "Masked".into(),
            channels: [Source::One, Source::Drop, Source::Zero, Source::Drop],
            complementary: false,
            resize: false,
            linear: true,
        });
        assert!(plan.validate().is_err());
    }
}

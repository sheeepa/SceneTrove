//! Preview predictions are derived evidence. Curation and package facts stay authoritative.
use crate::indexer::Resources;
use shijing_domain::{Error, Result, binding::Digest};

#[derive(Clone, Debug, Eq, PartialEq)]
pub struct Label {
    pub object: String,
    pub part: String,
    pub colors: String,
    pub materials: String,
    pub wear: String,
    pub structure: String,
    pub style: String,
}
pub trait CaptionProvider: Send + Sync {
    fn recipe(&self) -> Result<Digest>;
    fn describe(&self, preview: &[u8], image: Digest, gpu: bool) -> Result<Label>;
}
impl Label {
    pub fn fields(&self) -> [&str; 7] {
        [
            &self.object,
            &self.part,
            &self.colors,
            &self.materials,
            &self.wear,
            &self.structure,
            &self.style,
        ]
    }
    pub fn check(&self) -> Result<()> {
        if !matches!(self.part.as_str(), "整件" | "部件" | "组合" | "不确定")
            || self.fields().iter().any(|s| {
                s.trim().is_empty() || s.chars().count() > 120 || s.chars().any(char::is_control)
            })
        {
            return Err(Error::Blocked);
        }
        Ok(())
    }
    pub fn encode(&self) -> Result<Vec<u8>> {
        self.check()?;
        Ok(self.fields().join("\n").into_bytes())
    }
    pub fn decode(bytes: &[u8]) -> Result<Self> {
        let fields = std::str::from_utf8(bytes)
            .map_err(|_| Error::Blocked)?
            .split('\n')
            .collect::<Vec<_>>();
        let [object, part, colors, materials, wear, structure, style] = fields.as_slice() else {
            return Err(Error::Blocked);
        };
        let label = Self {
            object: object.to_string(),
            part: part.to_string(),
            colors: colors.to_string(),
            materials: materials.to_string(),
            wear: wear.to_string(),
            structure: structure.to_string(),
            style: style.to_string(),
        };
        label.check()?;
        Ok(label)
    }
    pub fn attributes(&self) -> String {
        self.fields()
            .into_iter()
            .filter(|v| *v != "不确定")
            .collect::<Vec<_>>()
            .join(" ")
            .replace("<|", "＜|")
    }
}
pub fn get(r: &Resources, key: Digest) -> Result<Option<Vec<u8>>> {
    let Some((h, data)) = r.cache.load(&key)? else {
        return Ok(None);
    };
    if (r.fingerprint)(&[key.as_slice(), &data].concat())? != h {
        return Err(Error::Blocked);
    }
    Ok(Some(data))
}
pub fn save(r: &Resources, key: Digest, data: &[u8]) -> Result<()> {
    let h = (r.fingerprint)(&[key.as_slice(), data].concat())?;
    if r.cache.load(&key)?.is_none() {
        r.cache.save(&key, &h, data)?
    }
    if get(r, key)?.as_deref() != Some(data) {
        return Err(Error::Storage);
    }
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn labels_preserve_unknowns_but_never_inject_them_as_a_property() {
        let raw = "物品\n部件\n不确定\n木材\n不确定\n两条横杆\n写实";
        let label = Label::decode(raw.as_bytes()).unwrap();
        assert_eq!(label.encode().unwrap(), raw.as_bytes());
        assert_eq!(label.attributes(), "物品 部件 木材 两条横杆 写实");
        for input in [
            raw.replace("部件", "其他"),
            format!("{raw}\n新内容"),
            raw.replace("木材", ""),
            raw.replace("物品", "\0"),
        ] {
            assert!(Label::decode(input.as_bytes()).is_err())
        }
    }
}

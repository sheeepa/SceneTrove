//! Identity of a newly provisioned review project. No path typed by a user grants authority.
use crate::{
    Error, Result,
    inspection::Descriptor,
    library::{Origin, Relation},
};

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Condition {
    Closed,
    Editor,
    Unknown,
    Changed,
    Overlap,
}
pub fn check_key(key: &str) -> Result<()> {
    if key.len() != 10
        || !key
            .bytes()
            .all(|v| v.is_ascii_digit() || (b'a'..=b'f').contains(&v))
    {
        return Err(Error::InvalidInput);
    }
    Ok(())
}
pub fn distinct<'a>(owner: &Origin, sources: impl IntoIterator<Item = &'a Origin>) -> Result<()> {
    for root in sources {
        if !matches!(
            owner.relation(root)?,
            Relation::Distinct | Relation::SameName
        ) {
            return Err(Error::Blocked);
        }
    }
    Ok(())
}
pub fn condition<'a>(
    descriptor: &Descriptor,
    sources: impl IntoIterator<Item = &'a Origin>,
    editor: Result<bool>,
) -> Condition {
    if descriptor.engine != (5, 9)
        || descriptor.name != "Host.uproject"
        || !descriptor.modules.is_empty()
        || descriptor.plugins.len() != 1
        || descriptor.plugins.get("ShijingBridge") != Some(&true)
        || descriptor.content.is_empty()
        || descriptor.digest == [0; 32]
    {
        return Condition::Changed;
    }
    if distinct(&descriptor.origin, sources).is_err() {
        return Condition::Overlap;
    }
    match editor {
        Ok(false) => Condition::Closed,
        Ok(true) => Condition::Editor,
        Err(_) => Condition::Unknown,
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn unknown_editor_and_same_volume_aliases_do_not_authorize() {
        let mut d = Descriptor {
            name: "Host.uproject".into(),
            origin: Origin {
                name: "Host".into(),
                chain: vec![1, 2, 3],
            },
            content: "content".into(),
            digest: [3; 32],
            engine: (5, 9),
            modules: vec![],
            plugins: [("ShijingBridge".into(), true)].into(),
        };
        let mut source = Origin {
            name: "Host".into(),
            chain: vec![1, 2, 4],
        };
        assert_eq!(condition(&d, [&source], Ok(false)), Condition::Closed);
        assert_eq!(
            condition(&d, [&source], Err(Error::Blocked)),
            Condition::Unknown
        );
        assert_eq!(condition(&d, [&source], Ok(true)), Condition::Editor);
        source.chain = vec![1, 2, 3, 8];
        assert_eq!(condition(&d, [&source], Ok(false)), Condition::Overlap);
        d.modules.push("Extension".into());
        assert_eq!(condition(&d, [], Ok(false)), Condition::Changed);
        for key in [
            "AAAA123456",
            "123456789",
            "../project",
            "foo:123456",
            "é12345678",
        ] {
            assert_eq!(check_key(key), Err(Error::InvalidInput));
        }
    }
}

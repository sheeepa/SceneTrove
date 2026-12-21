//! Source identity uses the full chain of pinned directory identities, never display names.
use crate::{Error, Result};

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Origin {
    pub chain: Vec<u8>,
    pub name: String,
}
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Relation {
    Distinct,
    SameName,
    Duplicate,
    Nested,
}

impl Origin {
    pub fn relation(&self, other: &Self) -> Result<Relation> {
        if self.chain.is_empty() || other.chain.is_empty() {
            return Err(Error::Blocked);
        }
        Ok(if self.chain == other.chain {
            Relation::Duplicate
        } else if self.chain.starts_with(&other.chain) || other.chain.starts_with(&self.chain) {
            Relation::Nested
        } else if self.name.to_lowercase() == other.name.to_lowercase() {
            Relation::SameName
        } else {
            Relation::Distinct
        })
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    fn at(chain: &[u8]) -> Origin {
        Origin {
            chain: chain.to_vec(),
            name: "pack".into(),
        }
    }
    #[test]
    fn identity_precedes_name() {
        let origin = at(&[1, 2]);
        assert_eq!(origin.relation(&at(&[1])), Ok(Relation::Nested));
        assert_eq!(origin.relation(&at(&[1, 2, 3])), Ok(Relation::Nested));
        assert_eq!(origin.relation(&at(&[1, 2])), Ok(Relation::Duplicate));
        assert_eq!(origin.relation(&at(&[1, 3])), Ok(Relation::SameName));
        assert_eq!(origin.relation(&at(&[])), Err(Error::Blocked));
    }
}

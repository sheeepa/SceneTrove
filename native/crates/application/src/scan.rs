use crate::catalog::{CatalogCommit, Source};
use shijing_domain::{
    AssetId, Error, Result, Revision, SourceId,
    catalog::{Asset, SourceState},
};

#[derive(Debug, Clone, Eq, PartialEq)]
pub struct FileFact {
    pub key: String,
    pub identity: Vec<u8>,
    pub digest: [u8; 32],
    pub size: u64,
    pub header: Vec<u8>,
}
#[derive(Debug, Clone, Eq, PartialEq)]
pub struct Inspection {
    pub boundary: Vec<u8>,
    pub identity: Vec<u8>,
    pub files: Vec<FileFact>,
}
pub trait SourceReader {
    fn inspect(&self) -> Result<Inspection>;
}

pub fn link(
    reader: &impl SourceReader,
    commit: &(impl CatalogCommit + ?Sized),
    chosen: Option<&Inspection>,
    id: SourceId,
) -> Result<usize> {
    let Some(previous) = chosen else { return Ok(0) };
    let now = reader.inspect()?;
    if previous != &now {
        return Err(Error::RevisionConflict);
    }
    let mut assets = vec![];
    for (n, f) in now.files.iter().enumerate() {
        let Some((name, ext)) = f.key.rsplit('/').next().and_then(|s| s.rsplit_once('.')) else {
            continue;
        };
        if !ext.eq_ignore_ascii_case("uasset") {
            continue;
        }
        assets.push(Asset {
            id: AssetId(format!("{}-{n}", id.0)),
            source: id.clone(),
            name: name.into(),
            key: f.key.clone(),
            kind: "unknown".into(),
            form: "unknown".into(),
            variant: None,
            components: None,
            height_mm: None,
            evidence: [f.identity.as_slice(), &f.digest].concat(),
            rev: Revision(1),
        });
    }
    commit.enroll(
        &Source {
            id,
            identity: now.identity,
            boundary: now.boundary,
        },
        &assets,
    )?;
    Ok(assets.len())
}

pub fn recheck(
    reader: &impl SourceReader,
    commit: &(impl CatalogCommit + ?Sized),
    id: &SourceId,
    linked: &Inspection,
) -> Result<()> {
    match reader.inspect() {
        Ok(current) if current == *linked => Ok(()),
        Ok(_) => commit.set_state(id, SourceState::Review),
        Err(_) => commit.set_state(id, SourceState::Offline),
    }
}

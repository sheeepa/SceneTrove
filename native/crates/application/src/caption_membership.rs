//! A caption belongs to an asset revision and a preview in one private generation.
//! Positional masks are safe only for an unchanged, ordered catalog.
use super::{Digest, Error, Record, Resources, Result};
use crate::caption::{get, save};
use std::collections::BTreeSet;

const PER_BLOCK: usize = 4096;
const MAX_BLOCKS: usize = 512;

fn identity(r: &Resources, item: &Record) -> Result<Digest> {
    let mut bytes = b"caption-member/1".to_vec();
    bytes.extend((r.fingerprint)(item.asset.id.0.as_bytes())?);
    bytes.extend((r.fingerprint)(item.asset.source.0.as_bytes())?);
    bytes.extend((r.fingerprint)(&item.asset.evidence)?);
    bytes.extend(item.asset.rev.0.to_le_bytes());
    bytes.extend(item.picture.ok_or(Error::RevisionConflict)?);
    (r.fingerprint)(&bytes)
}

fn address(r: &Resources, seal: &Digest, n: usize) -> Result<Digest> {
    (r.fingerprint)(
        &[
            b"caption-projection/1".as_slice(),
            seal,
            &(n as u64).to_le_bytes(),
        ]
        .concat(),
    )
}

pub(super) fn store(r: &Resources, seal: &Digest, items: &[Record], mask: &[u8]) -> Result<()> {
    if mask.len() != items.len() {
        return Err(Error::RevisionConflict);
    }
    let mut ids = Vec::new();
    for (item, bit) in items.iter().zip(mask) {
        match bit {
            0 => (),
            1 if !item.corrected => ids.extend(identity(r, item)?),
            _ => return Err(Error::Blocked),
        }
    }
    if ids.len() > MAX_BLOCKS * PER_BLOCK * 32 {
        return Err(Error::Blocked);
    }
    for (n, part) in ids.chunks(PER_BLOCK * 32).enumerate() {
        save(r, address(r, seal, n + 1)?, part)?;
    }
    let mut header = ((ids.len() / 32) as u64).to_le_bytes().to_vec();
    header.extend((r.fingerprint)(&ids)?);
    save(r, address(r, seal, 0)?, &header)
}

pub(super) fn restore(r: &Resources, seal: &Digest, items: &[Record]) -> Result<Vec<u8>> {
    let header = get(r, address(r, seal, 0)?)?.ok_or(Error::RevisionConflict)?;
    let Some((raw, expected)) = header.split_at_checked(8) else {
        return Err(Error::Blocked);
    };
    let n = usize::try_from(u64::from_le_bytes(
        raw.try_into().map_err(|_| Error::Blocked)?,
    ))
    .map_err(|_| Error::Blocked)?;
    if n > MAX_BLOCKS * PER_BLOCK || expected.len() != 32 {
        return Err(Error::Blocked);
    }
    let mut joined = Vec::new();
    for i in 0..n.div_ceil(PER_BLOCK) {
        let part = get(r, address(r, seal, i + 1)?)?.ok_or(Error::Blocked)?;
        if part.len() != (n - i * PER_BLOCK).min(PER_BLOCK) * 32 {
            return Err(Error::Blocked);
        }
        joined.extend(part);
    }
    if expected != (r.fingerprint)(&joined)? {
        return Err(Error::Blocked);
    }
    let known = joined
        .as_chunks::<32>()
        .0
        .iter()
        .copied()
        .collect::<BTreeSet<_>>();
    if known.len() != n {
        return Err(Error::Blocked);
    }
    items
        .iter()
        .map(|v| {
            Ok(u8::from(
                !v.corrected && v.picture.is_some() && known.contains(&identity(r, v)?),
            ))
        })
        .collect()
}

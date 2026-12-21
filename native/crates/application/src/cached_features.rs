//! Decode one bounded snapshot. An adapter returning a partial block, a reordered
//! value or a short vector cannot publish a partially checked lane.
use super::{CACHE_BLOCK, CachedFeature, Digest, Error, Fingerprint, HashMap, Result};

pub(super) type Rows = HashMap<Digest, (Digest, Vec<f32>)>;

pub(super) fn decode(
    keys: &[Digest],
    bytes_per_row: usize,
    cached: Vec<Option<CachedFeature>>,
    fingerprint: Fingerprint,
) -> Result<Rows> {
    if !(1..=CACHE_BLOCK).contains(&keys.len())
        || cached.len() != keys.len()
        || !(4..=262144).contains(&bytes_per_row)
        || !bytes_per_row.is_multiple_of(4)
    {
        return Err(Error::Blocked);
    }
    let mut rows = Rows::with_capacity(keys.len());
    for (&key, answer) in keys.iter().zip(cached) {
        let Some((hash, bytes)) = answer else {
            continue;
        };
        if bytes.len() != bytes_per_row || fingerprint(&[key.as_slice(), &bytes].concat())? != hash
        {
            return Err(Error::Blocked);
        }
        let values = bytes
            .as_chunks::<4>()
            .0
            .iter()
            .map(|x| f32::from_le_bytes(*x))
            .collect();
        if rows
            .insert(key, (hash, values))
            .is_some_and(|(prior, _)| prior != hash)
        {
            return Err(Error::Blocked);
        }
    }
    Ok(rows)
}

#[cfg(test)]
mod tests {
    use super::*;

    // Synthetic fingerprint exposes both request order and a change to the payload.
    fn stamp(input: &[u8]) -> Result<Digest> {
        let mut mark = [0; 32];
        mark[0] = input[0];
        mark[1] = input[35];
        Ok(mark)
    }

    #[test]
    fn bounded_snapshot_checks_every_key_before_exposing_rows() {
        let a = [2; 32];
        let b = [3; 32];
        let bytes = 1.0_f32.to_le_bytes();
        let hit = Some((
            stamp(&[a.as_slice(), &bytes].concat()).unwrap(),
            bytes.to_vec(),
        ));
        let read = |v| decode(&[b, a, a], 4, v, stamp);
        let rows = read(vec![None, hit.clone(), hit.clone()]).unwrap();
        assert_eq!(rows.len(), 1);
        assert_eq!(rows[&a].1, [1.0]);
        assert!(!rows.contains_key(&b));
        assert!(read(vec![None, hit.clone()]).is_err());
        assert!(read(vec![hit.clone(), None, hit.clone()]).is_err());
        let broken = Some(([9; 32], bytes.to_vec()));
        assert!(read(vec![None, hit.clone(), broken]).is_err());
        assert!(read(vec![None, hit.clone(), Some(([9; 32], vec![1]))]).is_err());
        assert!(decode(&[a], 3, vec![hit], stamp).is_err());
    }
}

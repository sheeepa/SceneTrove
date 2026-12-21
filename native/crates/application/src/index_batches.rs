//! Publish geometrically spaced prefixes without changing the final ordered lane bytes.
//! Only the current block is encoded. Copies for earlier views sum to less than two full indexes.
use super::{Digest, Error, Feature, Fingerprint, Lane, Result};

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub struct Prefix {
    pub head: u64,
    pub scope: u64,
    pub catalog: u64,
    pub code: u64,
    pub covered: usize,
    pub total: usize,
    pub seal: Digest,
}

impl Prefix {
    pub fn valid(self, head: u64, scope: u64, catalog: u64, code: u64, size: usize) -> bool {
        (self.head, self.scope, self.catalog, self.code, self.total)
            == (head, scope, catalog, code, size)
            && matches!(code, 1 | 33)
            && self.covered > 0
            && self.covered < size
            && self.seal != [0; 32]
    }
}

pub(super) fn boundaries(size: usize, previous: usize) -> Vec<usize> {
    let mut end = (size / 2).clamp(1, 8).max(previous);
    let mut out = Vec::new();
    while end < size {
        out.push(end);
        end = end.saturating_mul(2);
    }
    out.push(size);
    out
}

pub(super) struct Column {
    pub lane: Lane,
    pub feature: Feature,
    // Pairs of input key and value digest, in the same stable order as the original manifest.
    pub contents: Vec<u8>,
}

impl Column {
    pub fn extend(&mut self, mut other: Self, offset: usize) -> Result<()> {
        if self.lane.role != other.lane.role
            || self.lane.space != other.lane.space
            || self.lane.source_recipe != other.lane.source_recipe
            || self.lane.query_recipe != other.lane.query_recipe
            || self.lane.candidates != offset as u64
        {
            return Err(Error::RevisionConflict);
        }
        for row in &mut other.feature.rows {
            *row = row.checked_add(offset).ok_or(Error::Blocked)?;
        }
        self.feature.rows.append(&mut other.feature.rows);
        self.feature.values.append(&mut other.feature.values);
        self.contents.append(&mut other.contents);
        self.lane.candidates += other.lane.candidates;
        self.lane.rows += other.lane.rows;
        Ok(())
    }
    pub fn bind(&mut self, membership: Digest, hash: Fingerprint) -> Result<()> {
        if self.feature.rows.len() != self.lane.rows as usize
            || self.feature.rows.len().checked_mul(64) != Some(self.contents.len())
            || self
                .feature
                .rows
                .len()
                .checked_mul(self.lane.space.dimension)
                != Some(self.feature.values.len())
        {
            return Err(Error::Blocked);
        }
        self.lane.authorized_set = membership;
        self.lane.content = hash(&self.contents)?;
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn split_small_samples_and_bound_intermediate_copy_cost() {
        assert_eq!(boundaries(4, 0), vec![2, 4]);
        assert_eq!(boundaries(1, 0), vec![1]);
        assert_eq!(boundaries(30, 16), vec![16, 30]);
        for n in [2, 3, 7, 16, 29, 33, 64, 235, 1701] {
            let mut steps = boundaries(n, 0);
            assert_eq!(steps.pop(), Some(n));
            assert!(!steps.is_empty() && steps.windows(2).all(|s| s[1] > s[0]));
            assert!(steps.iter().sum::<usize>() < 2 * n);
        }
    }
    #[test]
    fn sparse_picture_rows_keep_their_global_positions_and_evidence_order() {
        use shijing_domain::{binding::Role, retrieval::Space};
        let space = Space {
            model: "fixture".into(),
            revision: "v".into(),
            weights: [1; 32],
            protocol: [2; 32],
            dimension: 2,
            storage: "f32".into(),
            backend: "test".into(),
            metric: "cosine".into(),
            normalized: true,
        };
        let part = |pos: usize, byte: u8| Column {
            lane: Lane {
                role: Role::Pictures,
                space: space.clone(),
                query_recipe: [2; 32],
                source_recipe: [3; 32],
                authorized_set: [0; 32],
                content: [0; 32],
                rows: 1,
                candidates: 2,
            },
            feature: Feature {
                role: Role::Pictures,
                space: space.clone(),
                rows: vec![pos],
                values: vec![0., 1.],
            },
            contents: vec![byte; 64],
        };
        let mut a = part(1, 1);
        assert_eq!(a.extend(part(0, 2), 1), Err(Error::RevisionConflict));
        a.extend(part(0, 2), 2).unwrap();
        a.bind([4; 32], |bytes| {
            assert_eq!(bytes, [&[1u8; 64][..], &[2u8; 64][..]].concat());
            Ok([5; 32])
        })
        .unwrap();
        assert_eq!(a.feature.rows, [1, 2]);
        assert_eq!(a.lane.candidates, 4);
        assert_eq!(a.lane.rows, 2);
        assert_eq!(a.lane.authorized_set, [4; 32]);
        a.contents.pop();
        assert!(a.bind([4; 32], |_| Ok([1; 32])).is_err());
    }
    #[test]
    fn restore_requires_the_same_visible_corpus_and_history() {
        let proof = Prefix {
            head: 2,
            scope: 4,
            catalog: 5,
            code: 1,
            covered: 2,
            total: 3,
            seal: [5; 32],
        };
        assert!(proof.valid(2, 4, 5, 1, 3));
        for changed in [
            Prefix { scope: 5, ..proof },
            Prefix { head: 1, ..proof },
            Prefix {
                catalog: 6,
                ..proof
            },
            Prefix { code: 17, ..proof },
            Prefix { total: 4, ..proof },
            Prefix {
                covered: 3,
                ..proof
            },
            Prefix {
                seal: [0; 32],
                ..proof
            },
        ] {
            assert!(!changed.valid(2, 4, 5, 1, 3));
        }
    }
}

//! SEARCH-039. semantic-v1 (d6d51fe cpu_eval.standard/combine/rank).
//! One immutable row order for all lanes. The caller supplies an explicit authorization map.
//! Free text and file paths never enter the scoring function.
use shijing_application::semantic::Lookup;
use shijing_domain::{
    AssetId, Error, Result, Revision,
    binding::Role,
    retrieval::{Hit, Ranking, Space},
};
use std::collections::{HashMap, HashSet};

pub use shijing_application::matrix::{Feature, Fusion, Input, Matrix, Outcome, Scores};
pub struct Index {
    positions: HashMap<AssetId, usize>,
    items: Vec<(AssetId, Revision)>,
    features: Vec<Feature>,
}

pub fn normalized(v: &[f32], dimension: usize) -> bool {
    v.len() == dimension && dimension > 0 && (dot(v, v) - 1.).abs() <= 0.002
}

// Independent accumulators keep the long 768-D reduction vectorizable on stable Rust.
fn dot(a: &[f32], b: &[f32]) -> f32 {
    let (aa, tail_a) = a.as_chunks::<16>();
    let (bb, tail_b) = b.as_chunks::<16>();
    let mut sums = [0f32; 16];
    for (x, y) in aa.iter().zip(bb) {
        for i in 0..16 {
            sums[i] += x[i] * y[i];
        }
    }
    sums.into_iter().sum::<f32>() + tail_a.iter().zip(tail_b).map(|(x, y)| x * y).sum::<f32>()
}

/// The original table position breaks exact ties including +0/-0. Reciprocal ranks
/// require the whole array in order. Standardized fusion only needs an ordered prefix.
fn sort_prefix(items: &mut [(usize, f32)], limit: usize) {
    let by_score = |a: &(usize, f32), b: &(usize, f32)| {
        b.1.partial_cmp(&a.1)
            .unwrap_or(std::cmp::Ordering::Equal)
            .then_with(|| a.0.cmp(&b.0))
    };
    if items.len() > limit {
        let (prefix, _, _) = items.select_nth_unstable_by(limit, by_score);
        prefix.sort_unstable_by(by_score);
    } else {
        items.sort_unstable_by(by_score);
    }
}

impl Index {
    pub fn new(items: Vec<(AssetId, Revision)>, features: Vec<Feature>) -> Result<Self> {
        let mut unique = HashSet::new();
        if items.is_empty()
            || features.is_empty()
            || features.len() > 3
            || items
                .iter()
                .any(|(id, _)| id.0.is_empty() || !unique.insert(id))
        {
            return Err(Error::InvalidInput);
        }
        let mut roles = HashSet::new();
        for f in &features {
            let d = f.space.dimension;
            if !roles.insert(f.role)
                || !f.space.supported()
                || f.rows.is_empty()
                || f.rows.last().is_none_or(|&at| at >= items.len())
                || f.rows.windows(2).any(|w| w[0] >= w[1])
                || f.rows.len().checked_mul(d) != Some(f.values.len())
                || !f.values.chunks_exact(d).all(|row| normalized(row, d))
            {
                return Err(Error::Blocked);
            }
        }
        let positions = items
            .iter()
            .enumerate()
            .map(|(i, (id, _))| (id.clone(), i))
            .collect();
        Ok(Self {
            items,
            positions,
            features,
        })
    }
    pub fn vector(&self, id: &AssetId, rev: Revision, role: Role) -> Option<&[f32]> {
        let i = *self.positions.get(id)?;
        if self.items[i].1 != rev {
            return None;
        }
        let lane = self.features.iter().find(|f| f.role == role)?;
        let row = lane.rows.binary_search(&i).ok()?;
        let d = lane.space.dimension;
        Some(&lane.values[row * d..(row + 1) * d])
    }
    pub fn roles(&self) -> impl Iterator<Item = (Role, &Space)> {
        self.features.iter().map(|f| (f.role, &f.space))
    }
    fn hits(&self, ordered: &[(usize, f32)], limit: usize) -> Vec<Hit> {
        ordered
            .iter()
            .take(limit)
            .enumerate()
            .map(|(k, &(i, score))| {
                let (id, revision) = &self.items[i];
                Hit {
                    id: id.clone(),
                    revision: *revision,
                    rank: k + 1,
                    score,
                }
            })
            .collect()
    }
    pub fn score(
        &self,
        lookup: &Lookup<'_>,
        inputs: &[Input<'_>],
        method: Fusion,
    ) -> Result<Outcome> {
        let stamp = lookup.stamp;
        let split = method == Fusion::Split;
        if inputs.is_empty()
            || (!split && inputs.len() > self.features.len())
            || (split
                && (stamp.reference.is_none()
                    || !inputs.iter().map(|v| v.role).eq([
                        Role::Documents,
                        Role::Pictures,
                        Role::Pictures,
                    ])))
            || !(1..=200).contains(&stamp.limit)
            || !lookup.space.supported()
            || !inputs
                .iter()
                .any(|x| x.space == lookup.space && x.vector == lookup.input)
        {
            return Err(Error::InvalidInput);
        }
        let eligible = self
            .items
            .iter()
            .map(|(id, rev)| lookup.allowed.get(id) == Some(rev))
            .collect::<Vec<_>>();
        let mut combined = vec![None; self.items.len()];
        let mut evidence = Vec::new();
        let mut used = HashSet::new();
        let mut routes = 0;
        for input in inputs {
            let f = self
                .features
                .iter()
                .find(|f| f.role == input.role)
                .ok_or(Error::ProviderUnavailable)?;
            let d = f.space.dimension;
            if !split && !used.insert(input.role)
                || !f.space.permits(input.space)
                || !normalized(input.vector, d)
            {
                return Err(Error::Blocked);
            }
            let mut ordered = f
                .rows
                .iter()
                .zip(f.values.chunks_exact(d))
                .filter(|&(&idx, _)| eligible[idx])
                .map(|(&idx, v)| (idx, dot(v, input.vector)))
                .collect::<Vec<_>>();
            let n = ordered.len() as f32;
            let mean =
                (ordered.iter().map(|v| f64::from(v.1)).sum::<f64>() / f64::from(n.max(1.))) as f32;
            let sd = ((ordered
                .iter()
                .map(|v| f64::from(v.1 - mean).powi(2))
                .sum::<f64>()
                / f64::from(n.max(1.))) as f32)
                .sqrt()
                .max(1e-6);
            let limit = if method == Fusion::Reciprocal {
                ordered.len()
            } else {
                stamp.limit
            };
            sort_prefix(&mut ordered, limit);
            evidence.push(Scores {
                role: f.role,
                covered: ordered.len(),
                mean,
                deviation: sd,
                top: self.hits(&ordered, stamp.limit),
            });
            if ordered.is_empty() {
                continue;
            }
            let weight = if method == Fusion::VisualPriority && input.role == Role::Pictures {
                3
            } else {
                1
            };
            routes += weight;
            for (k, (idx, raw)) in ordered.into_iter().enumerate() {
                let value = match method {
                    Fusion::Standard
                    | Fusion::VisualPriority
                    | Fusion::Corroborated
                    | Fusion::Split => (raw - mean) / sd * weight as f32,
                    Fusion::Reciprocal => 1. / (60. + k as f32),
                };
                let (sum, high) = combined[idx].get_or_insert((0f32, f32::NEG_INFINITY));
                *sum += value;
                *high = high.max(value);
            }
        }
        let mut ordered = combined
            .into_iter()
            .enumerate()
            .filter_map(|(i, v)| {
                v.map(|(sum, high)| {
                    let mean = sum / routes as f32;
                    let score = if method == Fusion::Corroborated {
                        (mean + high) * 0.5
                    } else {
                        mean
                    };
                    (i, score)
                })
            })
            .collect::<Vec<_>>();
        sort_prefix(&mut ordered, stamp.limit);
        let ranking = Ranking {
            stamp: stamp.clone(),
            space: lookup.space.clone(),
            hits: self.hits(&ordered, stamp.limit),
            screened: ordered.len(),
            truncated: ordered.len() > stamp.limit,
        };
        ranking.check(stamp, lookup.space, lookup.allowed)?;
        Ok(Outcome { ranking, evidence })
    }
}

pub fn create(
    items: Vec<(AssetId, Revision)>,
    features: Vec<Feature>,
) -> Result<std::sync::Arc<dyn Matrix>> {
    Ok(std::sync::Arc::new(Index::new(items, features)?))
}
impl Matrix for Index {
    fn similar(&self, space: &Space, reference: &[f32], threshold: f32) -> Result<Vec<AssetId>> {
        let lane = self
            .features
            .iter()
            .find(|lane| lane.role == Role::Pictures)
            .ok_or(Error::ProviderUnavailable)?;
        if !lane.space.permits(space)
            || !normalized(reference, space.dimension)
            || !(0.0..=1.0).contains(&threshold)
        {
            return Err(Error::Blocked);
        }
        Ok(lane
            .rows
            .iter()
            .zip(lane.values.chunks_exact(space.dimension))
            .filter(|(_, v)| dot(v, reference) >= threshold)
            .map(|(idx, _)| self.items[*idx].0.clone())
            .collect())
    }
    fn score(&self, lookup: &Lookup<'_>, inputs: &[Input<'_>], method: Fusion) -> Result<Outcome> {
        Index::score(self, lookup, inputs, method)
    }
    fn vector(&self, id: &AssetId, revision: Revision, role: Role) -> Option<&[f32]> {
        Index::vector(self, id, revision, role)
    }
}

#[cfg(test)]
mod selection {
    use super::*;
    #[test]
    fn exact_prefix_matches_stable_sort_even_at_duplicate_boundaries() {
        for n in [1, 59, 60, 61, 199, 200, 201, 511, 512, 513, 3005] {
            let original = (0..n)
                .map(|i| (i, ((i * 31) % 17) as f32 - 8.))
                .collect::<Vec<_>>();
            let mut sorted = original.clone();
            sorted.sort_by(|a, b| b.1.partial_cmp(&a.1).unwrap());
            for limit in [1, 60, 200, n] {
                let mut test = original.clone();
                sort_prefix(&mut test, limit);
                assert_eq!(test[..limit.min(n)], sorted[..limit.min(n)]);
                test.sort_unstable_by_key(|pair| pair.0);
                assert_eq!(test, original);
            }
        }
        let mut signed = [(0, 0.), (1, -0.), (2, 0.)];
        sort_prefix(&mut signed, 2);
        assert_eq!((signed[0].0, signed[1].0), (0, 1));
    }
}

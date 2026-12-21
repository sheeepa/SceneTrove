//! Bounded in-memory cache for short evidence, owned by a single immutable generation.
//! Keys are asset identities already checked against that generation and the current scope.
use crate::encoding::{Batch, Budget, QueryEncoder, Task};
use shijing_domain::{
    AssetId, Error, Result,
    retrieval::{Hit, Space},
};
use std::{
    collections::HashMap,
    sync::{Arc, Mutex},
};

type Vector = Arc<[f32]>;
#[derive(Default)]
pub(crate) struct SubjectCache(Mutex<HashMap<AssetId, Vector>>);

impl SubjectCache {
    pub(super) fn fetch(
        &self,
        hits: &[&Hit],
        texts: &HashMap<AssetId, String>,
        encoder: &dyn QueryEncoder,
        space: &Space,
        budget: &Budget<'_>,
    ) -> Result<Vec<Vector>> {
        budget.check()?;
        let mut result = {
            let cache = self.0.lock().map_err(|_| Error::Blocked)?;
            hits.iter()
                .map(|h| cache.get(&h.id).cloned())
                .collect::<Vec<_>>()
        };
        let missing = result
            .iter()
            .enumerate()
            .filter_map(|(i, row)| row.is_none().then_some(i))
            .collect::<Vec<_>>();
        // Nothing enters the cache until this entire request has been checked. Never hold the lock across IPC.
        for chunk in missing.chunks(8) {
            budget.check()?;
            let inputs = chunk
                .iter()
                .map(|&i| texts.get(&hits[i].id).cloned().ok_or(Error::Blocked))
                .collect::<Result<Vec<_>>>()?;
            let rows = encoder.request(
                space,
                Batch {
                    task: Task::Documents,
                    texts: &inputs,
                    images: &[],
                },
                budget,
            )?;
            if rows.len() != chunk.len() {
                return Err(Error::Blocked);
            }
            for (&i, v) in chunk.iter().zip(rows) {
                if v.len() != space.dimension || (super::cosine(&v, &v)? - 1.).abs() > 0.002 {
                    return Err(Error::Blocked);
                }
                result[i] = Some(v.into());
            }
        }
        budget.check()?;
        let ready = result
            .into_iter()
            .collect::<Option<Vec<_>>>()
            .ok_or(Error::Blocked)?;
        if !missing.is_empty() {
            let mut cache = self.0.lock().map_err(|_| Error::Blocked)?;
            let limit = (8 * 1024 * 1024 / space.dimension.max(1) / 4).clamp(20, 2048);
            if cache.len() + missing.len() > limit {
                cache.clear();
            }
            for i in missing {
                cache.insert(hits[i].id.clone(), ready[i].clone());
            }
        }
        Ok(ready)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::sync::atomic::{AtomicUsize, Ordering};
    struct Fake(AtomicUsize);
    impl QueryEncoder for Fake {
        fn request(&self, _: &Space, batch: Batch<'_>, _: &Budget<'_>) -> Result<Vec<Vec<f32>>> {
            let n = self.0.fetch_add(1, Ordering::Relaxed);
            Ok(vec![
                if n == 1 {
                    vec![f32::NAN, 0.]
                } else {
                    vec![1., 0.]
                };
                batch.texts.len()
            ])
        }
    }
    #[test]
    fn bad_tail_cannot_seed_a_partial_subject_cache_and_new_generation_starts_empty() {
        let space = Space {
            model: "m".into(),
            revision: "1".into(),
            weights: [1; 32],
            protocol: [2; 32],
            dimension: 2,
            storage: "f32".into(),
            backend: "cpu".into(),
            metric: "cosine".into(),
            normalized: true,
        };
        let encoder = Fake(AtomicUsize::new(0));
        let data = (0..9)
            .map(|i| Hit {
                id: AssetId(i.to_string()),
                rank: i + 1,
                score: 1.,
                revision: shijing_domain::Revision(1),
            })
            .collect::<Vec<_>>();
        let texts = data
            .iter()
            .map(|h| (h.id.clone(), "subject".to_owned()))
            .collect();
        let hits = data.iter().collect::<Vec<_>>();
        let budget = Budget {
            deadline_ms: 10,
            now: &|| 1,
            cancelled: &|| false,
        };
        let cache = SubjectCache::default();
        assert!(
            cache
                .fetch(&hits, &texts, &encoder, &space, &budget)
                .is_err()
        );
        assert!(cache.0.lock().unwrap().is_empty());
        assert_eq!(
            cache
                .fetch(&hits, &texts, &encoder, &space, &budget)
                .unwrap()
                .len(),
            9
        );
        assert_eq!(
            cache
                .fetch(&hits[..2], &texts, &encoder, &space, &budget)
                .unwrap()
                .len(),
            2
        );
        assert_eq!(encoder.0.load(Ordering::Relaxed), 4);
        assert!(
            cache
                .fetch(
                    &hits,
                    &texts,
                    &encoder,
                    &space,
                    &Budget {
                        deadline_ms: 0,
                        ..budget
                    }
                )
                .is_err()
        );
        let new = SubjectCache::default();
        assert_eq!(
            new.fetch(&hits[..1], &texts, &encoder, &space, &budget)
                .unwrap()
                .len(),
            1
        );
        assert_eq!(encoder.0.load(Ordering::Relaxed), 5);
    }
}

//! A query is never parsed here. Compare model evidence from the same scoped gallery.
//! Corrections are reflected in the active document and in the short subject view.
use crate::{
    encoding::{Budget, QueryEncoder},
    indexer::Generation,
    matrix::{Input, Outcome},
    semantic::Lookup,
};
use shijing_domain::{
    AssetId, Error, Result,
    binding::Role,
    catalog::SearchMode,
    judgment::{Assessment, Judgment, Refinement},
    retrieval::{Hit, Ranking, Stamp},
};
use std::collections::HashMap;
#[path = "shortlist.rs"]
mod shortlist;
#[path = "subject_cache.rs"]
mod subject_cache;
pub(crate) use subject_cache::SubjectCache;

#[derive(Clone, Copy, Debug, Default)]
pub struct Signals {
    pub document: Option<f32>,
    pub picture: Option<f32>,
    pub visual: Option<f32>,
    pub subject: Option<f32>,
    pub contrast: Option<f32>,
    pub predicted: bool,
    pub rank: usize,
    pub score: f32,
}
#[derive(Clone, Debug, Default)]
pub struct Trace {
    pub mode: SearchMode,
    pub screened: usize,
    pub candidates: usize,
    pub excluded: usize,
    pub insufficient: usize,
    pub refined: usize,
    pub reference: Option<crate::reference::Mode>,
    pub removed: usize,
    pub signals: HashMap<AssetId, Signals>,
}
#[derive(Clone, Debug)]
pub struct Survey {
    pub ranking: Ranking,
    pub assessment: Option<Assessment>,
    pub fast_order: Option<Refinement>,
    pub order: Option<Refinement>,
    pub trace: Option<Trace>,
}
impl Survey {
    pub fn raw(ranking: Ranking) -> Self {
        Self {
            ranking,
            assessment: None,
            fast_order: None,
            order: None,
            trace: None,
        }
    }
    pub(crate) fn renew(&mut self, stamp: &Stamp) {
        self.ranking.stamp = stamp.clone();
        if let Some(a) = self.assessment.as_mut() {
            a.stamp = stamp.clone();
        }
        for order in self.fast_order.iter_mut().chain(self.order.iter_mut()) {
            order.stamp = stamp.clone();
        }
    }
}

fn cosine(a: &[f32], b: &[f32]) -> Result<f32> {
    if a.len() != b.len() || a.is_empty() {
        return Err(Error::Blocked);
    }
    let sum = a.iter().zip(b).map(|(x, y)| x * y).sum::<f32>();
    if !sum.is_finite() || sum.abs() > 1.003 {
        return Err(Error::Blocked);
    }
    Ok(sum)
}

#[derive(Debug, Clone, Copy)]
pub struct MinimumScores {
    pub document: f32,
    pub picture: f32,
    pub presence: f32,
}
fn contrast(value: &Signals) -> Option<Judgment> {
    // Compare only vectors with identical recipes. A missing lane cannot cancel an exclusion.
    if let Some(margin) = value.contrast {
        if margin <= 0.0 {
            return Some(Judgment::Forbidden);
        }
        if margin < 0.012 {
            return Some(Judgment::Insufficient);
        }
    }
    None
}
fn verdict(value: &Signals, peak: f32, size: usize, calibrated: Option<MinimumScores>) -> Judgment {
    if let Some(decision) = contrast(value) {
        return decision;
    }
    if size >= 32 && value.score < (peak * 0.42).max(1.5) {
        return Judgment::Insufficient;
    }
    if let Some(floor) = calibrated
        && !value.picture.is_some_and(|v| v >= floor.picture)
        && !value.document.is_some_and(|v| v >= floor.document)
    {
        return Judgment::Insufficient;
    }
    Judgment::Confirmed
}

pub struct Evidence<'a> {
    pub generation: &'a Generation,
    pub encoder: &'a dyn QueryEncoder,
    pub budget: &'a Budget<'a>,
    pub request: &'a Lookup<'a>,
    pub inputs: &'a [Input<'a>],
    pub negative: &'a [Input<'a>],
}
impl Evidence<'_> {
    fn signals(&self, hit: &Hit) -> Result<Signals> {
        let g = self.generation;
        let mut signals = Signals {
            predicted: g.descriptions.contains_key(&hit.id),
            rank: hit.rank,
            score: hit.score,
            ..Default::default()
        };
        for lane in self.inputs {
            let Some(v) = g.matrix.vector(&hit.id, hit.revision, lane.role) else {
                continue;
            };
            let raw = cosine(lane.vector, v)?;
            match lane.role {
                Role::Documents => signals.document = Some(raw),
                Role::Pictures if signals.picture.is_some() => signals.visual = Some(raw),
                Role::Pictures => signals.picture = Some(raw),
                Role::VisualNeighbors => signals.visual = Some(raw),
            }
            if !self.negative.is_empty() && lane.role != Role::VisualNeighbors {
                let neg = self
                    .negative
                    .iter()
                    .find(|s| s.role == lane.role && s.space.permits(lane.space))
                    .ok_or(Error::Blocked)?;
                let margin = raw - cosine(neg.vector, v)?;
                signals.contrast = Some(signals.contrast.map_or(margin, |m| m.min(margin)));
            }
        }
        if signals.document.is_none() && signals.picture.is_none() && signals.visual.is_none() {
            return Err(Error::Blocked);
        }
        Ok(signals)
    }
    pub fn evaluate(
        &self,
        mode: SearchMode,
        result: Outcome,
        corroborated: bool,
    ) -> Result<Survey> {
        let q = self.request;
        let ranking = result.ranking;
        ranking.check(q.stamp, q.space, q.allowed)?;
        let peak = ranking.hits.first().map_or(0., |h| h.score);
        let mut trace = Trace {
            mode,
            screened: ranking.screened,
            candidates: ranking.hits.len(),
            ..Default::default()
        };
        let mut assessed = Vec::new();
        let mut fast = Vec::new();
        let calibrated = if q.stamp.reference.is_none() {
            self.generation.text_floor
        } else {
            None
        };
        let confidence = calibrated
            .filter(|_| corroborated)
            .map(|floor| shortlist::Calibration {
                floor,
                lanes: &result.evidence,
                peak,
            });
        let mut present = confidence.is_none();
        for hit in &ranking.hits {
            let value = self.signals(hit)?;
            let decision = if let Some(ref band) = confidence {
                let verdict = band.assess(&value);
                present |= verdict == Judgment::Confirmed && band.strong(&value);
                verdict
            } else if mode.assessed() {
                verdict(&value, peak, ranking.screened, calibrated)
            } else {
                Judgment::Confirmed
            };
            match decision {
                Judgment::Forbidden => trace.excluded += 1,
                Judgment::Insufficient => trace.insufficient += 1,
                Judgment::Confirmed => {
                    trace.signals.insert(hit.id.clone(), value);
                    fast.push(hit);
                }
            }
            if mode.assessed() {
                assessed.push((hit.id.clone(), hit.revision, decision));
            }
        }
        self.budget.check()?;
        if !present {
            for (_, _, v) in &mut assessed {
                if *v == Judgment::Confirmed {
                    *v = Judgment::Insufficient;
                }
            }
            trace.insufficient += fast.len();
            trace.signals.clear();
            fast.clear();
        }
        let assessment = mode.assessed().then(|| Assessment {
            stamp: q.stamp.clone(),
            assessed,
        });
        fast.truncate(20);
        let fast_order = if corroborated && fast.len() > 1 {
            let scores = fast.iter().map(|h| h.score).collect::<Vec<_>>();
            Some(Refinement {
                stamp: q.stamp.clone(),
                issued: fast.iter().map(|h| (h.id.clone(), h.revision)).collect(),
                permutation: shortlist::diverse(self.generation.matrix.as_ref(), &fast, &scores)?,
            })
        } else {
            None
        };
        let mut order = None;
        if mode == SearchMode::Deep && !fast.is_empty() {
            // A bad, late or cancelled refinement can never partially update the fast list.
            if let Ok((permutation, scores)) = self.refine(&fast, corroborated, &trace.signals) {
                for (hit, score) in fast.iter().zip(scores) {
                    trace
                        .signals
                        .get_mut(&hit.id)
                        .ok_or(Error::Blocked)?
                        .subject = Some(score);
                }
                order = Some(Refinement {
                    stamp: q.stamp.clone(),
                    issued: fast.iter().map(|h| (h.id.clone(), h.revision)).collect(),
                    permutation,
                });
            }
        }
        Ok(Survey {
            ranking,
            assessment,
            fast_order,
            order,
            trace: Some(trace),
        })
    }

    fn refine(
        &self,
        hits: &[&Hit],
        corroborated: bool,
        evidence: &HashMap<AssetId, Signals>,
    ) -> Result<(Vec<usize>, Vec<f32>)> {
        let now = self.budget.now;
        let budget = Budget {
            now,
            cancelled: self.budget.cancelled,
            deadline_ms: self.budget.deadline_ms.min(now().saturating_add(2000)),
        };
        let lane = self
            .inputs
            .iter()
            .find(|x| x.role == Role::Documents)
            .ok_or(Error::ProviderUnavailable)?;
        let vectors = self.generation.subject_cache.fetch(
            hits,
            &self.generation.subjects,
            self.encoder,
            lane.space,
            &budget,
        )?;
        let subject = vectors
            .iter()
            .map(|v| cosine(lane.vector, v))
            .collect::<Result<Vec<_>>>()?;
        let scores = hits.iter().map(|h| h.score).collect::<Vec<_>>();
        let permutation = if corroborated {
            let signals = hits
                .iter()
                .map(|h| evidence.get(&h.id).copied().ok_or(Error::Blocked))
                .collect::<Result<Vec<_>>>()?;
            let revised = consensus(&signals, &subject);
            shortlist::diverse(self.generation.matrix.as_ref(), hits, &revised)?
        } else {
            reorder(&scores, &subject)
        };
        budget.check()?;
        Ok((permutation, subject))
    }
}

// Tiny variance within a short list is not evidence of a large difference in identity.
// Only a clear subject outlier can earn a bonus, bounded in units of the primary score.
fn boost(fast: &[f32], subject: &[f32]) -> Vec<f32> {
    let n = subject.len().max(1) as f32;
    let mean = subject.iter().sum::<f32>() / n;
    let spread = (subject.iter().map(|x| (x - mean).powi(2)).sum::<f32>() / n).sqrt();
    fast.iter()
        .zip(subject)
        .map(|(&score, &sim)| score + ((sim - mean - spread.max(0.01)) * 2.).clamp(0., 0.2))
        .collect()
}

// Agreement is checked separately within each lane. An above-average noun cannot
// erase contradictory evidence from the whole document or the actual picture.
fn consensus(signals: &[Signals], subject: &[f32]) -> Vec<f32> {
    let average = |field: fn(&Signals) -> Option<f32>| {
        let mut values = signals.iter().filter_map(field).peekable();
        values.peek()?;
        let (sum, n) = values.fold((0., 0usize), |(sum, n), v| (sum + v, n + 1));
        Some(sum / n as f32)
    };
    let document = average(|s| s.document);
    let picture = average(|s| s.picture);
    let raw = signals.iter().map(|s| s.score).collect::<Vec<_>>();
    let mut revised = boost(&raw, subject);
    for (value, rank) in signals.iter().zip(&mut revised) {
        if !value
            .document
            .zip(document)
            .is_some_and(|(v, mean)| v >= mean)
            || !value
                .picture
                .zip(picture)
                .is_some_and(|(v, mean)| v >= mean)
        {
            *rank = value.score;
        }
    }
    revised
}

fn reorder(fast: &[f32], subject: &[f32]) -> Vec<usize> {
    let scores = boost(fast, subject);
    let mut order = (0..scores.len()).collect::<Vec<_>>();
    order.sort_by(|&i, &j| scores[j].total_cmp(&scores[i]));
    order
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_verdict_applies_to_the_last_page_and_requires_an_alternative() {
        let strong = Signals {
            score: 2.9,
            document: Some(0.7),
            picture: Some(0.72),
            ..Default::default()
        };
        let floor = Some(MinimumScores {
            document: 0.6,
            picture: 0.68,
            presence: 0.7,
        });
        for rank in 1..=200 {
            for (margin, expected) in [
                (0.0, Judgment::Forbidden),
                (-0.02, Judgment::Forbidden),
                (0.011, Judgment::Insufficient),
                (0.02, Judgment::Confirmed),
            ] {
                let s = Signals {
                    rank,
                    contrast: Some(margin),
                    ..strong
                };
                assert_eq!(verdict(&s, 4., 250, floor), expected);
            }
        }
        let low = Signals {
            picture: None,
            document: Some(0.59),
            ..strong
        };
        assert_eq!(verdict(&low, 4., 5, floor), Judgment::Insufficient);
        assert_eq!(verdict(&strong, 10., 250, floor), Judgment::Insufficient);
        assert_eq!(verdict(&strong, 4., 250, floor), Judgment::Confirmed);
    }
    #[test]
    fn a_subject_needs_both_lanes_for_extra_credit() {
        let mut values = [Signals {
            document: Some(0.7),
            picture: Some(0.6),
            score: 1.,
            ..Default::default()
        }; 4];
        for pair in [
            (Some(0.8), None),
            (Some(0.8), Some(0.1)),
            (Some(0.2), Some(0.9)),
        ] {
            (values[0].document, values[0].picture) = pair;
            assert_eq!(consensus(&values, &[0.9, 0.2, 0.2, 0.2]), vec![1.; 4]);
        }
        values[0].document = Some(0.8);
        assert_eq!(
            consensus(&values, &[0.9, 0.2, 0.2, 0.2]),
            vec![1.2, 1., 1., 1.]
        );
    }
    #[test]
    fn a_cluster_of_similar_subjects_must_not_displace_the_stronger_leader() {
        // The two high subject values are near-ties. The fourth entry must not
        // change the winner just by increasing the variance.
        assert_eq!(
            reorder(&[0.92, 0.89, 0.6, 0.5], &[0.70, 0.81, 0.80, 0.35]),
            [0, 1, 2, 3]
        );
    }
    #[test]
    fn a_negligible_subject_gap_must_not_overturn_a_clear_lead() {
        assert_eq!(
            reorder(&[0.90, 0.86, 0.40], &[0.77, 0.7701, 0.77]),
            [0, 1, 2]
        );
    }
    #[test]
    fn duplicated_scores_keep_order_and_real_subject_evidence_can_rerank() {
        assert_eq!(reorder(&[0., 0., 0.], &[1., 1., 1.]), [0, 1, 2]);
        assert_eq!(reorder(&[0.81, 0.80, 0.5], &[0.4, 0.92, 0.4]), [1, 0, 2]);
        assert!(cosine(&[f32::NAN], &[1.]).is_err());
        assert!(cosine(&[], &[]).is_err());
        assert!(cosine(&[1.], &[1., 1.]).is_err());
    }
}

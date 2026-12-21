//! Evidence for one authorized request. No labels, query strings or unrelated sources.
use super::{MinimumScores, Signals, cosine};
use crate::matrix::{Matrix, Scores};
use shijing_domain::{Result, binding::Role, judgment::Judgment, retrieval::Hit};

pub(super) struct Calibration<'a> {
    pub lanes: &'a [Scores],
    pub floor: MinimumScores,
    pub peak: f32,
}

impl Calibration<'_> {
    /// Standard deviations are lane-local. Absent or constant lanes cannot corroborate a claim.
    fn observations(&self, value: &Signals) -> Option<(f32, f32)> {
        let z = |role, raw: Option<f32>| {
            let lane = self.lanes.iter().find(|s| s.role == role)?;
            if lane.covered < 32 || lane.deviation <= 1e-6 {
                return None;
            }
            Some((raw? - lane.mean) / lane.deviation)
        };
        Some((
            z(Role::Documents, value.document)?,
            z(Role::Pictures, value.picture)?,
        ))
    }

    pub fn strong(&self, value: &Signals) -> bool {
        value.document.is_some_and(|d| d >= self.floor.document)
            || value.picture.is_some_and(|p| p >= self.floor.presence)
            || self
                .observations(value)
                .is_some_and(|(d, p)| d.min(p) >= 4.)
    }

    pub fn assess(&self, value: &Signals) -> Judgment {
        // A strong result on an unrelated lane must never override an explicit exclusion.
        if let Some(decision) = super::contrast(value) {
            return decision;
        }
        let pair = self.observations(value);
        let agreement = pair.map(|(d, p)| d.min(p));
        // The stronger lane can lift a relevant variant. Retain the visual
        // control's minimum evidence unless the document is itself an outlier.
        // No preview yields no negative visual evidence.
        if pair.is_some_and(|(d, p)| d < 5. && (d + 3. * p) * 0.25 < (self.peak * 0.42).max(1.5)) {
            return Judgment::Insufficient;
        }
        let supported = value.picture.is_some_and(|p| p >= self.floor.picture)
            || value.document.is_some_and(|d| d >= self.floor.document)
            || agreement.is_some_and(|z| z >= 3.);
        if !supported
            || value.score < (self.peak * 0.6).max(1.5)
            || (value.score < 0.8 * self.peak && agreement.is_some_and(|z| z < 0.5))
        {
            Judgment::Insufficient
        } else {
            Judgment::Confirmed
        }
    }
}

fn similarity(index: &dyn Matrix, left: &Hit, right: &Hit) -> Result<f32> {
    let mut total = 0.;
    let mut count = 0;
    for role in [Role::Documents, Role::Pictures] {
        if let (Some(x), Some(y)) = (
            index.vector(&left.id, left.revision, role),
            index.vector(&right.id, right.revision, role),
        ) {
            total += cosine(x, y)?;
            count += 1;
        }
    }
    Ok(if count == 0 { 0. } else { total / count as f32 })
}

/// Maximal marginal relevance, strictly within the approved prefix. A similar variant
/// may move later in the list but is never removed. Equal keys keep their original order.
pub(super) fn diverse(index: &dyn Matrix, hits: &[&Hit], scores: &[f32]) -> Result<Vec<usize>> {
    spread(scores, |a, b| similarity(index, hits[a], hits[b]))
}

fn spread(
    scores: &[f32],
    mut similar: impl FnMut(usize, usize) -> Result<f32>,
) -> Result<Vec<usize>> {
    let mut remaining = scores.to_vec();
    let mut order = Vec::with_capacity(scores.len());
    while order.len() < scores.len() {
        let mut best = 0;
        for i in 1..remaining.len() {
            if remaining[i] > remaining[best] {
                best = i;
            }
        }
        order.push(best);
        remaining[best] = f32::NEG_INFINITY;
        for (j, score) in remaining.iter_mut().enumerate() {
            if score.is_finite() {
                let redundancy = (similar(best, j)? - 0.80).max(0.);
                *score = score.min(scores[j] - 4. * redundancy);
            }
        }
    }
    Ok(order)
}

#[cfg(test)]
mod tests {
    use super::*;
    fn lane(role: Role) -> Scores {
        Scores {
            role,
            covered: 100,
            mean: 0.5,
            deviation: 0.02,
            top: vec![],
        }
    }
    #[test]
    fn corroboration_preserves_an_outlier_below_the_absolute_floor_but_cannot_override_exclusion() {
        let lanes = [lane(Role::Pictures), lane(Role::Documents)];
        let limits = Calibration {
            lanes: &lanes,
            peak: 5.,
            floor: MinimumScores {
                picture: 0.615,
                document: 0.695,
                presence: 0.64,
            },
        };
        let mut s = Signals {
            document: Some(0.61),
            picture: Some(0.6),
            score: 5.,
            ..Default::default()
        };
        assert!(limits.strong(&s));
        assert_eq!(limits.assess(&s), Judgment::Confirmed);
        s.contrast = Some(-0.1);
        assert_eq!(limits.assess(&s), Judgment::Forbidden);
        s.contrast = Some(0.004);
        assert_eq!(limits.assess(&s), Judgment::Insufficient);
        s.contrast = None;
        s.picture = None;
        assert!(!limits.strong(&s));
        assert_eq!(limits.assess(&s), Judgment::Insufficient);
        s.picture = Some(0.63);
        s.document = Some(0.53);
        assert!(!limits.strong(&s));
    }
    #[test]
    fn a_document_lead_needs_visual_support_unless_the_document_itself_is_decisive() {
        let lanes = [
            Scores {
                mean: 0.64,
                ..lane(Role::Documents)
            },
            Scores {
                mean: 0.57,
                ..lane(Role::Pictures)
            },
        ];
        let limits = Calibration {
            lanes: &lanes,
            peak: 4.,
            floor: MinimumScores {
                picture: 0.615,
                document: 0.695,
                presence: 0.64,
            },
        };
        let mut misleading = Signals {
            score: 3.3,
            document: Some(0.72),
            picture: Some(0.58),
            ..Default::default()
        };
        assert_eq!(limits.assess(&misleading), Judgment::Insufficient);
        misleading.document = Some(0.76);
        assert_eq!(limits.assess(&misleading), Judgment::Confirmed);
        misleading.document = Some(0.72);
        misleading.picture = None;
        assert_eq!(limits.assess(&misleading), Judgment::Confirmed);
    }

    #[test]
    fn novelty_defers_variants_without_merging_ids_or_losing_the_tail() {
        assert_eq!(
            spread(&[5., 4.9, 4.7, 4.7], |a, b| Ok(if a == 0 && b == 1 {
                1.
            } else {
                0.
            }))
            .unwrap(),
            [0, 2, 3, 1]
        );
        assert_eq!(
            spread(&[2.; 20], |_, _| Ok(1.)).unwrap(),
            (0..20).collect::<Vec<_>>()
        );
        assert!(spread(&[1., 0.], |_, _| Err(shijing_domain::Error::Blocked)).is_err());
    }
}

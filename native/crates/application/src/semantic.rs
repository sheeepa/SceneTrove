//! Opt-in semantic retrieval. Issue the scope before encoding. Ranking only sees a vector.
use crate::{
    catalog::{CatalogRead, View},
    rank::{Coverage, RankProvider},
};
use shijing_domain::{
    AssetId, Error, Result, Revision,
    catalog::ScopeSpec,
    retrieval::{Space, Stamp},
};
use std::collections::HashMap;

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Channel {
    pub space: Space,
    pub config: u64,
    pub index: u64,
    pub epoch: u64,
    pub limit: usize,
    pub timeout_ms: u64,
}
pub struct Lookup<'a> {
    pub stamp: &'a Stamp,
    pub input: &'a [f32],
    pub space: &'a Space,
    pub allowed: &'a HashMap<&'a AssetId, Revision>,
}
use shijing_domain::{
    judgment::{Assessment, ImageGrant, Judgment, Refinement},
    retrieval::{Hit, Ranking},
};
pub trait Verifier {
    fn assess(&self, request: &Lookup<'_>, ranked: &Ranking) -> Result<Assessment>;
    fn refine(&self, _: &Lookup<'_>, _: &[Hit]) -> Result<Option<Refinement>> {
        Ok(None)
    }
}
pub struct Query<'a> {
    pub image: Option<&'a ImageGrant>,
    pub id: &'a str,
    pub instance: &'a str,
    pub filter: &'a ScopeSpec,
    pub now: &'a dyn Fn() -> u64,
    pub cancelled: &'a dyn Fn() -> bool,
}
pub fn discover(
    catalog: &dyn CatalogRead,
    provider: &dyn RankProvider,
    q: &Query<'_>,
) -> Result<(View, Coverage, Option<u64>)> {
    let (view, coverage, index, _) = discover_with_trace(catalog, provider, q)?;
    Ok((view, coverage, index))
}
pub type Discovery = (View, Coverage, Option<u64>, Option<crate::screen::Trace>);
pub fn discover_with_trace(
    catalog: &dyn CatalogRead,
    provider: &dyn RankProvider,
    q: &Query<'_>,
) -> Result<Discovery> {
    let fallback = || {
        if q.image.is_some() || !q.filter.without.is_empty() {
            return Err(Error::ProviderUnavailable);
        }
        catalog
            .view(q.filter)
            .map(|v| (v, Coverage::Fallback, None, None))
    };
    if (q.cancelled)() {
        return Err(Error::ListExpired);
    }
    if q.filter
        .reference
        .is_some_and(|token| q.image.is_none_or(|g| g.token != token))
    {
        return Err(Error::CapabilityDenied);
    }
    let Some(c) = provider.channel_for(q.filter.reference) else {
        return fallback();
    };
    if q.id.is_empty()
        || q.instance.is_empty()
        || (q.filter.name.trim().is_empty() && q.image.is_none())
        || c.epoch == 0
        || c.config == 0
        || c.index == 0
        || !c.space.supported()
        || c.limit == 0
        || c.limit > 200
        || c.timeout_ms == 0
        || c.timeout_ms > 5000
    {
        return fallback();
    }
    let mut restricted = q.filter.clone();
    restricted.name.clear();
    let mut view = catalog.view(&restricted)?;
    let version = &view.version;
    let now = (q.now)();
    let stamp = Stamp {
        request: q.id.into(),
        reference: q.image.map(|g| g.token),
        scope_handle: format!("{}-{}-{}", q.instance, version.scope, q.id),
        scope: version.scope,
        catalog: version.catalog,
        evidence: version.catalog,
        index: c.index,
        config: c.config,
        epoch: c.epoch,
        limit: c.limit,
        deadline_ms: now.saturating_add(c.timeout_ms),
    };
    let mut allowed = view
        .positions
        .iter()
        .map(|&n| {
            let a = &view.records.rows[n as usize];
            (&a.id, a.rev)
        })
        .collect::<HashMap<_, _>>();
    if (q.cancelled)() {
        return Err(Error::ListExpired);
    }
    let before = allowed.len();
    if let Some(image) = q.image {
        image.validate(q.instance, &stamp, &allowed, now)?;
        allowed.retain(|id, _| !image.omitted(id));
    }
    if allowed.is_empty() {
        view.positions.clear();
        return Ok((view, Coverage::EmptyScope, Some(c.index), None));
    }
    let encoded = provider.encode_for(
        &q.filter.name,
        stamp.reference,
        &c.space,
        &crate::encoding::Budget {
            deadline_ms: stamp.deadline_ms,
            now: q.now,
            cancelled: q.cancelled,
        },
    );
    if (q.cancelled)() {
        return Err(Error::ListExpired);
    }
    let fresh = || -> Result<()> {
        if (q.cancelled)() {
            return Err(Error::ListExpired);
        }
        if q.image.is_some_and(|g| g.expires_ms <= (q.now)()) {
            return Err(Error::CapabilityDenied);
        }
        let current = catalog.current_version()?;
        if current.scope != version.scope || current.catalog != version.catalog {
            return Err(Error::ScopeChanged);
        }
        if provider.channel_for(q.filter.reference).as_ref() != Some(&c) {
            return Err(Error::ListExpired);
        }
        Ok(())
    };
    fresh()?;
    let Ok(crate::rank::Embeddings {
        primary: vector,
        extra,
    }) = encoded
    else {
        return fallback();
    };
    if vector.len() != c.space.dimension
        || !vector.iter().all(|n| n.is_finite())
        || (vector.iter().map(|v| v * v).sum::<f32>() - 1.0).abs() > 0.002
        || (q.now)() >= stamp.deadline_ms
    {
        return fallback();
    }
    let lookup = Lookup {
        stamp: &stamp,
        input: &vector,
        space: &c.space,
        allowed: &allowed,
    };
    let ranked = provider.survey(
        &lookup,
        &extra,
        q.filter,
        &crate::encoding::Budget {
            deadline_ms: stamp.deadline_ms,
            now: q.now,
            cancelled: q.cancelled,
        },
    );
    fresh()?;
    let Ok(crate::screen::Survey {
        ranking: mut result,
        assessment,
        fast_order,
        order,
        mut trace,
    }) = ranked
    else {
        return fallback();
    };
    if (q.now)() >= stamp.deadline_ms || result.check(&stamp, &c.space, &allowed).is_err() {
        return fallback();
    }
    if let Some(t) = trace.as_mut() {
        t.removed = before - allowed.len();
    }
    let mut disposition = None;
    if q.filter.mode.assessed() {
        let proof = assessment.ok_or(Error::ProviderUnavailable)?;
        result.hits = proof.retain(&stamp, &result.hits)?;
        let info = trace.as_mut().ok_or(Error::ProviderUnavailable)?;
        if result.hits.is_empty() {
            disposition = Some(
                if proof.assessed.iter().any(|v| v.2 == Judgment::Insufficient) {
                    Coverage::Insufficient
                } else if result.truncated || result.screened < allowed.len() {
                    Coverage::Partial
                } else {
                    Coverage::Rejected
                },
            );
        } else {
            let count = result.hits.len().min(20);
            let prefix = &mut result.hits[..count];
            if q.filter.mode == shijing_domain::catalog::SearchMode::Deep
                && order.is_some_and(|v| v.apply(&stamp, prefix, (q.now)()))
            {
                info.refined = count;
            } else {
                if fast_order.is_some_and(|v| !v.apply(&stamp, prefix, (q.now)())) {
                    return Err(Error::ListExpired);
                }
                for value in info.signals.values_mut() {
                    value.subject = None;
                }
            }
        }
    } else if let Some(verifier) = provider.verifier() {
        let response = verifier.assess(&lookup, &result);
        fresh()?;
        let Ok(proof) = response else {
            return Err(Error::ProviderUnavailable);
        };
        if (q.now)() >= stamp.deadline_ms {
            return Err(Error::ProviderUnavailable);
        }
        result.hits = proof.retain(&stamp, &result.hits)?;
        if result.hits.is_empty() {
            disposition = Some(
                if proof.assessed.iter().any(|v| v.2 == Judgment::Insufficient) {
                    Coverage::Insufficient
                } else if result.truncated || result.screened < allowed.len() {
                    Coverage::Partial
                } else {
                    Coverage::Rejected
                },
            );
        } else if let Ok(Some(order)) = verifier.refine(&lookup, &result.hits) {
            order.apply(&stamp, &mut result.hits, (q.now)());
        }
    }
    fresh()?;
    // The issued set was checked again above. Resolve only those checked identities.
    view.positions = result
        .hits
        .iter()
        .map(|hit| view.records.position(&hit.id, hit.revision))
        .collect::<Result<Vec<_>>>()?;
    let coverage = if result.truncated || result.screened < allowed.len() {
        Coverage::Partial
    } else {
        Coverage::Verified
    };
    Ok((view, disposition.unwrap_or(coverage), Some(c.index), trace))
}

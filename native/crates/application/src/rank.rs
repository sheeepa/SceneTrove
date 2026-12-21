use shijing_domain::{AssetId, Error, Result, catalog::Asset};
use std::collections::{HashMap, HashSet};

#[derive(Clone, Debug)]
pub struct Reference {
    pub id: AssetId,
    pub rev: u64,
    pub scope: u64,
    pub expires: u64,
}
pub struct Request<'a> {
    pub query: &'a str,
    pub scope: u64,
    pub index: u64,
    pub candidates: Vec<AssetId>,
    pub reference: Option<Reference>,
    pub limit: usize,
    pub deadline: u64,
}
pub struct Response {
    pub query: String,
    pub scope: u64,
    pub index: u64,
    pub ranked: Vec<(AssetId, f32)>,
    pub truncated: bool,
    pub covered: usize,
}
pub struct Embeddings {
    pub primary: Vec<f32>,
    pub extra: Vec<(shijing_domain::retrieval::Space, Vec<f32>)>,
}
pub trait RankProvider: Send + Sync {
    fn encode_for(
        &self,
        text: &str,
        image: Option<shijing_domain::binding::Digest>,
        space: &shijing_domain::retrieval::Space,
        budget: &crate::encoding::Budget<'_>,
    ) -> Result<Embeddings> {
        // This adapter forwards the already issued deadline. The caller validates it
        // after encoding. Implementations that wait on a queue check their own remaining budget.
        if (budget.cancelled)() {
            return Err(Error::ListExpired);
        }
        let deadline = budget.deadline_ms;
        let primary = if let Some(token) = image {
            self.encode_image(
                token,
                (!text.trim().is_empty()).then_some(text),
                space,
                deadline,
            )?
        } else {
            self.encode_text(text, space, deadline)?
        };
        Ok(Embeddings {
            primary,
            extra: vec![],
        })
    }
    fn survey(
        &self,
        q: &crate::semantic::Lookup<'_>,
        extra: &[(shijing_domain::retrieval::Space, Vec<f32>)],
        spec: &shijing_domain::catalog::ScopeSpec,
        _: &crate::encoding::Budget<'_>,
    ) -> Result<crate::screen::Survey> {
        if spec.mode != shijing_domain::catalog::SearchMode::Raw || !spec.without.is_empty() {
            return Err(Error::ProviderUnavailable);
        }
        self.retrieve_scoped(q, extra, spec)
            .map(crate::screen::Survey::raw)
    }
    fn retrieve_scoped(
        &self,
        q: &crate::semantic::Lookup<'_>,
        extra: &[(shijing_domain::retrieval::Space, Vec<f32>)],
        _: &shijing_domain::catalog::ScopeSpec,
    ) -> Result<shijing_domain::retrieval::Ranking> {
        self.retrieve_with(q, extra)
    }
    fn retrieve_with(
        &self,
        r: &crate::semantic::Lookup<'_>,
        extra: &[(shijing_domain::retrieval::Space, Vec<f32>)],
    ) -> Result<shijing_domain::retrieval::Ranking> {
        if !extra.is_empty() {
            return Err(Error::ProviderUnavailable);
        }
        self.retrieve(r)
    }
    fn grant(
        &self,
        _: shijing_domain::binding::Digest,
        _: &str,
        _: u64,
    ) -> Result<std::sync::Arc<shijing_domain::judgment::ImageGrant>> {
        Err(Error::ProviderUnavailable)
    }
    fn channel_for(
        &self,
        _: Option<shijing_domain::binding::Digest>,
    ) -> Option<crate::semantic::Channel> {
        self.channel()
    }
    fn channel(&self) -> Option<crate::semantic::Channel> {
        None
    }
    fn encode_text(
        &self,
        _: &str,
        _: &shijing_domain::retrieval::Space,
        _: u64,
    ) -> Result<Vec<f32>> {
        Err(Error::ProviderUnavailable)
    }
    fn encode_image(
        &self,
        _: shijing_domain::binding::Digest,
        _: Option<&str>,
        _: &shijing_domain::retrieval::Space,
        _: u64,
    ) -> Result<Vec<f32>> {
        Err(Error::ProviderUnavailable)
    }
    fn verifier(&self) -> Option<&dyn crate::semantic::Verifier> {
        None
    }
    fn retrieve(
        &self,
        _: &crate::semantic::Lookup<'_>,
    ) -> Result<shijing_domain::retrieval::Ranking> {
        Err(Error::ProviderUnavailable)
    }
    fn rank(&self, request: &Request) -> Result<Response>;
}
#[derive(Clone, Copy, PartialEq, Eq, Debug, Default)]
pub enum Coverage {
    #[default]
    NameOnly,
    Fixture,
    Verified,
    Insufficient,
    Rejected,
    EmptyScope,
    Partial,
    Fallback,
    Cancelled,
    ReferenceExpired,
    UnknownExclusion,
}

pub fn refine(
    items: &mut [Asset],
    request: &Request,
    provider: &dyn RankProvider,
    now: impl Fn() -> u64,
    cancelled: impl Fn() -> bool,
) -> Coverage {
    if cancelled() {
        return Coverage::Cancelled;
    }
    if request.reference.as_ref().is_some_and(|r| {
        r.expires <= now()
            || r.scope != request.scope
            || !items.iter().any(|a| a.id == r.id && a.rev.0 == r.rev)
    }) {
        return Coverage::ReferenceExpired;
    }
    if request.deadline <= now() {
        return Coverage::Fallback;
    }
    let Ok(response) = provider.rank(request) else {
        return Coverage::Fallback;
    };
    if cancelled() {
        return Coverage::Cancelled;
    }
    if request
        .reference
        .as_ref()
        .is_some_and(|r| r.expires <= now())
    {
        return Coverage::ReferenceExpired;
    }
    if now() >= request.deadline
        || response.query != request.query
        || response.index != request.index
        || response.scope != request.scope
        || response.ranked.len() > request.limit
        || response.covered > items.len()
    {
        return Coverage::Fallback;
    }
    let allowed: HashSet<_> = request.candidates.iter().collect();
    let mut scores = HashMap::new();
    let mut partial = response.truncated || response.covered != items.len();
    for (id, score) in response.ranked {
        if !score.is_finite() || !allowed.contains(&id) || scores.contains_key(&id) {
            partial = true;
            continue;
        }
        scores.insert(id, score);
    }
    // A provider may only reorder a previously checked subset. Keep unscored items in base order.
    items.sort_by(|a, b| {
        let score = |id: &AssetId| scores.get(id).copied().unwrap_or(f32::NEG_INFINITY);
        score(&b.id).total_cmp(&score(&a.id))
    });
    if partial || scores.len() != items.len() {
        Coverage::Partial
    } else {
        Coverage::Fixture
    }
}

pub struct Offline;
impl RankProvider for Offline {
    fn rank(&self, _: &Request) -> Result<Response> {
        Err(Error::ProviderUnavailable)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use shijing_domain::{Revision, SourceId};
    use std::cell::Cell;
    struct Broken(bool);
    impl RankProvider for Broken {
        fn rank(&self, r: &Request) -> Result<Response> {
            Ok(Response {
                query: if self.0 {
                    "other".into()
                } else {
                    r.query.into()
                },
                index: r.index,
                scope: r.scope,
                covered: 1,
                truncated: true,
                ranked: vec![
                    (AssetId("x".into()), 8.),
                    (AssetId("b".into()), 2.),
                    (AssetId("b".into()), 3.),
                    (AssetId("a".into()), f32::NAN),
                ],
            })
        }
    }
    fn sample(s: &str) -> Asset {
        Asset {
            id: AssetId(s.into()),
            source: SourceId("ok".into()),
            name: s.into(),
            key: s.into(),
            kind: "staticMesh".into(),
            form: "whole".into(),
            components: None,
            variant: None,
            height_mm: None,
            evidence: vec![1],
            rev: Revision(1),
        }
    }
    #[test]
    fn reordering_is_scope_preserving_and_cancellable() {
        let base = [sample("a"), sample("b")];
        let mut list = base.clone();
        let mut req = Request {
            query: "q",
            scope: 1,
            index: 1,
            deadline: 100,
            reference: None,
            limit: 4,
            candidates: base.iter().map(|a| a.id.clone()).collect(),
        };
        assert_eq!(
            refine(&mut list, &req, &Broken(true), || 0, || false),
            Coverage::Fallback
        );
        let done = Cell::new(false);
        assert_eq!(
            refine(&mut list, &req, &Broken(false), || 0, || done.replace(true)),
            Coverage::Cancelled
        );
        let clock = Cell::new(0);
        assert_eq!(
            refine(
                &mut list,
                &req,
                &Broken(false),
                || clock.replace(101),
                || false
            ),
            Coverage::Fallback
        );
        assert_eq!(base, list);
        assert_eq!(
            refine(&mut list, &req, &Broken(false), || 0, || false),
            Coverage::Partial
        );
        assert_eq!(list, [sample("b"), sample("a")]);
        req.reference = Some(Reference {
            id: AssetId("a".into()),
            rev: 1,
            scope: 1,
            expires: 5,
        });
        assert_eq!(
            refine(&mut list, &req, &Broken(false), || 5, || false),
            Coverage::ReferenceExpired
        );
        req.reference.as_mut().unwrap().rev = 2;
        assert_eq!(
            refine(&mut list, &req, &Broken(false), || 1, || false),
            Coverage::ReferenceExpired
        );
        list.clone_from(&base);
        assert_eq!(
            refine(&mut list, &req, &Offline, || 0, || false),
            Coverage::ReferenceExpired
        );
        req.reference = None;
        assert_eq!(
            refine(&mut list, &req, &Offline, || 0, || false),
            Coverage::Fallback
        );
        assert_eq!(base, list);
    }
}

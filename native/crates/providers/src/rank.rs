use shijing_application::rank::{RankProvider, Request, Response};
use shijing_domain::Result;

// Stable identity order is deliberate: this exercises the boundary, not relevance quality.
pub struct FixtureRank;
impl RankProvider for FixtureRank {
    fn rank(&self, r: &Request) -> Result<Response> {
        let ranked = r
            .candidates
            .iter()
            .take(r.limit)
            .enumerate()
            .map(|(i, id)| (id.clone(), -(i as f32)))
            .collect::<Vec<_>>();
        Ok(Response {
            query: r.query.into(),
            scope: r.scope,
            index: r.index,
            covered: ranked.len(),
            truncated: ranked.len() < r.candidates.len(),
            ranked,
        })
    }
}

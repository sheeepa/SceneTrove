//! Relations describe a particular revision. Suggestions never mutate a file or choose a replacement.
use crate::{AssetId, catalog::Asset, provenance::Stamp};

pub struct Decision {
    pub root: AssetId,
    pub revision: u64,
    pub peer: AssetId,
    pub peer_revision: u64,
    pub action: String,
    pub stamp: Stamp,
}
pub struct Related {
    pub other: Option<Asset>,
    pub kind: String,
    pub role: String,
    pub preferred: bool,
    pub label: String,
}
pub struct History {
    pub revision: u64,
    pub bytes: Option<u64>,
    pub state: String,
    pub format: String,
    pub reason: String,
    pub content_known: bool,
    pub same_main: bool,
    pub same_inputs: bool,
}
pub struct UsedBy {
    pub title: String,
    pub primary: bool,
    pub position: usize,
    pub changed: bool,
}
pub struct Relations {
    pub stamp: Stamp,
    pub root: Asset,
    pub work: String,
    pub items: Vec<Related>,
    pub history: Vec<History>,
    pub uses: Vec<UsedBy>,
    pub truncated: bool,
    pub aliases: u64,
    pub undo: Option<(AssetId, u64)>,
}
pub struct Candidate {
    pub asset: Asset,
    pub size: Option<u64>,
    pub content: Option<Vec<u8>>,
    pub environment: Vec<(String, Option<Vec<u8>>)>,
    pub declined: bool,
    pub grouped: bool,
}
pub struct Pool {
    pub stamp: Stamp,
    pub main: Candidate,
    pub others: Vec<Candidate>,
    pub truncated: bool,
}
pub struct Match {
    pub asset: Asset,
    pub kind: &'static str,
    pub bytes: Option<u64>,
    pub distance: Option<u32>,
    pub same_dependencies: bool,
    pub declined: bool,
    pub grouped: bool,
}
pub struct Matches {
    pub stamp: Stamp,
    pub rows: Vec<Match>,
    pub scanned: usize,
    pub skipped: usize,
    pub limited: bool,
    pub duplicates: u64,
    pub potential: u64,
    pub review_bytes: u64,
}
/// Mean absolute difference on a compact, aspect-preserving color grid. Not a content test.
pub fn visual_difference(a: &[u8], b: &[u8]) -> Option<u32> {
    if a.len() != b.len() || a.len() != 3 * 16 * 16 {
        return None;
    }
    let sum = a
        .iter()
        .zip(b)
        .map(|(&x, &y)| x.abs_diff(y) as u32)
        .sum::<u32>();
    Some(sum.div_ceil(a.len() as u32))
}
pub fn classify(a: &Candidate, b: &Candidate, distance: Option<u32>) -> Option<&'static str> {
    if a.content.is_some() && a.content == b.content && a.size == b.size {
        return Some("identical");
    }
    if a.asset.name.to_lowercase() == b.asset.name.to_lowercase() {
        return Some(
            if a.asset.key.rsplit('.').next().map(str::to_lowercase)
                != b.asset.key.rsplit('.').next().map(str::to_lowercase)
            {
                "otherFormat"
            } else if a.content.is_some() && b.content.is_some() {
                "sameName"
            } else {
                "unverifiedName"
            },
        );
    }
    if distance.is_some_and(|n| n <= 15) {
        return Some("similar");
    }
    None
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn appearance_is_a_bounded_hint() {
        assert_eq!(visual_difference(&[], &[]), None);
        assert_eq!(visual_difference(&[10; 768], &[13; 768]), Some(3));
    }
}

//! Immutable numerical index. The score provider only receives the issued set and vectors.
use crate::semantic::Lookup;
use shijing_domain::{
    AssetId, Result, Revision,
    binding::Role,
    retrieval::{Hit, Ranking, Space},
};
use std::sync::Arc;

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Fusion {
    Standard,
    Reciprocal,
    VisualPriority,
    /// Equal contribution from the mean and strongest standardized observation.
    Corroborated,
    Split,
}

#[derive(Clone, Debug)]
pub struct Feature {
    pub role: Role,
    pub space: Space,
    /// Position in the shared, stable asset table. Missing pictures have no entry.
    pub rows: Vec<usize>,
    /// Unit vectors, contiguous and row-major.
    pub values: Vec<f32>,
}

pub struct Input<'a> {
    pub role: Role,
    pub space: &'a Space,
    pub vector: &'a [f32],
}

#[derive(Debug)]
pub struct Scores {
    pub role: Role,
    pub covered: usize,
    pub mean: f32,
    pub deviation: f32,
    pub top: Vec<Hit>,
}
#[derive(Debug)]
pub struct Outcome {
    pub ranking: Ranking,
    pub evidence: Vec<Scores>,
}

pub trait Matrix: Send + Sync {
    fn score(&self, lookup: &Lookup<'_>, inputs: &[Input<'_>], method: Fusion) -> Result<Outcome>;
    fn similar(&self, space: &Space, reference: &[f32], threshold: f32) -> Result<Vec<AssetId>>;
    fn vector(&self, id: &AssetId, revision: Revision, role: Role) -> Option<&[f32]>;
}
pub type CreateMatrix = fn(Vec<(AssetId, Revision)>, Vec<Feature>) -> Result<Arc<dyn Matrix>>;

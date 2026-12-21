//! Private computation boundary. Paths, database handles and raw catalog permissions stay in Core.
use shijing_domain::{Result, binding::Digest, retrieval::Space};

#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum Task {
    Query,
    Documents,
    Pictures,
    Combined,
}
pub struct Batch<'a> {
    pub task: Task,
    pub texts: &'a [String],
    pub images: &'a [Vec<u8>],
}
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Device {
    Cpu,
    Cuda32,
    Cuda16,
}
pub trait EmbeddingProvider: Send + Sync {
    fn build(&self, space: &Space, batch: Batch<'_>, device: Device) -> Result<Vec<Vec<f32>>>;
    fn space(&self, model: &str) -> Result<Space>;
    fn encode(&self, space: &Space, batch: Batch<'_>) -> Result<Vec<Vec<f32>>>;
    fn unload(&self);
}
pub type Fingerprint = fn(&[u8]) -> Result<Digest>;

/// Plain frames over parent-owned handles. One in-flight exchange per worker.
/// A failed transport discards the worker, so no later request can receive its response.
#[derive(Clone, Copy, Debug, Eq, Hash, PartialEq)]
pub enum Worker {
    IndexText,
    IndexVision,
    Text,
    Vision,
    Caption,
    Cuda32,
    Cuda16,
    Vulkan,
}
impl Worker {
    pub fn background(self) -> bool {
        self.accelerated()
            || matches!(
                self,
                Worker::IndexText | Worker::IndexVision | Worker::Caption
            )
    }
    pub fn accelerated(self) -> bool {
        matches!(self, Worker::Cuda32 | Worker::Cuda16 | Worker::Vulkan)
    }
}
pub trait Compute: Send + Sync {
    fn available(&self) -> bool;
    fn can_caption(&self) -> bool {
        true
    }
    fn accelerator(&self) -> bool {
        false
    }
    fn gpu_recipe(&self) -> Result<Digest> {
        Err(shijing_domain::Error::ProviderUnavailable)
    }

    fn verify(&self) -> Result<()>;
    fn verified_count(&self) -> usize {
        0
    }
    fn reserve(&self, _: u64) -> Result<()> {
        Ok(())
    }
    fn exchange(
        &self,
        kind: Worker,
        model: &str,
        frame: Vec<u8>,
        timeout_ms: u64,
    ) -> Result<Vec<u8>>;
    fn unload(&self, kind: Worker);
    fn keep_text(&self, _: &[&str]) {}
}

/// Clock and cancellation facts come from the caller, including when an old window disconnects.
pub struct Budget<'a> {
    pub deadline_ms: u64,
    pub now: &'a dyn Fn() -> u64,
    pub cancelled: &'a dyn Fn() -> bool,
}
impl Budget<'_> {
    pub fn check(&self) -> Result<u64> {
        if (self.cancelled)() {
            return Err(shijing_domain::Error::ListExpired);
        }
        self.deadline_ms
            .checked_sub((self.now)())
            .filter(|n| *n > 0)
            .ok_or(shijing_domain::Error::ProviderUnavailable)
    }
}
pub trait QueryEncoder: Send + Sync {
    fn request(
        &self,
        space: &Space,
        batch: Batch<'_>,
        budget: &Budget<'_>,
    ) -> Result<Vec<Vec<f32>>>;
    fn encode(&self, space: &Space, text: &str, budget: &Budget<'_>) -> Result<Vec<f32>> {
        let mut reply = self.request(
            space,
            Batch {
                task: Task::Query,
                texts: &[text.to_owned()],
                images: &[],
            },
            budget,
        )?;
        if reply.len() != 1 {
            return Err(shijing_domain::Error::Blocked);
        }
        Ok(reply.remove(0))
    }
}

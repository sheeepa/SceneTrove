//! Validated protocol for the pinned CPU kit. The caller selects declared capabilities.
use crate::hybrid::normalized;
use serde::Deserialize;
use shijing_application::encoding::Device;
use shijing_application::encoding::{Batch, Compute, EmbeddingProvider, Fingerprint, Task, Worker};
use shijing_domain::{Error, Result, binding::Digest, retrieval::Space};
use std::sync::{
    Arc,
    atomic::{AtomicU64, Ordering},
};

pub const API: &str = "semantic-v1/encode-1";
#[derive(Clone, Copy)]
struct Entry {
    model: &'static str,
    rev: &'static str,
    weights: &'static str,
}
const REGISTRY: &[Entry] = &[
    Entry {
        model: "gem",
        rev: "f9972ac22e696a105c482202646979e33e4b5a1e",
        weights: "197a32965d4b1105faf060417baa899e193fb73cd401f42ec9295234d5553d79",
    },
    Entry {
        model: "bge",
        rev: "f03589ceff5aac7111bd60cfc7d497ca17ecac65",
        weights: "731cf5d88ed555a21ff2f2d9fa4db43b10489173ddd9178db3eecfd7a2bae044",
    },
    Entry {
        model: "dino",
        rev: "f9e44c814b77203eaa57a6bdbbd535f21ede1415",
        weights: "d73036b56966966d07975d696bde331762f37297e2f095de8cea0040c3aa0841",
    },
    Entry {
        model: "siglip",
        rev: "75de2d55ec2d0b4efc50b3e9ad70dba96a7b2fa2",
        weights: "612923381c76ec5a9bed335d1c48827e3f2e506ac31b044b63b2031fadee6a0b",
    },
];

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Reply {
    api: String,
    seq: String,
    key: String,
    vision: bool,
    role: String,
    device: String,
    ms: f64,
    values: Vec<Vec<f32>>,
}
pub struct Encoder {
    process: Arc<dyn Compute>,
    sequence: AtomicU64,
    hash: Fingerprint,
    abi: Digest,
}
impl Encoder {
    pub fn new(process: Arc<dyn Compute>, hash: Fingerprint, abi: Digest) -> Self {
        Self {
            process,
            sequence: AtomicU64::new(1),
            hash,
            abi,
        }
    }
}
impl EmbeddingProvider for Encoder {
    fn space(&self, model: &str) -> Result<Space> {
        let e = REGISTRY
            .iter()
            .find(|r| r.model == model)
            .ok_or(Error::ProviderUnavailable)?;
        let mut weights = [0; 32];
        for (k, v) in weights.iter_mut().enumerate() {
            *v =
                u8::from_str_radix(&e.weights[2 * k..2 * k + 2], 16).map_err(|_| Error::Blocked)?;
        }
        let protocol = (self.hash)(
            &[
                API.as_bytes(),
                self.abi.as_slice(),
                model.as_bytes(),
                b"cpu-f32-l2-cosine",
            ]
            .concat(),
        )?;
        Ok(Space {
            model: e.model.into(),
            revision: e.rev.into(),
            weights,
            protocol,
            dimension: 768,
            storage: "f32".into(),
            backend: "torch-2.9.1+cpu/transformers-5.21.1/fp32".into(),
            metric: "cosine".into(),
            normalized: true,
        })
    }
    fn encode(&self, space: &Space, batch: Batch<'_>) -> Result<Vec<Vec<f32>>> {
        self.infer(space, batch, Device::Cpu, false)
    }
    fn build(&self, space: &Space, batch: Batch<'_>, device: Device) -> Result<Vec<Vec<f32>>> {
        self.infer(space, batch, device, true)
    }
    fn unload(&self) {
        self.process.unload(Worker::Vision);
        self.process.unload(Worker::Text);
    }
}

impl Encoder {
    fn infer(
        &self,
        space: &Space,
        batch: Batch<'_>,
        device: Device,
        building: bool,
    ) -> Result<Vec<Vec<f32>>> {
        if device != Device::Cpu
            && (space.model != "gem" || !matches!(batch.task, Task::Pictures | Task::Documents))
        {
            return Err(Error::CapabilityDenied);
        }
        let key = &space.model;
        let vision = matches!(batch.task, Task::Pictures | Task::Combined);
        let n = batch.texts.len().max(batch.images.len());
        if !self.space(key)?.permits(space)
            || !(1..=8).contains(&n)
            || batch.images.len() != if vision { n } else { 0 }
            || batch.texts.len() != if batch.task == Task::Pictures { 0 } else { n }
            || batch
                .images
                .iter()
                .any(|x| x.is_empty() || x.len() > 16 * 1024 * 1024)
            || batch.images.iter().map(Vec::len).sum::<usize>() > 32 * 1024 * 1024
            || batch
                .texts
                .iter()
                .any(|t| t.trim().is_empty() || t.chars().count() > 2048)
            || (batch.task == Task::Combined && key != "gem")
            || (key == "bge" && vision)
            || (key == "dino" && !vision)
        {
            return Err(Error::InvalidInput);
        }
        let role = match batch.task {
            Task::Query => "query",
            Task::Documents => "documents",
            Task::Pictures => "pictures",
            Task::Combined => "combined",
        };
        let seq = self.sequence.fetch_add(1, Ordering::Relaxed).to_string();
        let mut frame = serde_json::to_vec(
            &serde_json::json!({"api":API,"seq":seq,"key":key,"vision":vision,"role":role,
        "texts":batch.texts,"sizes":batch.images.iter().map(Vec::len).collect::<Vec<_>>() }),
        )
        .map_err(|_| Error::InvalidInput)?;
        frame.push(b'\n');
        for png in batch.images {
            frame.extend_from_slice(png)
        }
        let (kind, expected) = match device {
            Device::Cpu => (
                match (building, vision) {
                    (true, false) => Worker::IndexText,
                    (true, true) => Worker::IndexVision,
                    (false, true) => Worker::Vision,
                    (false, false) => Worker::Text,
                },
                "cpu",
            ),
            Device::Cuda32 => (Worker::Cuda32, "cuda-fp32"),
            Device::Cuda16 => (Worker::Cuda16, "cuda-bf16"),
        };
        let output =
            self.process
                .exchange(kind, key, frame, if vision { 180_000 } else { 60_000 })?;
        let reply: Reply =
            serde_json::from_slice(&output).map_err(|_| Error::ProviderUnavailable)?;
        if reply.api != API
            || reply.seq != seq
            || reply.key != *key
            || reply.vision != vision
            || reply.role != role
            || reply.device != expected
            || !reply.ms.is_finite()
            || reply.ms < 0.
            || reply.values.len() != n
            || !reply.values.iter().all(|x| normalized(x, space.dimension))
        {
            return Err(Error::ProviderUnavailable);
        }
        Ok(reply.values)
    }
}

pub fn configure(
    code: u64,
    encoder: &dyn EmbeddingProvider,
) -> Result<shijing_application::indexer::Configuration> {
    use shijing_domain::binding::Role;
    let base = code & !112;
    let device = match code & 96 {
        0 => Device::Cpu,
        32 if base == 1 => Device::Cuda32,
        64 if base == 1 => Device::Cuda16,
        _ => return Err(Error::InvalidInput),
    };
    let (doc, picture) = match base {
        1 => ("gem", "gem"),
        2 | 3 => ("bge", "gem"),
        4 => ("siglip", "siglip"),
        _ => return Err(Error::InvalidInput),
    };
    let mut models = vec![
        (Role::Documents, encoder.space(doc)?),
        (Role::Pictures, encoder.space(picture)?),
    ];
    if base == 3 {
        models.push((Role::VisualNeighbors, encoder.space("dino")?));
    }
    Ok(shijing_application::indexer::Configuration {
        pictures: shijing_application::reference::Capabilities {
            shared: base == 1 || base == 4,
            native: base == 1,
            near: 0.995,
        },
        text_floor: (base == 1).then_some(shijing_application::screen::MinimumScores {
            document: 0.695,
            picture: 0.615,
            presence: 0.64,
        }),
        code,
        models,
        device,
    })
}

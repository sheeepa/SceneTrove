//! The reviewed seven-field recipe is independent of the embedding model.
use serde::Deserialize;
use shijing_application::{
    caption::{CaptionProvider, Label},
    encoding::{Compute, Fingerprint, Worker},
};
use shijing_domain::{Error, Result, binding::Digest};
use std::sync::Arc;

pub struct Captioner {
    pub compute: Arc<dyn Compute>,
    pub fingerprint: Fingerprint,
    pub backend: Digest,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Reply {
    api: String,
    device: String,
    image: String,
    fields: Fields,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Fields {
    object: String,
    part: String,
    colors: String,
    materials: String,
    wear: String,
    structure: String,
    style: String,
}
impl CaptionProvider for Captioner {
    fn recipe(&self) -> Result<Digest> {
        (self.fingerprint)(&[b"caption-1:Qwen3-VL-2B-Instruct-GGUF:52d6c8ffea26cc873ac5ad116f8631268d7eb503:Q4_K_M:F16:cpu".as_slice(),
            &self.backend].concat())
    }
    fn describe(&self, png: &[u8], image: Digest, gpu: bool) -> Result<Label> {
        if png.is_empty() || png.len() > 16777216 || (self.fingerprint)(png)? != image {
            return Err(Error::InvalidInput);
        }
        let h: String = image.iter().map(|b| format!("{b:02x}")).collect();
        let mut frame =
            serde_json::to_vec(&serde_json::json!({"api":"caption-1","size":png.len(),"image":h}))
                .map_err(|_| Error::InvalidInput)?;
        frame.push(b'\n');
        frame.extend_from_slice(png);
        let result = self.compute.exchange(
            if gpu { Worker::Vulkan } else { Worker::Caption },
            "caption",
            frame,
            150000,
        )?;
        let reply: Reply =
            serde_json::from_slice(&result).map_err(|_| Error::ProviderUnavailable)?;
        if reply.image != h
            || reply.device != if gpu { "vulkan" } else { "cpu" }
            || reply.api != "caption-1"
        {
            return Err(Error::ProviderUnavailable);
        }
        let f = reply.fields;
        let label = Label {
            object: f.object,
            part: f.part,
            colors: f.colors,
            materials: f.materials,
            wear: f.wear,
            structure: f.structure,
            style: f.style,
        };
        label.check()?;
        Ok(label)
    }
}

//! Decode independently of the 8-bit preview. A mapped preview must never become a processing input.
use shijing_application::{
    formats::{Inspect, MAX_PIXELS, Report},
    media::ImageDecoder,
};
use shijing_domain::representation::{Facts, Format};

pub type Texel = [f32; 4];
pub struct Surface {
    pub width: usize,
    pub height: usize,
    pub depth: u32,
    pub alpha: bool,
    pub space: &'static str,
    pub channels: &'static str,
    pub values: Vec<Texel>,
}
pub fn area(w: usize, h: usize) -> Inspect<usize> {
    if !(1..=16384).contains(&w) || !(1..=16384).contains(&h) || w * h > MAX_PIXELS {
        return Err("budget");
    }
    Ok(w * h)
}
pub fn decode(fmt: Format, raw: &[u8], decoder: &dyn ImageDecoder) -> Inspect<Surface> {
    let image = match fmt {
        Format::Png => crate::texels::png(raw)?,
        Format::Jpeg => jpeg(raw, decoder)?,
        Format::Tga => crate::texels::tga(raw)?,
        Format::Exr => crate::exr::read(raw)?,
        Format::Hdr => crate::radiance::read(raw)?,
        _ => return Err("unsupportedFormat"),
    };
    if image.values.len() != area(image.width, image.height)?
        || image.values.as_flattened().iter().any(|n| !n.is_finite())
    {
        return Err("badImage");
    }
    Ok(image)
}
fn jpeg(data: &[u8], decoder: &dyn ImageDecoder) -> Inspect<Surface> {
    if !data.starts_with(&[255, 216, 255]) || !data.ends_with(&[255, 217]) {
        return Err("badImage");
    }
    let mut offset = 2;
    let mut space = "unknown";
    let mut channels = None;
    for _ in 0..1024 {
        let [prefix, id, a, b] = *data
            .get(offset..offset + 4)
            .and_then(|s| s.first_chunk::<4>())
            .ok_or("badImage")?;
        let size = u16::from_be_bytes([a, b]) as usize;
        if prefix != 255 || size < 2 || offset + 2 + size > data.len() {
            return Err("badImage");
        }
        if id == 0xda {
            break;
        }
        let section = &data[offset + 4..offset + 2 + size];
        if id == 0xe2 && section.starts_with(b"ICC_PROFILE\0") {
            space = "profile"
        }
        if matches!(id, 0xc0..=0xc2) {
            if section.len() < 6 || section[0] != 8 {
                return Err("unsupportedDepth");
            }
            channels = Some(match section[5] {
                1 => "Y",
                3 => "RGB",
                _ => return Err("unsupportedChannels"),
            });
        }
        offset += size + 2;
    }
    let channels = channels.ok_or("badImage")?;
    let p = decoder.picture(data).ok_or("badImage")?;
    area(p.width as usize, p.height as usize)?;
    Ok(Surface {
        width: p.width as usize,
        height: p.height as usize,
        depth: 8,
        space,
        alpha: false,
        channels,
        values: p
            .rgb
            .iter()
            .map(|&[r, g, b]| [r as f32 / 255., g as f32 / 255., b as f32 / 255., 1.])
            .collect(),
    })
}
impl Surface {
    pub fn preview(&self, mapped: bool) -> Inspect<Vec<u8>> {
        let scale = (384. / self.width.max(self.height) as f64).min(1.);
        let w = ((self.width as f64 * scale).round() as usize).max(1);
        let h = ((self.height as f64 * scale).round() as usize).max(1);
        let mut rgb = Vec::with_capacity(w * h);
        for y in 0..h {
            for x in 0..w {
                let sample = self.values[(2 * y + 1) * self.height / (2 * h) * self.width
                    + (2 * x + 1) * self.width / (2 * w)];
                let bg = if (x / 10 + y / 10) % 2 == 0 {
                    0.24
                } else {
                    0.33
                };
                let alpha = sample[3].clamp(0., 1.);
                rgb.push(std::array::from_fn(|k| {
                    let v = sample[k].max(0.);
                    let c = if mapped {
                        (v / (1. + v)).powf(1. / 2.2)
                    } else if self.space == "linear" {
                        v.powf(1. / 2.2)
                    } else {
                        v
                    };
                    ((c.clamp(0., 1.) * alpha + bg * (1. - alpha)) * 255.).round() as u8
                }));
            }
        }
        crate::png::encode(w as u32, h as u32, &rgb).ok_or("badImage")
    }
}

pub fn inspect(format: Format, data: &[u8], decoder: &dyn ImageDecoder) -> Inspect<Report> {
    let image = decode(format, data, decoder)?;
    let mapped = matches!(format, Format::Hdr | Format::Exr);
    let facts = Facts {
        version: String::new(),
        status: "ready".into(),
        width: Some(image.width as u32),
        height: Some(image.height as u32),
        depth: Some(image.depth),
        alpha: Some(image.alpha),
        space: image.space.into(),
        parts: vec![("channels".into(), image.channels.into())],
        ..Default::default()
    };
    let png = image.preview(mapped)?;
    Ok(Report {
        facts,
        png: Some(png),
        reason: if mapped { "mapped" } else { "decoded" },
    })
}

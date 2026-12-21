use super::processing::Composer;
use crate::{
    linear_output,
    surface::{Surface, decode},
};
use shijing_application::{
    formats::{Inspect, MAX_PIXELS},
    media::ImageDecoder,
};
use shijing_domain::{outputs::*, production::Recipe, representation::Format};
use std::collections::BTreeMap;

fn input<'a>(
    items: &'a [Input],
    pick: usize,
    decoder: &dyn ImageDecoder,
) -> Inspect<(&'a Input, Surface)> {
    let i = items
        .iter()
        .find(|i| i.pick == pick)
        .ok_or("missingChannel")?;
    let f = Format::candidate(&i.asset.key)
        .filter(|f| f.picture())
        .ok_or("notImage")?;
    let mut image = decode(f, &i.original.content, decoder)?;
    if matches!(f, Format::Exr | Format::Hdr) {
        image.depth = 32;
    }
    Ok((i, image))
}
fn order(layout: &str) -> [usize; 3] {
    match layout {
        "RMA" => [1, 2, 0],
        "MRA" => [2, 1, 0],
        _ => [0, 1, 2],
    }
}
fn sample(image: &Surface, x: usize, y: usize, w: usize, h: usize, channel: u8) -> Inspect<f32> {
    if channel > 3 || channel == 3 && !image.alpha {
        return Err("missingChannel");
    }
    let (i, j) = (
        (2 * x + 1) * image.width / (2 * w),
        (2 * y + 1) * image.height / (2 * h),
    );
    Ok(image.values[j * image.width + i][channel as usize])
}
struct Pack<'a> {
    images: BTreeMap<usize, Surface>,
    inputs: BTreeMap<usize, &'a Input>,
    first: usize,
    width: usize,
    height: usize,
    alpha: bool,
    depth: u32,
}
impl<'a> Pack<'a> {
    fn prepare(items: &'a [Input], m: &Masks, decoder: &dyn ImageDecoder) -> Inspect<Self> {
        if !m.linear {
            return Err("confirmLinear");
        }
        let mut images = BTreeMap::new();
        let mut inputs = BTreeMap::new();
        let mut dimensions = None;
        let mut depth = 8;
        let mut budget = MAX_PIXELS;
        for spec in &m.channels {
            let Source::Read { pick, channel } = *spec else {
                continue;
            };
            if channel > 3 {
                return Err("missingChannel");
            }
            if images.contains_key(&pick) {
                continue;
            }
            let (item, image) = input(items, pick, decoder)?;
            let n = image.values.len();
            budget = budget.checked_sub(n).ok_or("budget")?;
            let (_, w, h) = *dimensions.get_or_insert((pick, image.width, image.height));
            if (w, h) != (image.width, image.height) && !m.resize {
                return Err("sizeMismatch");
            }
            depth = depth.max(image.depth);
            images.insert(pick, image);
            inputs.insert(pick, item);
        }
        let (first, width, height) = dimensions.ok_or("missingChannel")?;
        let alpha = m.channels[3] != Source::Drop;
        if width * height > 6 * 1024 * 1024 {
            return Err("budget");
        }
        Ok(Self {
            images,
            inputs,
            first,
            width,
            height,
            alpha,
            depth,
        })
    }
    fn merge(&self, m: &Masks, layout: &str) -> Inspect<Surface> {
        let [red, green, blue] = order(layout);
        let mut values = Vec::with_capacity(self.width * self.height);
        for y in 0..self.height {
            for x in 0..self.width {
                let mut rgba = [1.; 4];
                for (k, s) in m.channels.iter().enumerate() {
                    let value = match *s {
                        Source::Drop if k == 3 => 1.,
                        Source::One => 1.,
                        Source::Zero => 0.,
                        Source::Read { pick, channel } => {
                            sample(&self.images[&pick], x, y, self.width, self.height, channel)?
                        }
                        _ => return Err("missingChannel"),
                    };
                    rgba[k] = if k == 1 && m.complementary {
                        if !(0.0..=1.0).contains(&value) {
                            return Err("range");
                        }
                        1. - value
                    } else {
                        value
                    };
                }
                values.push([rgba[red], rgba[green], rgba[blue], rgba[3]]);
            }
        }
        Ok(Surface {
            width: self.width,
            height: self.height,
            depth: self.depth,
            alpha: self.alpha,
            space: "linear",
            channels: if self.alpha { "RGBA" } else { "RGB" },
            values,
        })
    }
}

impl Composer {
    pub(super) fn pack(
        &self,
        bundle: &mut Bundle,
        items: &[Input],
        m: &Masks,
        policy: &Recipe,
        decoder: &dyn ImageDecoder,
    ) -> Inspect<()> {
        let sources = Pack::prepare(items, m, decoder)?;
        let first = &sources.images[&sources.first];
        let out = sources.merge(m, &policy.layout)?;
        if out.width.max(out.height) > policy.max_edge as usize {
            return Err("edgeLimit");
        }
        let (ext, bytes) = linear_output::encode(&out, decoder)?;
        bundle.before = first.preview(first.depth == 32)?;
        bundle.after = out.preview(out.depth == 32)?;
        let name = format!("T_{}_{}.{}", m.stem, policy.layout, ext);
        let raw = m
            .channels
            .iter()
            .map(|s| match *s {
                Source::Drop => "drop".to_owned(),
                Source::One => "1".into(),
                Source::Zero => "0".into(),
                Source::Read { pick, channel } => {
                    format!("#{}.{}", pick + 1, ["R", "G", "B", "A"][channel as usize])
                }
            })
            .collect::<Vec<_>>()
            .join(" / ");
        let note = format!(
            "{} {}x{} {}bit {} {} {}",
            policy.layout,
            out.width,
            out.height,
            out.depth,
            if m.complementary { "1-G" } else { "G" },
            if m.resize { "nearest" } else { "exact" },
            raw
        );
        let source = &sources.inputs[&sources.first];
        bundle
            .insert(self.output(
                source,
                &source.original,
                name,
                "masks",
                bytes,
                (vec![], note),
            )?)
            .map_err(|_| "budget")
    }
    pub(super) fn normal(
        &self,
        bundle: &mut Bundle,
        items: &[Input],
        n: &Normal,
        policy: &Recipe,
        decoder: &dyn ImageDecoder,
    ) -> Inspect<()> {
        if policy.normal != "keep" && policy.normal != n.to {
            return Err("normalConvention");
        }
        let (i, mut surface) = input(items, n.pick, decoder)?;
        if !matches!(surface.channels, "RGB" | "RGBA") {
            return Err("missingChannel");
        }
        if surface.width.max(surface.height) > policy.max_edge as usize {
            return Err("edgeLimit");
        }
        if bundle.before.is_empty() {
            bundle.before = surface.preview(surface.depth == 32)?
        }
        for p in &mut surface.values {
            if !(0.0..=1.0).contains(&p[1]) {
                return Err("range");
            }
            p[1] = 1. - p[1];
        }
        let (ext, bytes) = linear_output::encode(&surface, decoder)?;
        if bundle.after.is_empty() {
            bundle.after = surface.preview(surface.depth == 32)?
        }
        let name = format!("{}_Normal_{}.{}", i.stem, n.to, ext);
        bundle
            .insert(self.output(
                i,
                &i.original,
                name,
                "normal",
                bytes,
                (
                    vec![],
                    format!(
                        "{} → {} 1-G {}x{} {}bit",
                        n.from, n.to, surface.width, surface.height, surface.depth
                    ),
                ),
            )?)
            .map_err(|_| "budget")
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn data_channels_are_not_gamma_encoded() {
        let image = Surface {
            width: 2,
            height: 1,
            depth: 8,
            alpha: true,
            channels: "RGBA",
            space: "sRGB",
            values: vec![[0.1, 0.2, 0.3, 0.4], [0.9, 0.8, 0.7, 0.6]],
        };
        let p = Pack {
            images: [(0, image)].into(),
            inputs: BTreeMap::new(),
            first: 0,
            width: 2,
            height: 1,
            depth: 8,
            alpha: true,
        };
        let mut m = Masks {
            stem: "Test".into(),
            channels: [
                Source::Read {
                    pick: 0,
                    channel: 2,
                },
                Source::Read {
                    pick: 0,
                    channel: 1,
                },
                Source::Zero,
                Source::Read {
                    pick: 0,
                    channel: 3,
                },
            ],
            complementary: false,
            resize: false,
            linear: true,
        };
        assert_eq!(p.merge(&m, "ORM").unwrap().values[0], [0.3, 0.2, 0., 0.4]);
        m.complementary = true;
        assert_eq!(p.merge(&m, "RMA").unwrap().values[0], [0.8, 0., 0.3, 0.4]);
    }
}

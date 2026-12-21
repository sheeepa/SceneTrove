//! Loss-aware outputs for data channels. Encoded masks are checked by decoding them again.
use crate::{
    png,
    surface::{Surface, decode},
};
use shijing_application::{formats::Inspect, media::ImageDecoder};
use shijing_domain::representation::Format;

fn png_masks(image: &Surface) -> Inspect<Vec<u8>> {
    let channels = if image.alpha { 4 } else { 3 };
    let depth = image.depth;
    let size = image.height * (1 + image.width * channels * (depth as usize / 8));
    if !matches!(depth, 8 | 16) || size > 47 * 1024 * 1024 {
        return Err("budget");
    }
    let mut out = b"\x89PNG\r\n\x1a\n".to_vec();
    let mut header = (image.width as u32).to_be_bytes().to_vec();
    header.extend((image.height as u32).to_be_bytes());
    header.extend([depth as u8, if image.alpha { 6 } else { 2 }, 0, 0, 0]);
    png::chunk(&mut out, b"IHDR", &header);
    png::chunk(&mut out, b"gAMA", &100_000u32.to_be_bytes());
    let mut data = Vec::with_capacity(size);
    for line in image.values.chunks_exact(image.width) {
        data.push(0);
        for pixel in line {
            for &n in &pixel[..channels] {
                if !(0.0..=1.0).contains(&n) {
                    return Err("range");
                }
                if depth == 8 {
                    data.push((n * 255.).round() as u8)
                } else {
                    data.extend(((n * 65535.).round() as u16).to_be_bytes())
                }
            }
        }
    }
    png::finish(out, data).ok_or("budget")
}
fn attr(output: &mut Vec<u8>, name: &str, kind: &str, bytes: &[u8]) {
    output.extend(name.as_bytes());
    output.push(0);
    output.extend(kind.as_bytes());
    output.push(0);
    output.extend((bytes.len() as u32).to_le_bytes());
    output.extend(bytes)
}
fn exr(image: &Surface) -> Inspect<Vec<u8>> {
    let order: &[(u8, usize)] = if image.alpha {
        &[(b'A', 3), (b'B', 2), (b'G', 1), (b'R', 0)]
    } else {
        &[(b'B', 2), (b'G', 1), (b'R', 0)]
    };
    let stride = image.width * order.len() * 4;
    if image.height * (stride + 16) > 47 * 1024 * 1024 {
        return Err("budget");
    }
    let mut out = vec![118, 47, 49, 1, 2, 0, 0, 0];
    let mut channels = vec![];
    for &(name, _) in order {
        channels.extend([name, 0]);
        channels.extend(2u32.to_le_bytes());
        channels.extend([1, 0, 0, 0]);
        channels.extend(1u32.to_le_bytes());
        channels.extend(1u32.to_le_bytes())
    }
    channels.push(0);
    attr(&mut out, "channels", "chlist", &channels);
    attr(&mut out, "compression", "compression", &[0]);
    let bounds = [0, 0, image.width as i32 - 1, image.height as i32 - 1].map(i32::to_le_bytes);
    attr(&mut out, "dataWindow", "box2i", bounds.as_flattened());
    attr(&mut out, "displayWindow", "box2i", bounds.as_flattened());
    attr(&mut out, "lineOrder", "lineOrder", &[0]);
    attr(&mut out, "pixelAspectRatio", "float", &1f32.to_le_bytes());
    attr(&mut out, "screenWindowCenter", "v2f", &[0; 8]);
    attr(&mut out, "screenWindowWidth", "float", &1f32.to_le_bytes());
    out.push(0);
    let start = out.len() + image.height * 8;
    for j in 0..image.height {
        out.extend(((start + j * (8 + stride)) as u64).to_le_bytes())
    }
    for (j, line) in image.values.chunks_exact(image.width).enumerate() {
        out.extend((j as i32).to_le_bytes());
        out.extend((stride as u32).to_le_bytes());
        for &(_, k) in order {
            for px in line {
                out.extend(px[k].to_le_bytes())
            }
        }
    }
    Ok(out)
}
pub fn encode(image: &Surface, decoder: &dyn ImageDecoder) -> Inspect<(&'static str, Vec<u8>)> {
    let (format, ext, bytes, tolerance) = match image.depth {
        8 => (Format::Png, "png", png_masks(image)?, 0.5 / 255. + 1e-6),
        16 => (Format::Png, "png", png_masks(image)?, 0.5 / 65535. + 1e-6),
        32 => (Format::Exr, "exr", exr(image)?, 0.),
        _ => return Err("unsupportedDepth"),
    };
    let after = decode(format, &bytes, decoder)?;
    if after.width != image.width
        || after.height != image.height
        || after.depth != image.depth
        || image.alpha != after.alpha
        || after.values.iter().zip(&image.values).any(|(a, b)| {
            (0..if image.alpha { 4 } else { 3 }).any(|k| (a[k] - b[k]).abs() > tolerance)
        })
    {
        return Err("invalidOutput");
    }
    Ok((ext, bytes))
}
#[cfg(test)]
mod tests {
    use super::*;
    struct Skip;
    impl ImageDecoder for Skip {
        fn pixels(&self, _: &[u8], _: bool) -> Option<shijing_application::media::Pixels> {
            None
        }
    }
    #[test]
    fn depth_and_signed_pixels_roundtrip() {
        let mut i = Surface {
            width: 2,
            height: 1,
            space: "linear",
            depth: 32,
            alpha: true,
            channels: "RGBA",
            values: vec![[7., -1., 0., 1.], [0.2, 0.5, 0.7, 0.4]],
        };
        let (ext, raw) = encode(&i, &Skip).unwrap();
        assert_eq!(ext, "exr");
        assert_eq!(crate::exr::read(&raw).unwrap().values, i.values);
        i.depth = 16;
        assert!(encode(&i, &Skip).is_err());
        i.values[0] = [0., 1., 0.5, 0.9];
        let (_, b) = encode(&i, &Skip).unwrap();
        assert_eq!(crate::texels::png(&b).unwrap().depth, 16);
    }
}

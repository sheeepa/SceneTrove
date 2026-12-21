use super::{
    header::{self, Cursor, Header},
    png,
};
use shijing_application::media::{Analysis, ImageDecoder, Inspector, Package};
use shijing_domain::catalog::Asset;
pub struct Embedded;
fn offset(asset: &Asset, file: &mut dyn Package, h: &Header) -> Option<u64> {
    if h.thumbs <= h.floor {
        return None;
    }
    let table = file
        .read(h.thumbs, (h.end - h.thumbs).min(512 * 1024) as usize)
        .ok()?;
    let mut c = Cursor::new(&table);
    let n = c.i32()?;
    if !(1..=1024).contains(&n) {
        return None;
    }
    for _ in 0..n {
        let class = c.string()?;
        let name = c.string()?;
        let pos = c.i32()?;
        if class.is_empty()
            || name.contains(['.', ':'])
            || name.is_empty()
            || name.to_lowercase() != asset.name.to_lowercase()
        {
            continue;
        }
        if pos >= 0 && (h.floor..h.thumbs.saturating_sub(12)).contains(&(pos as u64)) {
            return Some(pos as u64);
        }
    }
    None
}
fn extract(
    file: &mut dyn Package,
    h: &Header,
    offset: u64,
    decoder: &dyn ImageDecoder,
) -> Option<Vec<u8>> {
    let prefix = file.read(offset, 12).ok()?;
    let mut c = Cursor::new(&prefix);
    let w = c.i32()?;
    let raw = c.i32()?;
    let height = raw.checked_abs()?;
    let n = c.i32()?;
    if !(1..=2048).contains(&w)
        || !(1..=2048).contains(&height)
        || !(1..=8388608).contains(&n)
        || offset + 12 + n as u64 > h.thumbs
    {
        return None;
    }
    let b = file.read(offset + 12, n as usize).ok()?;
    let sanitized;
    let data = if raw < 0 {
        if !b.starts_with(&[0xff, 0xd8, 0xff]) || !b.ends_with(&[0xff, 0xd9]) {
            return None;
        }
        &b[..]
    } else {
        sanitized = png::decoder_input(&b)?;
        &sanitized[..]
    };
    let p = decoder.pixels(data, true)?;
    if p.width != w as u32 || p.height != height as u32 {
        return None;
    }
    let step = p.width.max(p.height).div_ceil(512) as usize;
    if step == 1 {
        return png::encode(p.width, p.height, &p.rgb);
    }
    let scaled = p
        .rgb
        .chunks_exact(p.width as usize)
        .step_by(step)
        .flat_map(|row| row.iter().step_by(step).copied())
        .collect::<Vec<_>>();
    png::encode(
        p.width.div_ceil(step as u32),
        p.height.div_ceil(step as u32),
        &scaled,
    )
}
impl Inspector for Embedded {
    fn analyze(
        &self,
        asset: &Asset,
        file: &mut dyn Package,
        decoder: &dyn ImageDecoder,
    ) -> Analysis {
        let Some(header) = header::read(file) else {
            return Analysis::missing("unsupportedHeader");
        };
        if header.thumbs == 0 {
            return Analysis::missing("noTable");
        }
        let Some(pos) = offset(asset, file, &header) else {
            return Analysis::missing("noMatchingPreview");
        };
        match extract(file, &header, pos, decoder) {
            Some(image) => Analysis {
                reason: "embedded",
                image: Some(image),
            },
            None => Analysis::missing("noValidPixels"),
        }
    }
    fn valid(&self, b: &[u8]) -> bool {
        png::verified(b).is_some_and(|v| v.len() == b.len())
    }
}

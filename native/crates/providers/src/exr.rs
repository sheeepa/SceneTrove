//! OpenEXR v2 scanlines: one part, unit sampling, linear HALF or FLOAT.
use crate::surface::{Surface, area};
use shijing_application::formats::Inspect;
const BAD: &str = "badExr";
fn take<'a>(src: &mut &'a [u8], n: usize) -> Inspect<&'a [u8]> {
    let (a, b) = src.split_at_checked(n).ok_or(BAD)?;
    *src = b;
    Ok(a)
}
fn bytes<const N: usize>(src: &mut &[u8]) -> Inspect<[u8; N]> {
    take(src, N)?.try_into().map_err(|_| BAD)
}
fn name<'a>(src: &mut &'a [u8]) -> Inspect<&'a str> {
    let n = src.iter().take(256).position(|c| *c == 0).ok_or(BAD)?;
    std::str::from_utf8(&take(src, n + 1)?[..n]).map_err(|_| BAD)
}
fn i32le(src: &mut &[u8]) -> Inspect<i32> {
    Ok(i32::from_le_bytes(bytes(src)?))
}
fn size(src: &mut &[u8]) -> Inspect<usize> {
    usize::try_from(i32le(src)?).map_err(|_| BAD)
}
fn sample(word: u16) -> f32 {
    let sign = if word & 0x8000 != 0 { -1. } else { 1. };
    let exponent = (word >> 10) & 31;
    let fraction = (word & 1023) as f32;
    match exponent {
        0 => sign * fraction / 16_777_216.,
        31 => f32::NAN,
        _ => sign * (1. + fraction / 1024.) * f32::from_bits((u32::from(exponent) + 112) << 23),
    }
}
fn rle(raw: &[u8], expected: usize) -> Inspect<Vec<u8>> {
    let mut src = raw;
    let mut tmp = Vec::with_capacity(expected);
    while !src.is_empty() {
        let run = take(&mut src, 1)?[0] as i8;
        let n = if run < 0 {
            run.unsigned_abs() as usize
        } else {
            run as usize + 1
        };
        if tmp.len() + n > expected {
            return Err(BAD);
        }
        if run < 0 {
            tmp.extend_from_slice(take(&mut src, n)?)
        } else {
            tmp.resize(tmp.len() + n, take(&mut src, 1)?[0])
        }
    }
    if tmp.len() != expected {
        return Err(BAD);
    }
    Ok(tmp)
}
fn decompress(input: &[u8], expected: usize, mode: u8) -> Inspect<Vec<u8>> {
    if input.len() == expected {
        return Ok(input.to_vec());
    }
    if input.len() > expected || mode == 0 {
        return Err(BAD);
    }
    let mut src = if mode == 1 {
        rle(input, expected)?
    } else {
        crate::inflate::zlib(input, expected)?
    };
    for i in 1..src.len() {
        src[i] = src[i - 1].wrapping_add(src[i]).wrapping_sub(128)
    }
    let mid = expected.div_ceil(2);
    Ok((0..expected).map(|i| src[i / 2 + i % 2 * mid]).collect())
}
pub fn read(raw: &[u8]) -> Inspect<Surface> {
    let mut src = raw;
    if bytes::<4>(&mut src)? != [118, 47, 49, 1] {
        return Err(BAD);
    }
    let flags = i32le(&mut src)?;
    if flags & !0x400 != 2 {
        return Err("unsupportedEncoding");
    }
    let mut bounds = None;
    let mut channels = vec![];
    let mut compression = None;
    let mut header = false;
    for _ in 0..512 {
        let tag = name(&mut src)?;
        if tag.is_empty() {
            header = true;
            break;
        }
        let kind = name(&mut src)?;
        let len = size(&mut src)?;
        let mut data = take(&mut src, len)?;
        match (tag, kind) {
            ("compression", "compression") if compression.is_none() && data.len() == 1 => {
                compression = Some(data[0])
            }
            ("dataWindow", "box2i") if bounds.is_none() && len == 16 => {
                bounds = Some([
                    i32le(&mut data)?,
                    i32le(&mut data)?,
                    i32le(&mut data)?,
                    i32le(&mut data)?,
                ]);
            }
            ("channels", "chlist") if channels.is_empty() => {
                loop {
                    let channel = name(&mut data)?;
                    if channel.is_empty() {
                        break;
                    }
                    let k = match channel {
                        "R" => 0,
                        "G" => 1,
                        "B" => 2,
                        "A" => 3,
                        "Y" => 4,
                        _ => return Err("unsupportedChannels"),
                    };
                    let bytes = match i32le(&mut data)? {
                        1 => 2,
                        2 => 4,
                        _ => return Err("unsupportedDepth"),
                    };
                    take(&mut data, 4)?;
                    if i32le(&mut data)? != 1
                        || i32le(&mut data)? != 1
                        || channels.iter().any(|&(i, n)| i == k || n != bytes)
                    {
                        return Err("unsupportedChannels");
                    }
                    channels.push((k, bytes))
                }
                if !data.is_empty() {
                    return Err(BAD);
                }
            }
            ("dataWindow" | "compression" | "channels", _) => return Err(BAD),
            _ => (),
        }
    }
    if !header || channels.is_empty() {
        return Err(BAD);
    }
    let compression = compression.ok_or(BAD)?;
    let lines = match compression {
        0..=2 => 1,
        3 => 16,
        _ => return Err("unsupportedEncoding"),
    };
    let [left, top, right, bottom] = bounds.ok_or(BAD)?;
    let w = (i64::from(right) - i64::from(left) + 1) as usize;
    let h = (i64::from(bottom) - i64::from(top) + 1) as usize;
    let n = area(w, h)?;
    let has = |channel| channels.iter().any(|&(k, _)| k == channel);
    let (mono, alpha) = (has(4), has(3));
    if !(if mono {
        channels.len() == 1 + usize::from(alpha)
    } else {
        has(0) && has(1) && has(2)
    }) {
        return Err("unsupportedChannels");
    }
    let step = channels[0].1;
    if w * h * channels.len() * step > 128 * 1024 * 1024 {
        return Err("budget");
    }
    let mut values = vec![[0., 0., 0., 1.]; n];
    let mut seen = vec![false; h];
    let table = take(&mut src, h.div_ceil(lines) * 8)?;
    let minimum = raw.len() - src.len();
    let mut ranges = Vec::new();
    for entry in table.as_chunks::<8>().0 {
        let offset = u64::from_le_bytes(*entry) as usize;
        if offset < minimum {
            return Err(BAD);
        }
        let mut blob = raw.get(offset..).ok_or(BAD)?;
        let y = i32le(&mut blob)?.checked_sub(top).ok_or(BAD)? as usize;
        if y >= h || !y.is_multiple_of(lines) || seen[y] {
            return Err(BAD);
        }
        let len = size(&mut blob)?;
        let data = take(&mut blob, len)?;
        ranges.push((offset, offset + 8 + len));
        let end = (y + lines).min(h);
        let pixels = decompress(data, (end - y) * w * channels.len() * step, compression)?;
        let mut row = pixels.as_slice();
        for j in y..end {
            seen[j] = true;
            for &(channel, _) in &channels {
                for x in 0..w {
                    let value = if step == 2 {
                        sample(u16::from_le_bytes(bytes(&mut row)?))
                    } else {
                        f32::from_le_bytes(bytes(&mut row)?)
                    };
                    if !value.is_finite() {
                        return Err(BAD);
                    }
                    let at = &mut values[j * w + x];
                    if channel == 4 {
                        at[..3].fill(value)
                    } else {
                        at[channel] = value
                    }
                }
            }
        }
    }
    ranges.sort_unstable();
    if ranges.windows(2).any(|w| w[0].1 > w[1].0) || seen.contains(&false) {
        return Err(BAD);
    }
    Ok(Surface {
        width: w,
        height: h,
        depth: (step * 8) as u32,
        alpha,
        space: "linear",
        channels: match (mono, alpha) {
            (true, true) => "YA",
            (true, false) => "Y",
            (false, true) => "RGBA",
            _ => "RGB",
        },
        values,
    })
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn half_range() {
        assert_eq!(sample(0x3c00), 1.);
        assert_eq!(sample(0x4800), 8.);
        assert_eq!(sample(0xc000), -2.);
        assert!(sample(0x7c00).is_nan());
        assert!(sample(1) > 0.);
        assert_eq!(rle(&[2, 5, 254, 7, 9], 5).unwrap(), [5, 5, 5, 7, 9]);
    }
}

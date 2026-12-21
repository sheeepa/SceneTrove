use crate::surface::{Surface, area};
use shijing_application::formats::Inspect;
const BAD: &str = "badImage";
fn big(data: &[u8]) -> Inspect<usize> {
    Ok(u32::from_be_bytes(*data.first_chunk::<4>().ok_or(BAD)?) as usize)
}
fn predictor(a: u8, b: u8, c: u8) -> u8 {
    let p = a as i32 + b as i32 - c as i32;
    let pa = (p - a as i32).abs();
    let pb = (p - b as i32).abs();
    let pc = (p - c as i32).abs();
    if pa <= pb && pa <= pc {
        a
    } else if pb <= pc {
        b
    } else {
        c
    }
}
pub fn png(raw: &[u8]) -> Inspect<Surface> {
    if !raw.starts_with(b"\x89PNG\r\n\x1a\n") {
        return Err(BAD);
    }
    let mut pos = 8usize;
    let mut header = None;
    let mut packed = vec![];
    let mut done = false;
    let mut space = "unknown";
    for _ in 0..4096 {
        let size = big(raw.get(pos..).ok_or(BAD)?)?;
        let end = pos + 8 + size;
        if end + 4 > raw.len() || crate::png::crc(&raw[pos + 4..end]) as usize != big(&raw[end..])?
        {
            return Err(BAD);
        }
        let tag = &raw[pos + 4..pos + 8];
        let chunk = &raw[pos + 8..end];
        if header.is_none() && tag != b"IHDR" {
            return Err(BAD);
        }
        match tag {
            b"IHDR" if header.is_none() && size == 13 => header = Some(chunk),
            b"IDAT" => packed.extend_from_slice(chunk),
            b"IEND" if size == 0 && end + 4 == raw.len() => {
                done = true;
                break;
            }
            b"sRGB" if size == 1 => space = "sRGB",
            b"iCCP" => space = "profile",
            b"gAMA" if size == 4 && space == "unknown" && big(chunk)? == 100000 => space = "linear",
            b"tRNS" | b"acTL" | b"PLTE" => return Err("unsupportedChannels"),
            _ if tag[0].is_ascii_uppercase() => return Err(BAD),
            _ => (),
        }
        pos = end + 4;
    }
    let head = header.ok_or(BAD)?;
    if !done || packed.is_empty() {
        return Err(BAD);
    }
    if head[10..] != [0, 0, 0] {
        return Err("unsupportedEncoding");
    }
    let (w, h) = (big(head)?, big(&head[4..])?);
    let pixels = area(w, h)?;
    let depth = head[8];
    let (channels, count) = match head[9] {
        0 => ("Y", 1),
        2 => ("RGB", 3),
        4 => ("YA", 2),
        6 => ("RGBA", 4),
        _ => return Err("unsupportedChannels"),
    };
    let bytes = match depth {
        8 => 1,
        16 => 2,
        _ => return Err("unsupportedDepth"),
    };
    let stride = bytes * count;
    let line = stride * w;
    let decoded = crate::inflate::zlib(&packed, h * (line + 1))?;
    let mut before = vec![0u8; line];
    let mut row = vec![0u8; line];
    let mut values = Vec::with_capacity(pixels);
    for scan in decoded.chunks_exact(line + 1) {
        for i in 0..line {
            let a = if i >= stride { row[i - stride] } else { 0 };
            let b = before[i];
            let c = if i >= stride { before[i - stride] } else { 0 };
            let delta = match scan[0] {
                0 => 0,
                1 => a,
                2 => b,
                3 => ((a as u16 + b as u16) / 2) as u8,
                4 => predictor(a, b, c),
                _ => return Err(BAD),
            };
            row[i] = scan[i + 1].wrapping_add(delta)
        }
        for p in row.chunks_exact(stride) {
            let get = |i: usize| {
                if bytes == 1 {
                    p[i] as f32 / 255.
                } else {
                    u16::from_be_bytes([p[2 * i], p[2 * i + 1]]) as f32 / 65535.
                }
            };
            let r = get(0);
            let (g, b) = if count >= 3 { (get(1), get(2)) } else { (r, r) };
            let alpha = if count == 2 || count == 4 {
                get(count - 1)
            } else {
                1.
            };
            values.push([r, g, b, alpha]);
        }
        std::mem::swap(&mut row, &mut before);
    }
    Ok(Surface {
        width: w,
        height: h,
        depth: depth.into(),
        alpha: count == 2 || count == 4,
        channels,
        space,
        values,
    })
}
pub fn tga(raw: &[u8]) -> Inspect<Surface> {
    let head = raw.get(..18).ok_or(BAD)?;
    if head[1] != 0 || head[17] & 0xc0 != 0 {
        return Err("unsupportedEncoding");
    }
    let (mono, rle) = match head[2] {
        2 => (false, false),
        3 => (true, false),
        10 => (false, true),
        11 => (true, true),
        _ => return Err("unsupportedEncoding"),
    };
    let n = match (mono, head[16]) {
        (true, 8) => 1,
        (false, 24) => 3,
        (false, 32) => 4,
        _ => return Err("unsupportedDepth"),
    };
    let alpha = n == 4 && head[17] & 15 == 8;
    let w = u16::from_le_bytes([head[12], head[13]]) as usize;
    let h = u16::from_le_bytes([head[14], head[15]]) as usize;
    let count = area(w, h)?;
    let mut values = vec![[0.; 4]; count];
    let mut pos = 18 + head[0] as usize;
    let mut i = 0;
    while i < count {
        let control = if rle {
            pos += 1;
            *raw.get(pos - 1).ok_or(BAD)?
        } else {
            0
        };
        let len = 1 + (control & 127) as usize;
        if len > count - i {
            return Err(BAD);
        }
        for j in 0..len {
            let px = raw.get(pos..pos + n).ok_or(BAD)?;
            let c = |k: usize| px[k] as f32 / 255.;
            let col = if mono {
                [c(0), c(0), c(0), 1.]
            } else {
                [c(2), c(1), c(0), if alpha { c(3) } else { 1. }]
            };
            let x = if head[17] & 0x10 != 0 {
                w - 1 - i % w
            } else {
                i % w
            };
            let y = if head[17] & 0x20 != 0 {
                i / w
            } else {
                h - 1 - i / w
            };
            values[y * w + x] = col;
            if control < 128 || j + 1 == len {
                pos += n
            }
            i += 1;
        }
    }
    Ok(Surface {
        width: w,
        height: h,
        depth: 8,
        alpha,
        channels: if mono {
            "Y"
        } else if alpha {
            "RGBA"
        } else {
            "RGB"
        },
        space: "unknown",
        values,
    })
}

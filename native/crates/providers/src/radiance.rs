//! Radiance RGBE scanlines. Only standard Y-first orientation is accepted.
use crate::surface::{Surface, area};
use shijing_application::formats::Inspect;
const BAD: &str = "badRadiance";
fn line<'a>(src: &mut &'a [u8]) -> Inspect<&'a str> {
    let pos = src.iter().take(4096).position(|b| *b == 10).ok_or(BAD)?;
    let text = std::str::from_utf8(&src[..pos]).map_err(|_| BAD)?;
    *src = &src[pos + 1..];
    Ok(text.trim())
}
fn take<'a>(src: &mut &'a [u8], n: usize) -> Inspect<&'a [u8]> {
    let (a, b) = src.split_at_checked(n).ok_or(BAD)?;
    *src = b;
    Ok(a)
}
fn decode(p: [u8; 4]) -> [f32; 4] {
    if p[3] == 0 {
        return [0., 0., 0., 1.];
    }
    let factor = 2f32.powi(i32::from(p[3]) - 136);
    [
        p[0] as f32 * factor,
        p[1] as f32 * factor,
        p[2] as f32 * factor,
        1.,
    ]
}
pub fn read(mut src: &[u8]) -> Inspect<Surface> {
    if !matches!(line(&mut src)?, "#?RADIANCE" | "#?RGBE") {
        return Err(BAD);
    }
    let mut ok = false;
    for _ in 0..256 {
        let row = line(&mut src)?;
        if row == "FORMAT=32-bit_rle_rgbe" {
            ok = true
        }
        if row.is_empty() {
            break;
        }
    }
    if !ok {
        return Err("unsupportedEncoding");
    }
    let desc = line(&mut src)?.split_ascii_whitespace().collect::<Vec<_>>();
    if desc.len() != 4 || !matches!(desc[0], "-Y" | "+Y") || !matches!(desc[2], "+X" | "-X") {
        return Err("invalidAxis");
    }
    let w = desc[3].parse().map_err(|_| BAD)?;
    let h = desc[1].parse().map_err(|_| BAD)?;
    let mut values = vec![[0.; 4]; area(w, h)?];
    let mut row = vec![[0u8; 4]; w];
    for j in 0..h {
        if (8..=32767).contains(&w)
            && src.starts_with(&[2, 2])
            && src.get(2).is_some_and(|b| *b < 128)
        {
            let prefix = take(&mut src, 4)?;
            if u16::from_be_bytes([prefix[2], prefix[3]]) as usize != w {
                return Err(BAD);
            }
            for k in [0, 1, 2, 3] {
                let mut i = 0;
                while i < w {
                    let token = take(&mut src, 1)?[0] as usize;
                    let n = if token > 128 { token - 128 } else { token };
                    if n == 0 || n > w - i {
                        return Err(BAD);
                    }
                    let px = take(&mut src, if token > 128 { 1 } else { n })?;
                    for at in 0..n {
                        row[i + at][k] = px[if token > 128 { 0 } else { at }]
                    }
                    i += n;
                }
            }
        } else {
            for px in &mut row {
                *px = take(&mut src, 4)?.try_into().map_err(|_| BAD)?;
                if px[..3] == [1, 1, 1] {
                    return Err("unsupportedEncoding");
                }
            }
        }
        let y = if desc[0] == "-Y" { j } else { h - 1 - j };
        for (i, &p) in row.iter().enumerate() {
            let x = if desc[2] == "+X" { i } else { w - 1 - i };
            values[y * w + x] = decode(p)
        }
    }
    if !src.is_empty() {
        return Err(BAD);
    }
    Ok(Surface {
        width: w,
        height: h,
        values,
        depth: 8,
        alpha: false,
        space: "linear",
        channels: "RGBE",
    })
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn retains_values_above_one_and_flips_axes() {
        let mut data = b"#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 1 -X 2\n".to_vec();
        data.extend([128, 64, 32, 132, 0, 0, 0, 0]);
        let picture = read(&data).unwrap();
        assert_eq!(picture.values, [[0., 0., 0., 1.], [8., 4., 2., 1.]]);
        data.pop();
        assert!(read(&data).is_err());
    }
}

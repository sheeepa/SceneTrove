//! Size-bound, whole-stream zlib expansion for offline format readers (RFC 1950/1951).
//! No file IO, concatenated members, dictionaries, metadata or unbounded growth.
use shijing_application::formats::Inspect;
const BAD: &str = "badCompression";

struct Bits<'a> {
    data: &'a [u8],
    at: usize,
}
impl Bits<'_> {
    fn read(&mut self, n: u32) -> Inspect<usize> {
        let off = self.at / 8;
        let skip = self.at % 8;
        self.at += n as usize;
        if self.at > 8 * self.data.len() {
            return Err(BAD);
        }
        let mut bits = 0;
        for i in 0..(n as usize + skip).div_ceil(8) {
            bits |= (self.data[off + i] as usize) << (8 * i)
        }
        Ok((bits >> skip) & ((1usize << n) - 1))
    }
    fn align(&mut self) {
        self.at = self.at.next_multiple_of(8)
    }
}
struct Codes {
    base: [usize; 16],
    count: [usize; 16],
    first: [usize; 16],
    values: Vec<usize>,
}
impl Codes {
    fn new(lengths: &[usize]) -> Inspect<Self> {
        let mut count = [0usize; 16];
        for &length in lengths {
            if length > 0 {
                *count.get_mut(length).ok_or(BAD)? += 1;
            }
        }
        let mut base = [0; 16];
        let mut first = [0; 16];
        let mut values = Vec::with_capacity(lengths.len());
        for k in 1..=15 {
            base[k] = values.len();
            first[k] = (first[k - 1] + count[k - 1]) << 1;
            if first[k] + count[k] > 1 << k {
                return Err(BAD);
            }
            values.extend(
                lengths
                    .iter()
                    .enumerate()
                    .filter_map(|(i, &v)| (v == k).then_some(i)),
            );
        }
        if first[15] + count[15] != 1 << 15
            && !values.is_empty()
            && (count[1] != 1 || values.len() != 1)
        {
            return Err(BAD);
        }
        Ok(Self {
            base,
            count,
            first,
            values,
        })
    }
    fn symbol(&self, stream: &mut Bits<'_>) -> Inspect<usize> {
        let mut v = 0;
        for k in 1..=15 {
            v = (v << 1) | stream.read(1)?;
            if v >= self.first[k] && v - self.first[k] < self.count[k] {
                return Ok(self.values[self.base[k] + v - self.first[k]]);
            }
        }
        Err(BAD)
    }
}
fn tables(bits: &mut Bits<'_>, kind: usize) -> Inspect<(Codes, Codes)> {
    if kind == 1 {
        let mut a = [8; 288];
        a[144..256].fill(9);
        a[256..280].fill(7);
        return Ok((Codes::new(&a)?, Codes::new(&[5; 32])?));
    }
    let (l, d, m) = (257 + bits.read(5)?, 1 + bits.read(5)?, 4 + bits.read(4)?);
    if l > 286 {
        return Err(BAD);
    }
    let mut sizes = [0; 19];
    for k in [
        16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15,
    ]
    .into_iter()
    .take(m)
    {
        sizes[k] = bits.read(3)?;
    }
    let run = Codes::new(&sizes)?;
    let mut lengths = Vec::with_capacity(l + d);
    while lengths.len() < l + d {
        let (code, n) = match run.symbol(bits)? {
            k @ 0..=15 => (k, 1),
            16 => (*lengths.last().ok_or(BAD)?, 3 + bits.read(2)?),
            17 => (0, 3 + bits.read(3)?),
            18 => (0, 11 + bits.read(7)?),
            _ => return Err(BAD),
        };
        if lengths.len() + n > l + d {
            return Err(BAD);
        }
        lengths.resize(lengths.len() + n, code);
    }
    if lengths[256] == 0 {
        return Err(BAD);
    }
    Ok((Codes::new(&lengths[..l])?, Codes::new(&lengths[l..])?))
}
fn block(
    bits: &mut Bits<'_>,
    kind: usize,
    out: &mut Vec<u8>,
    expected: usize,
    window: usize,
) -> Inspect<()> {
    if kind == 0 {
        bits.align();
        let n = bits.read(16)?;
        if n ^ bits.read(16)? != 0xffff || out.len() + n > expected {
            return Err(BAD);
        }
        let start = bits.at / 8;
        out.extend_from_slice(bits.data.get(start..start + n).ok_or(BAD)?);
        bits.at += n * 8;
        return Ok(());
    }
    if kind == 3 {
        return Err(BAD);
    }
    let (data, offsets) = tables(bits, kind)?;
    loop {
        match data.symbol(bits)? {
            n @ 0..=255 if out.len() < expected => out.push(n as u8),
            256 => return Ok(()),
            n @ 257..=285 => {
                let len = match n {
                    257..=264 => n - 254,
                    285 => 258,
                    _ => {
                        let e = (n - 261) / 4;
                        3 + ((4 + (n - 265) % 4) << e) + bits.read(e as u32)?
                    }
                };
                let d = offsets.symbol(bits)?;
                let dist = match d {
                    0..=3 => d + 1,
                    4..=29 => {
                        let e = d / 2 - 1;
                        1 + ((2 + d % 2) << e) + bits.read(e as u32)?
                    }
                    _ => return Err(BAD),
                };
                if dist > out.len() || dist > window || out.len() + len > expected {
                    return Err(BAD);
                }
                for _ in 0..len {
                    out.push(out[out.len() - dist]);
                }
            }
            _ => return Err(BAD),
        }
    }
}
pub fn zlib(raw: &[u8], expected: usize) -> Inspect<Vec<u8>> {
    if expected > 96 * 1024 * 1024 {
        return Err("budget");
    }
    if raw.len() < 8
        || raw[0] & 15 != 8
        || raw[0] >> 4 > 7
        || raw[1] & 0x20 != 0
        || !u16::from_be_bytes([raw[0], raw[1]]).is_multiple_of(31)
    {
        return Err(BAD);
    }
    let window = 1usize << (8 + (raw[0] >> 4));
    let tail = raw.len() - 4;
    let mut bits = Bits {
        data: &raw[2..tail],
        at: 0,
    };
    let mut output = Vec::with_capacity(expected);
    let mut blocks = 0;
    loop {
        blocks += 1;
        if blocks > 8192 {
            return Err("budget");
        }
        let last = bits.read(1)?;
        let mode = bits.read(2)?;
        block(&mut bits, mode, &mut output, expected, window)?;
        if last == 1 {
            break;
        }
    }
    if output.len() != expected || bits.at.div_ceil(8) != bits.data.len() {
        return Err(BAD);
    }
    let mut a = 1u32;
    let mut b = 0u32;
    for &n in &output {
        a = (a + n as u32) % 65521;
        b = (b + a) % 65521;
    }
    if (b << 16 | a).to_be_bytes() != raw[tail..] {
        return Err(BAD);
    }
    Ok(output)
}

#[cfg(test)]
mod tests {
    use super::*;
    fn raw(hex: &str) -> Vec<u8> {
        (0..hex.len())
            .step_by(2)
            .map(|i| u8::from_str_radix(&hex[i..i + 2], 16).unwrap())
            .collect()
    }
    #[test]
    fn fixed_dynamic_backrefs_and_bounds() {
        for (code, data) in [
            (
                "789ccb48cdc9c95728cf2fca4901001a0b045d",
                b"hello world".to_vec(),
            ),
            (
                "789cedc2411100000c02a0ac6aff0eabb1071ce9a2aaaaaaaaaaaaaaaaaaaaaafe7e190d610f",
                b"abc".repeat(4096),
            ),
            (
                "789cedc6490100200800b04a7820dabf980588b0bd1663ae9da7ee0b3333333333333333333333333333b3661fbe9239d0",
                b"0123456789".repeat(777),
            ),
        ] {
            let mut input = raw(code);
            assert_eq!(zlib(&input, data.len()).unwrap(), data);
            assert!(zlib(&input, data.len() - 1).is_err());
            assert!(zlib(&input, data.len() + 1).is_err());
            for i in 0..input.len() {
                assert!(zlib(&input[..i], data.len()).is_err());
            }
            *input.last_mut().unwrap() ^= 31;
            assert!(zlib(&input, data.len()).is_err());
        }
    }
}

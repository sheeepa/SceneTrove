//! Small RGB fixture codec. Keep only verified PNG container bytes through IEND.
const MAGIC: &[u8] = b"\x89PNG\r\n\x1a\n";
pub(super) fn crc(bytes: &[u8]) -> u32 {
    static TABLE: std::sync::LazyLock<[u32; 256]> = std::sync::LazyLock::new(|| {
        std::array::from_fn(|i| {
            (0..8).fold(i as u32, |v, _| {
                if v & 1 != 0 {
                    0xedb88320 ^ (v >> 1)
                } else {
                    v >> 1
                }
            })
        })
    });
    !bytes
        .iter()
        .fold(!0u32, |v, b| TABLE[((v as u8) ^ b) as usize] ^ (v >> 8))
}
pub(super) fn chunk(out: &mut Vec<u8>, tag: &[u8; 4], data: &[u8]) {
    out.extend((data.len() as u32).to_be_bytes());
    let start = out.len();
    out.extend(tag);
    out.extend(data);
    out.extend(crc(&out[start..]).to_be_bytes());
}
pub fn encode(width: u32, height: u32, pixels: &[[u8; 3]]) -> Option<Vec<u8>> {
    if width == 0
        || height == 0
        || width > 1024
        || height > 1024
        || pixels.len() != (width * height) as usize
    {
        return None;
    }
    let mut out = MAGIC.to_vec();
    let mut header = width.to_be_bytes().to_vec();
    header.extend(height.to_be_bytes());
    header.extend([8, 2, 0, 0, 0]);
    chunk(&mut out, b"IHDR", &header);
    let mut data = vec![];
    for row in pixels.chunks_exact(width as usize) {
        data.push(0);
        data.extend(row.as_flattened());
    }
    finish(out, data)
}
pub(super) fn finish(mut out: Vec<u8>, data: Vec<u8>) -> Option<Vec<u8>> {
    let mut compressed = vec![0x78, 1];
    let chunks = data.chunks(65535);
    let count = chunks.len();
    for (i, block) in chunks.enumerate() {
        compressed.push(u8::from(i + 1 == count));
        let n = block.len() as u16;
        compressed.extend(n.to_le_bytes());
        compressed.extend((!n).to_le_bytes());
        compressed.extend(block);
    }
    let (mut a, mut b) = (1u32, 0u32);
    for x in data {
        a = (a + u32::from(x)) % 65521;
        b = (b + a) % 65521;
    }
    compressed.extend(((b << 16) | a).to_be_bytes());
    chunk(&mut out, b"IDAT", &compressed);
    chunk(&mut out, b"IEND", &[]);
    Some(out)
}
/// Validate every chunk before decoding. Drop metadata including text and embedded profiles.
/// Only the pixel-bearing stream may reach WIC. Published RGB data still uses verified().
pub fn decoder_input(input: &[u8]) -> Option<Vec<u8>> {
    if input.len() > 8 * 1024 * 1024 || !input.starts_with(MAGIC) {
        return None;
    }
    let mut out = MAGIC.to_vec();
    let mut i = 8;
    let mut seen_data = false;
    let mut palette = false;
    let mut ended_data = false;
    let num = |i: usize| Some(u32::from_be_bytes(input.get(i..i + 4)?.try_into().ok()?));
    for _ in 0..512 {
        let n = num(i)? as usize;
        let tag = input.get(i + 4..i + 8)?;
        let last = i + 8 + n;
        if !tag.iter().all(u8::is_ascii_alphabetic)
            || num(last)? != crc(input.get(i + 4..last)?)
            || i == 8 && tag != b"IHDR"
        {
            return None;
        }
        let copy = match tag {
            b"IHDR"
                if i == 8
                    && n == 13
                    && (1..=2048).contains(&num(16)?)
                    && (1..=2048).contains(&num(20)?) =>
            {
                true
            }
            b"PLTE" if !palette && !seen_data && (3..=768).contains(&n) && n.is_multiple_of(3) => {
                palette = true;
                true
            }
            b"IDAT" if !ended_data && n > 0 => {
                seen_data = true;
                true
            }
            b"IEND" if n == 0 && seen_data => {
                out.extend(input.get(i..last + 4)?);
                return Some(out);
            }
            b"acTL" | b"fcTL" | b"fdAT" => return None,
            _ if tag[0].is_ascii_lowercase() => {
                ended_data |= seen_data;
                false
            }
            _ => return None,
        };
        if copy {
            out.extend(input.get(i..last + 4)?)
        }
        i = last + 4;
    }
    None
}
#[test]
fn sanitize_ancillary_data() {
    let original = encode(1, 1, &[[1, 2, 3]]).unwrap();
    let mut image = original[..33].to_vec();
    chunk(&mut image, b"iTXt", b"private extra fields");
    image.extend(&original[33..]);
    image.extend(b"tail");
    assert_eq!(decoder_input(&image), Some(original));
    assert!(verified(&image).is_none());
    image[44] ^= 1;
    assert!(decoder_input(&image).is_none());
}
pub fn verified(input: &[u8]) -> Option<&[u8]> {
    if input.len() > 8 * 1024 * 1024 || !input.starts_with(MAGIC) {
        return None;
    }
    let number = |p: usize| Some(u32::from_be_bytes(input.get(p..p + 4)?.try_into().ok()?));
    let mut i = 8;
    let mut data = false;
    for _ in 0..512 {
        let n = number(i)? as usize;
        let end = i + 8 + n;
        if number(end)? != crc(input.get(i + 4..end)?) {
            return None;
        }
        let tag = input.get(i + 4..i + 8)?;
        if i == 8 && tag != b"IHDR" {
            return None;
        }
        match tag {
            b"IHDR"
                if i == 8
                    && n == 13
                    && (1..=2048).contains(&number(16)?)
                    && (1..=2048).contains(&number(20)?) => {}
            b"IDAT" if n > 0 => data = true,
            b"IEND" if n == 0 && data => return input.get(..end + 4),
            _ => return None,
        }
        i = end + 4;
    }
    None
}
#[test]
fn trailing_private_data_and_bad_crc() {
    let png = encode(2, 1, &[[255, 0, 0], [0, 255, 0]]).unwrap();
    let mut x = png.clone();
    x.extend(b"trailer");
    assert_eq!(verified(&x), Some(png.as_slice()));
    x[42] ^= 1;
    assert_eq!(verified(&x), None);
    for i in 0..png.len() {
        assert!(verified(&png[..i]).is_none())
    }
}

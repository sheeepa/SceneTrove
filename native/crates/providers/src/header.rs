//! Checked, little-endian FPackageFileSummary fields. Offsets are always bounded by TotalHeaderSize.
use shijing_application::media::Package;
pub struct Cursor<'a> {
    pub bytes: &'a [u8],
    pub pos: usize,
}
impl<'a> Cursor<'a> {
    pub fn new(bytes: &'a [u8]) -> Self {
        Self { bytes, pos: 0 }
    }
    pub fn take(&mut self, n: usize) -> Option<&'a [u8]> {
        let end = self.pos.checked_add(n)?;
        let result = self.bytes.get(self.pos..end)?;
        self.pos = end;
        Some(result)
    }
    pub fn i32(&mut self) -> Option<i32> {
        Some(i32::from_le_bytes(self.take(4)?.try_into().ok()?))
    }
    pub fn count(&mut self, limit: u32) -> Option<usize> {
        let n = self.i32()? as u32;
        (n <= limit).then_some(n as usize)
    }
    pub fn string(&mut self) -> Option<String> {
        self.text(8192)
    }
    pub fn text(&mut self, limit: u32) -> Option<String> {
        let n = self.i32()?;
        if n == 0 {
            return Some(String::new());
        }
        if n.unsigned_abs() > limit {
            return None;
        }
        let s = if n > 0 {
            self.take(n as usize)?
                .iter()
                .map(|&c| char::from(c))
                .collect::<String>()
        } else {
            let data = self
                .take((-n * 2) as usize)?
                .as_chunks::<2>()
                .0
                .iter()
                .map(|c| u16::from_le_bytes(*c))
                .collect::<Vec<_>>();
            String::from_utf16(&data).ok()?
        };
        let value = s.strip_suffix('\0')?;
        (!value.contains('\0')).then(|| value.to_owned())
    }
}
#[derive(Default)]
pub struct Header {
    pub engine: String,
    pub ue4: i32,
    pub ue5: i32,
    pub raw: String,
    pub names: (usize, u64),
    pub imports: (usize, u64),
    pub exports: (usize, u64),
    pub soft: (usize, u64),
    pub depends: u64,
    pub registry: u64,
    pub end: u64,
    pub floor: u64,
    pub thumbs: u64,
}
pub fn read(file: &mut dyn Package) -> Option<Header> {
    let bytes = file.read(0, file.size().min(96 * 1024) as usize).ok()?;
    let mut c = Cursor::new(&bytes);
    if c.take(4)? != [193, 131, 42, 158] {
        return None;
    }
    let raw = c.i32()?;
    let format = (raw & 255) - 256;
    if !(-9..=-5).contains(&format) || (raw != format && format != -9) {
        return None;
    }
    c.i32()?;
    let v = c.i32()?;
    let w = if format <= -8 { c.i32()? } else { 0 };
    c.i32()?;
    if !(459..=522).contains(&v) || !(w == 0 || (1000..=1018).contains(&w)) {
        return None;
    }
    let mut end = 0;
    if w >= 1016 {
        c.take(20)?;
        end = c.i32()?;
    }
    let count = c.i32()?;
    if !(0..=4096).contains(&count) {
        return None;
    }
    if format <= -6 {
        c.take(count as usize * 20)?;
    } else {
        for _ in 0..count {
            c.take(20)?;
            c.string()?;
        }
    }
    if w < 1016 {
        end = c.i32()?;
    }
    if end <= 0 || end as u64 > file.size() {
        return None;
    }
    let package = c.string()?;
    if c.i32()? as u32 & 0x80000200 != 0 {
        return None;
    }
    let pair = |c: &mut Cursor<'_>| Some((c.count(262144)?, u64::try_from(c.i32()?).ok()?));
    let names = pair(&mut c)?;
    if w >= 1008 {
        c.take(8)?;
    }
    if v >= 516 {
        c.string()?;
    }
    c.take(8)?;
    let exports = pair(&mut c)?;
    let imports = pair(&mut c)?;
    if w >= 1015 {
        c.take(16)?;
    }
    if w >= 1014 {
        c.take(4)?;
    }
    let depends = u64::try_from(c.i32()?).ok()?;
    let soft = pair(&mut c)?;
    if v >= 510 {
        c.take(4)?;
    }
    let thumbs = c.i32()?;
    if c.pos > end as usize || thumbs < 0 || thumbs >= end {
        return None;
    }
    let mut h = Header {
        end: end as u64,
        floor: c.pos as u64,
        thumbs: thumbs as u64,
        ue4: v,
        ue5: w,
        raw: package,
        names,
        imports,
        exports,
        soft,
        depends,
        ..Default::default()
    };
    // Preserve thumbnail evidence even when a later registry subsection is unsupported.
    if let Some((engine, registry, floor)) = tail(&mut c, v, w, format)
        && floor <= h.end
        && registry < h.end
    {
        h.engine = engine;
        h.registry = registry;
        h.floor = floor;
    }
    Some(h)
}
fn tail(c: &mut Cursor<'_>, v: i32, w: i32, format: i32) -> Option<(String, u64, u64)> {
    if w >= 1018 {
        c.take(8)?;
    }
    if w < 1016 {
        c.take(16)?;
    }
    if v >= 518 {
        c.take(if v < 520 { 32 } else { 16 })?;
    }
    let gens = c.count(4096)?;
    c.take(8 * gens)?;
    let mut version = String::new();
    for i in 0..2 {
        let bytes = c.take(10)?;
        let part = |n: usize| u16::from_le_bytes([bytes[n], bytes[n + 1]]);
        if i == 0 && matches!(part(0), 4 | 5) {
            version = format!("{}.{}.{}", part(0), part(2), part(4));
        }
        c.string()?;
    }
    c.i32()?;
    if c.i32()? != 0 {
        return None;
    }
    c.i32()?;
    for _ in 0..c.count(4096)? {
        c.string()?;
    }
    if format > -7 && c.i32()? != 0 {
        return None;
    }
    Some((version, u64::try_from(c.i32()?).ok()?, c.pos as u64))
}

#[cfg(test)]
mod tests {
    use super::*;
    use shijing_domain::{Error, Result};
    struct Memory(Vec<u8>);
    impl Package for Memory {
        fn size(&self) -> u64 {
            self.0.len() as u64
        }
        fn read(&mut self, pos: u64, n: usize) -> Result<Vec<u8>> {
            self.0
                .get(pos as usize..pos as usize + n)
                .map(|b| b.to_vec())
                .ok_or(Error::Blocked)
        }
    }
    #[test]
    fn older_summary_and_truncation() {
        // The two legacy formats have an extra zero allocation count.
        let mut tail_bytes = vec![0; 16 + 4 + 28 + 12 + 4 + 4];
        tail_bytes.extend(777i32.to_le_bytes());
        assert_eq!(
            tail(&mut Cursor::new(&tail_bytes), 498, 0, -6).unwrap().1,
            777
        );
        assert_eq!(
            tail(&mut Cursor::new(&tail_bytes), 517, 0, -7).unwrap().1,
            0
        );
        for n in 0..tail_bytes.len() {
            assert!(tail(&mut Cursor::new(&tail_bytes[..n]), 498, 0, -6).is_none());
        }
        let mut bytes = vec![193, 131, 42, 158];
        for number in [-8i32, 0, 522, 1999, 0, 0, 160, 0] {
            bytes.extend(number.to_le_bytes());
        }
        bytes.resize(160, 0);
        assert!(read(&mut Memory(bytes.clone())).is_none());
        bytes[16..20].copy_from_slice(&1004i32.to_le_bytes());
        for i in 0..bytes.len() {
            assert!(read(&mut Memory(bytes[..i].to_vec())).is_none());
        }
        assert!(read(&mut Memory(bytes)).is_some());
    }
}

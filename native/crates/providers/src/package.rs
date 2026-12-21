//! Static summary prefix. Never load a UObject or infer its class from a filename.
use shijing_application::scan::FileFact;
use shijing_domain::{Error, Result};

pub struct Summary {
    pub package: String,
    pub ue4: i32,
    pub ue5: i32,
    pub end: usize,
}
pub fn summary(f: &FileFact) -> Result<Summary> {
    let mut input = f.header.as_slice();
    fn take<'a>(input: &mut &'a [u8], n: usize) -> Result<&'a [u8]> {
        let (part, rest) = input.split_at_checked(n).ok_or(Error::Blocked)?;
        *input = rest;
        Ok(part)
    }
    fn num(input: &mut &[u8]) -> Result<i32> {
        Ok(i32::from_le_bytes(
            take(input, 4)?.try_into().map_err(|_| Error::Blocked)?,
        ))
    }
    if take(&mut input, 4)? != [0xc1, 0x83, 0x2a, 0x9e] {
        return Err(Error::Blocked);
    }
    let legacy = num(&mut input)?;
    if !(-9..=-7).contains(&legacy) {
        return Err(Error::Blocked);
    }
    num(&mut input)?;
    let u = num(&mut input)?;
    let v = if legacy <= -8 { num(&mut input)? } else { 0 };
    if !(459..=522).contains(&u) || !(v == 0 || (1000..=1018).contains(&v)) {
        return Err(Error::Blocked);
    }
    num(&mut input)?;
    let mut end = 0;
    if v >= 1016 {
        take(&mut input, 20)?;
        end = num(&mut input)?;
    }
    let customs = num(&mut input)?;
    if !(0..=4096).contains(&customs) {
        return Err(Error::Blocked);
    }
    take(&mut input, 20 * customs as usize)?;
    if v < 1016 {
        end = num(&mut input)?;
    }
    if end <= 0 || end as u64 > f.size {
        return Err(Error::Blocked);
    }
    let n = num(&mut input)?;
    if !(1..=8192).contains(&n.unsigned_abs()) {
        return Err(Error::Blocked);
    }
    let package = if n > 0 {
        let bytes = take(&mut input, n as usize)?;
        bytes.iter().map(|&b| char::from(b)).collect::<String>()
    } else {
        let units = take(&mut input, (-n * 2) as usize)?
            .as_chunks::<2>()
            .0
            .iter()
            .map(|p| u16::from_le_bytes([p[0], p[1]]))
            .collect::<Vec<_>>();
        String::from_utf16(&units).map_err(|_| Error::Blocked)?
    };
    let package = package
        .strip_suffix('\0')
        .filter(|s| !s.contains('\0'))
        .ok_or(Error::Blocked)?
        .to_string();
    if (num(&mut input)? as u32) & 0x80000200 != 0 || f.header.len() - input.len() > end as usize {
        return Err(Error::Blocked);
    }
    Ok(Summary {
        package,
        ue4: u,
        ue5: v,
        end: end as usize,
    })
}

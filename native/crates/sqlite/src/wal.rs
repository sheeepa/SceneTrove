//! Validate a copied, offline WAL before allowing SQLite to replay it.
//! Reference: https://www.sqlite.org/fileformat2.html#the_write_ahead_log
use shijing_domain::{Error, Result};
use std::{fs::File, io::Read, path::Path};

fn word(data: &[u8], offset: usize) -> u32 {
    u32::from_be_bytes(data[offset..offset + 4].try_into().expect("fixed field"))
}
fn sum(data: &[u8], big: bool, mut state: [u32; 2]) -> [u32; 2] {
    let decode = if big {
        u32::from_be_bytes
    } else {
        u32::from_le_bytes
    };
    for pair in data.as_chunks::<8>().0 {
        let left = decode(pair[0..4].try_into().expect("four bytes"));
        let right = decode(pair[4..8].try_into().expect("four bytes"));
        state[0] = state[0].wrapping_add(left).wrapping_add(state[1]);
        state[1] = state[1].wrapping_add(right).wrapping_add(state[0]);
    }
    state
}
pub(super) fn verify(db: &Path) -> Result<u64> {
    let path = db.with_file_name("library.sqlite-wal");
    if !path.try_exists().map_err(|_| Error::Blocked)? {
        return Ok(0);
    }
    let mut wal = File::open(path).map_err(|_| Error::Blocked)?;
    let size = wal.metadata().map_err(|_| Error::Blocked)?.len();
    if size == 0 {
        return Ok(0);
    }
    let mut header = [0u8; 32];
    wal.read_exact(&mut header).map_err(|_| Error::Blocked)?;
    let big = match word(&header, 0) {
        0x377f0682 => false,
        0x377f0683 => true,
        _ => return Err(Error::Blocked),
    };
    let page = word(&header, 8) as usize;
    if word(&header, 4) != 3007000
        || !(512..=65536).contains(&page)
        || !page.is_power_of_two()
        || !(size - 32).is_multiple_of((24 + page) as u64)
    {
        return Err(Error::Blocked);
    }
    let mut main = [0u8; 18];
    File::open(db)
        .and_then(|mut f| f.read_exact(&mut main))
        .map_err(|_| Error::Blocked)?;
    let db_size = u16::from_be_bytes([main[16], main[17]]);
    if (if db_size == 1 {
        65536
    } else {
        db_size as usize
    }) != page
    {
        return Err(Error::Blocked);
    }
    let mut state = sum(&header[..24], big, [0; 2]);
    if state != [word(&header, 24), word(&header, 28)] {
        return Err(Error::Blocked);
    }
    let mut data = vec![0u8; 24 + page];
    let mut active = 0;
    let mut closed = false;
    let mut previous_age = 0;
    let mut previous_salt = 0;
    for _ in 0..(size - 32) / (24 + page) as u64 {
        wal.read_exact(&mut data).map_err(|_| Error::Blocked)?;
        if data[8..16] != header[16..24] {
            // A checkpoint can reuse the front of an existing larger log.
            let age = word(&header, 16).wrapping_sub(word(&data, 8));
            if active == 0
                || !closed
                || age == 0
                || age > word(&header, 12)
                || age < previous_age
                || (age == previous_age && word(&data, 12) != previous_salt)
            {
                return Err(Error::Blocked);
            }
            previous_age = age;
            previous_salt = word(&data, 12);
            continue;
        }
        if previous_age != 0 || word(&data, 0) == 0 {
            return Err(Error::Blocked);
        }
        state = sum(&data[24..], big, sum(&data[..8], big, state));
        if state != [word(&data, 16), word(&data, 20)] {
            return Err(Error::Blocked);
        }
        active += 1;
        closed = word(&data, 4) != 0;
    }
    if !closed {
        return Err(Error::Blocked);
    }
    Ok(active)
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::fs;
    fn append(data: &mut Vec<u8>, values: &[u32]) {
        for value in values {
            data.extend(value.to_be_bytes());
        }
    }
    fn frame(big: bool, commit: u32) -> Vec<u8> {
        let mut header = vec![];
        append(
            &mut header,
            &[
                if big { 0x377f0683 } else { 0x377f0682 },
                3007000,
                512,
                8,
                15,
                3,
            ],
        );
        let prefix = sum(&header, big, [0; 2]);
        append(&mut header, &prefix);
        let mut record = vec![];
        append(&mut record, &[1, commit, 15, 3]);
        let mut page = [0u8; 512];
        page[17] = 73;
        let proof = sum(&page, big, sum(&record[..8], big, prefix));
        append(&mut record, &proof);
        header.extend(record);
        header.extend(page);
        header
    }
    #[test]
    #[ignore = "read-only native product QA snapshots"]
    fn historical_qa_logs() {
        let jobs = std::path::PathBuf::from(std::env::var_os("SHIJING_WAL_JOBS").unwrap());
        for (key, expected) in [
            ("bb30238ae9", 1671),
            ("3e27648954", 1669),
            ("522adc080d", 1672),
            ("fc2b0842a4", 1666),
            ("a19a9b1795", 1671),
        ] {
            let path = jobs
                .join(format!("NativeTrialQA-{key}"))
                .join("本机资料/LibraryData/NativeLibrary/library.sqlite");
            assert_eq!(verify(&path), Ok(expected));
            println!("verified {key} WAL frames {expected}");
        }
    }
    #[test]
    fn partial_transaction_corruption_and_stale_frames() {
        let tmp = std::env::temp_dir().join(format!("wal-test-{}", std::process::id()));
        fs::create_dir(&tmp).unwrap();
        let db = tmp.join("library.sqlite");
        let mut prefix = [0u8; 18];
        prefix[16] = 2;
        fs::write(&db, prefix).unwrap();
        let path = tmp.join("library.sqlite-wal");
        let run = |v: &[u8]| {
            fs::write(&path, v).unwrap();
            verify(&db)
        };
        for big in [false, true] {
            let valid = frame(big, 7);
            assert_eq!(run(&valid), Ok(1));
            assert_eq!(run(&frame(big, 0)), Err(Error::Blocked));
            let mut altered = valid.clone();
            altered[57] ^= 64;
            assert!(run(&altered).is_err());
            assert!(run(&valid[..valid.len() - 1]).is_err());
            let mut leftover = valid.clone();
            leftover.extend(&valid[32..]);
            let at = valid.len();
            leftover[at + 11] = 14;
            assert_eq!(run(&leftover), Ok(1));
            leftover[at + 11] = 15;
            leftover[at + 15] ^= 1;
            assert!(run(&leftover).is_err());
            leftover[at + 11] = 21;
            assert!(run(&leftover).is_err());
        }
    }
}

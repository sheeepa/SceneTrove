//! Scoped DPAPI, randomness and no-replace rename operations. No machine policy changes.
use shijing_domain::{Error, Result};
use std::{
    fs::File,
    os::windows::{ffi::OsStrExt, io::AsRawHandle},
    path::Path,
};
use windows::{
    Win32::{
        Foundation::{HANDLE, HLOCAL, LocalFree},
        Security::Cryptography::*,
        Storage::FileSystem::*,
    },
    core::PCWSTR,
};

pub(super) fn random() -> Result<[u8; 32]> {
    let mut bytes = [0; 32];
    // No provider handle is required with the system-preferred flag.
    unsafe { BCryptGenRandom(None, &mut bytes, BCRYPT_USE_SYSTEM_PREFERRED_RNG) }
        .ok()
        .map_err(|_| Error::Storage)?;
    Ok(bytes)
}
#[cfg(any(feature = "file-lab", feature = "controlled-review"))]
pub(super) fn mac(key: &[u8], body: &[u8]) -> Result<[u8; 32]> {
    if key.len() != 32 || body.len() > 4 * 1024 * 1024 {
        return Err(Error::Blocked);
    }
    let mut out = [0u8; 32];
    // CNG borrows the input and fixed-size result buffers synchronously.
    unsafe { BCryptHash(BCRYPT_HMAC_SHA256_ALG_HANDLE, Some(key), body, &mut out) }
        .ok()
        .map_err(|_| Error::Storage)?;
    Ok(out)
}
pub(super) fn protect(bytes: Vec<u8>, seal: bool) -> Result<Vec<u8>> {
    crypt(bytes, seal, 4096)
}
fn crypt(mut bytes: Vec<u8>, seal: bool, max_input: usize) -> Result<Vec<u8>> {
    if bytes.is_empty() || bytes.len() > max_input {
        return Err(Error::Blocked);
    }
    let input = CRYPT_INTEGER_BLOB {
        cbData: bytes.len() as u32,
        pbData: bytes.as_mut_ptr(),
    };
    let mut output = CRYPT_INTEGER_BLOB::default();
    // Both DPAPI calls allocate the returned buffer with LocalAlloc. Keep it local to
    // this block and release exactly once. No machine scope or user-interface prompt.
    unsafe {
        if seal {
            CryptProtectData(
                &input,
                PCWSTR::null(),
                None,
                None,
                None,
                CRYPTPROTECT_UI_FORBIDDEN,
                &mut output,
            )
        } else {
            CryptUnprotectData(
                &input,
                None,
                None,
                None,
                None,
                CRYPTPROTECT_UI_FORBIDDEN,
                &mut output,
            )
        }
        .map_err(|_| Error::Blocked)?;
        if output.pbData.is_null() {
            return Err(Error::Blocked);
        }
        let result = std::slice::from_raw_parts(output.pbData, output.cbData as usize).to_vec();
        let _ = LocalFree(Some(HLOCAL(output.pbData.cast())));
        Ok(result)
    }
}
pub(super) fn rename(file: &File, target: &Path) -> Result<()> {
    let w = target.as_os_str().encode_wide().collect::<Vec<_>>();
    if !target.is_absolute() || w.contains(&0) || w.len() > 32760 {
        return Err(Error::Blocked);
    }
    let offset = std::mem::offset_of!(FILE_RENAME_INFO, FileName);
    let size = size_of::<FILE_RENAME_INFO>() + w.len() * 2;
    let mut buffer = vec![0u64; size.div_ceil(8)];
    // Aligned variable-length FILE_RENAME_INFO. Keep RootDirectory null and
    // ReplaceIfExists false. The input is the just-verified, still open object.
    unsafe {
        let ptr = buffer.as_mut_ptr().cast::<FILE_RENAME_INFO>();
        (*ptr).FileNameLength = (w.len() * 2) as u32;
        std::ptr::copy_nonoverlapping(
            w.as_ptr(),
            buffer.as_mut_ptr().cast::<u8>().add(offset).cast::<u16>(),
            w.len(),
        );
        SetFileInformationByHandle(
            HANDLE(file.as_raw_handle()),
            FileRenameInfo,
            ptr.cast(),
            size as u32,
        )
        .map_err(|_| Error::Blocked)?;
    }
    Ok(())
}

// DPAPI authenticates the protected plaintext. A checksum on the whole opaque blob also
// detects accidental changes to metadata that the OS may accept during decryption.
pub(super) fn record(data: Vec<u8>, seal: bool) -> Result<Vec<u8>> {
    framed(data, seal, protect)
}

// Ledger limits are distinct from the small installation, key and recovery records.
// The encrypted representation includes DPAPI headers and a whole-frame checksum.
pub(super) fn ledger(data: Vec<u8>, seal: bool) -> Result<Vec<u8>> {
    let (input, output) = if seal {
        (8 << 20, 9 << 20)
    } else {
        (9 << 20, 8 << 20)
    };
    if data.len() > input {
        return Err(Error::Blocked);
    }
    let result = framed(data, seal, |raw, mode| crypt(raw, mode, input))?;
    if result.is_empty() || result.len() > output {
        return Err(Error::Blocked);
    }
    Ok(result)
}

fn framed(
    data: Vec<u8>,
    seal: bool,
    transform: impl FnOnce(Vec<u8>, bool) -> Result<Vec<u8>>,
) -> Result<Vec<u8>> {
    const MAGIC: &[u8] = b"SJREC01";
    if seal {
        let mut saved = MAGIC.to_vec();
        saved.extend(transform(data, true)?);
        let checksum = crate::digest(&saved)?;
        saved.extend(checksum);
        Ok(saved)
    } else {
        if !data.starts_with(MAGIC) || data.len() <= MAGIC.len() + 32 {
            return Err(Error::Blocked);
        }
        let (encoded, checksum) = data.split_at(data.len() - 32);
        if crate::digest(encoded)? != checksum {
            return Err(Error::Blocked);
        }
        transform(encoded[MAGIC.len()..].to_vec(), false)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn receipt_limits_are_separate() {
        assert!(record(vec![0; 4097], true).is_err());
        assert!(ledger(vec![0; (8 << 20) + 1], true).is_err());
        assert!(ledger(vec![0; (9 << 20) + 1], false).is_err());
        let old = record(b"known".to_vec(), true).unwrap();
        assert_eq!(ledger(old, false).unwrap(), b"known");
    }
    #[test]
    fn multi_package_records_round_trip() {
        for n in [3980, 4096, 4192, 384 * 1024] {
            let body = vec![0x34; n];
            let mut receipt = ledger(body.clone(), true).unwrap();
            assert_eq!(ledger(receipt.clone(), false).unwrap(), body);
            receipt[n / 2] ^= 1;
            assert!(ledger(receipt, false).is_err());
        }
    }
    #[test]
    fn check_the_entire_opaque_record() {
        let raw = b"payload".to_vec();
        let original = record(raw.clone(), true).unwrap();
        assert_eq!(record(original.clone(), false).unwrap(), raw);
        for i in 0..original.len() {
            let mut bad = original.clone();
            bad[i] ^= 1;
            assert!(record(bad, false).is_err(), "{i}");
        }
    }
}

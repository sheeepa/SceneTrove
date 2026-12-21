use shijing_domain::{Error, Result};
use std::{
    fs::File,
    os::windows::{ffi::OsStrExt, io::AsRawHandle},
};
use windows::Win32::{Foundation::HANDLE, Security::Cryptography::*, Storage::FileSystem::*};

pub(super) fn identity(f: &File) -> Result<Vec<u8>> {
    file_id(f, false)
}
pub(super) fn alias_key(f: &File) -> Result<Vec<u8>> {
    file_id(f, true)
}
fn file_id(f: &File, alias_only: bool) -> Result<Vec<u8>> {
    let h = HANDLE(f.as_raw_handle());
    let mut id = FILE_ID_INFO::default();
    let mut basic = BY_HANDLE_FILE_INFORMATION::default();
    // Both outputs have their exact Win32 layout. The borrowed file outlives both calls.
    unsafe {
        GetFileInformationByHandleEx(
            h,
            FileIdInfo,
            (&mut id as *mut FILE_ID_INFO).cast(),
            size_of::<FILE_ID_INFO>() as u32,
        )
        .map_err(|_| Error::Blocked)?;
        GetFileInformationByHandle(h, &mut basic).map_err(|_| Error::Blocked)?;
    }
    if id.VolumeSerialNumber == 0
        || id.FileId.Identifier == [0; 16]
        || basic.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT.0 != 0
        || if alias_only {
            basic.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY.0 != 0 || basic.nNumberOfLinks < 2
        } else {
            basic.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY.0 == 0 && basic.nNumberOfLinks != 1
        }
    {
        return Err(Error::Blocked);
    }
    let mut out = id.VolumeSerialNumber.to_le_bytes().to_vec();
    out.extend(id.FileId.Identifier);
    out.extend(basic.ftCreationTime.dwLowDateTime.to_le_bytes());
    out.extend(basic.ftCreationTime.dwHighDateTime.to_le_bytes());
    Ok(out)
}
pub(super) fn sha256(input: &[u8]) -> Result<[u8; 32]> {
    if input.len() > u32::MAX as usize {
        return Err(Error::InvalidInput);
    }
    let mut out = [0u8; 32];
    // CNG synchronously borrows these slices and receives the fixed SHA-256 output size.
    unsafe { BCryptHash(BCRYPT_SHA256_ALG_HANDLE, None, input, &mut out) }
        .ok()
        .map_err(|_| Error::Storage)?;
    Ok(out)
}

pub(super) fn change_time(f: &File) -> Result<i64> {
    let mut basic = FILE_BASIC_INFO::default();
    // The borrowed open handle and fixed-size FILE_BASIC_INFO live through the synchronous call.
    unsafe {
        GetFileInformationByHandleEx(
            HANDLE(f.as_raw_handle()),
            FileBasicInfo,
            (&mut basic as *mut FILE_BASIC_INFO).cast(),
            size_of::<FILE_BASIC_INFO>() as u32,
        )
        .map_err(|_| Error::Blocked)?;
    }
    Ok(basic.ChangeTime)
}

pub(super) fn plain_stream(f: &File, dir: bool) -> Result<()> {
    let mut buffer = [0u64; 1024];
    // FileStreamInfo has variable-sized records. Reject additional records and anything
    // beyond the fixed seven UTF-16 units of the unnamed stream.
    unsafe {
        if let Err(error) = GetFileInformationByHandleEx(
            HANDLE(f.as_raw_handle()),
            FileStreamInfo,
            buffer.as_mut_ptr().cast(),
            size_of_val(&buffer) as u32,
        ) {
            if dir && error.code() == windows::Win32::Foundation::ERROR_HANDLE_EOF.to_hresult() {
                return Ok(());
            }
            return Err(Error::Blocked);
        }
        let info = &*buffer.as_ptr().cast::<FILE_STREAM_INFO>();
        if info.NextEntryOffset != 0 {
            return Err(Error::Blocked);
        }
        if dir || info.StreamNameLength != 14 {
            return Err(Error::Blocked);
        }
        let offset = std::mem::offset_of!(FILE_STREAM_INFO, StreamName);
        let raw =
            std::slice::from_raw_parts(buffer.as_ptr().cast::<u8>().add(offset).cast::<u16>(), 7);
        if raw.iter().copied().ne("::$DATA".encode_utf16()) {
            return Err(Error::Blocked);
        }
    }
    Ok(())
}

pub(super) fn local_volume(path: &std::path::Path) -> Result<()> {
    let mut root = path
        .ancestors()
        .last()
        .ok_or(Error::Blocked)?
        .as_os_str()
        .encode_wide()
        .collect::<Vec<_>>();
    root.push(0);
    // The zero-terminated root lives through this synchronous drive-type query.
    let kind = unsafe { GetDriveTypeW(windows::core::PCWSTR(root.as_ptr())) };
    if matches!(kind, 2 | 3) {
        Ok(())
    } else {
        Err(Error::Blocked)
    }
}

pub(super) fn hash_file(f: &mut File, size: u64) -> Result<[u8; 32]> {
    use std::io::Read;
    struct Hash(BCRYPT_HASH_HANDLE);
    impl Drop for Hash {
        fn drop(&mut self) {
            // Only a successful CreateHash constructs this guard. It is never cloned.
            unsafe {
                let _ = BCryptDestroyHash(self.0);
            }
        }
    }
    let mut raw = BCRYPT_HASH_HANDLE::default();
    // The SHA-256 pseudo-handle needs no release. CNG allocates the hash state.
    unsafe { BCryptCreateHash(BCRYPT_SHA256_ALG_HANDLE, &mut raw, None, None, 0) }
        .ok()
        .map_err(|_| Error::Storage)?;
    let state = Hash(raw);
    let mut remaining = size;
    let mut block = vec![0u8; 1024 * 1024];
    while remaining > 0 {
        let take = remaining.min(block.len() as u64) as usize;
        f.read_exact(&mut block[..take])
            .map_err(|_| Error::Blocked)?;
        // CNG borrows at most one MiB synchronously.
        unsafe { BCryptHashData(state.0, &block[..take], 0) }
            .ok()
            .map_err(|_| Error::Storage)?;
        remaining -= take as u64;
    }
    let mut hash = [0; 32];
    // The buffer is the exact length of this fixed algorithm's output.
    unsafe { BCryptFinishHash(state.0, &mut hash, 0) }
        .ok()
        .map_err(|_| Error::Storage)?;
    Ok(hash)
}

pub(super) fn fold_filename(value: &str) -> Result<String> {
    use windows::Win32::Globalization::{NormalizationKC, NormalizeString};
    let src = value.encode_utf16().collect::<Vec<_>>();
    if src.is_empty() || src.len() > 4096 || value.chars().any(char::is_control) {
        return Err(Error::InvalidInput);
    }
    let mut output = vec![0u16; src.len() * 20 + 8];
    // Both bounded slices remain live. The call takes an explicit source length.
    let n = unsafe { NormalizeString(NormalizationKC, &src, Some(&mut output)) };
    if n <= 0 {
        return Err(Error::InvalidInput);
    }
    Ok(String::from_utf16(&output[..n as usize])
        .map_err(|_| Error::InvalidInput)?
        .to_uppercase())
}

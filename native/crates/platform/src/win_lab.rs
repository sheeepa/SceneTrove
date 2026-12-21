//! Test-channel-only Windows wrappers. No process-wide configuration.
pub(super) use crate::win::plain_stream;
pub(super) use crate::win_receipt::{mac, protect, random, rename};
use shijing_domain::{Error, Result};
use std::{fs::File, os::windows::io::AsRawHandle, path::Path};
use windows::Win32::{Foundation::HANDLE, Storage::FileSystem::*};
pub(super) fn retire_verified(f: &File) -> Result<()> {
    let info = FILE_DISPOSITION_INFO { DeleteFile: true };
    // Called only on the open, locked and verified fixture handle. Never request
    // recursive deletion and never fall back to re-opening an arbitrary path.
    unsafe {
        SetFileInformationByHandle(
            HANDLE(f.as_raw_handle()),
            FileDispositionInfo,
            (&info as *const FILE_DISPOSITION_INFO).cast(),
            size_of::<FILE_DISPOSITION_INFO>() as u32,
        )
    }
    .map_err(|_| Error::Blocked)
}

pub(super) fn stage_birth(path: &Path, expected: &[u8], original: &[u8]) -> Result<()> {
    use std::{fs::OpenOptions, os::windows::fs::OpenOptionsExt};
    let f = OpenOptions::new()
        .access_mode(FILE_WRITE_ATTRIBUTES.0 | FILE_GENERIC_READ.0)
        .share_mode(FILE_SHARE_READ.0)
        .custom_flags(FILE_FLAG_OPEN_REPARSE_POINT.0 | FILE_FLAG_BACKUP_SEMANTICS.0)
        .open(path)
        .map_err(|_| Error::Blocked)?;
    if super::win::identity(&f)? != expected || original.len() != 32 {
        return Err(Error::Blocked);
    }
    let created = windows::Win32::Foundation::FILETIME {
        dwLowDateTime: u32::from_le_bytes(original[24..28].try_into().unwrap()),
        dwHighDateTime: u32::from_le_bytes(original[28..].try_into().unwrap()),
    };
    // On the newly staged write-locked handle only. Access/write timestamps are untouched.
    unsafe { SetFileTime(HANDLE(f.as_raw_handle()), Some(&created), None, None) }
        .map_err(|_| Error::Blocked)
}

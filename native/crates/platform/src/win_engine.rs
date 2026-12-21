//! Read only the single, locally registered UE 5.9 installation.
use shijing_domain::{Error, Result};
use std::{ffi::OsString, os::windows::ffi::OsStringExt, path::PathBuf};
use windows::{
    Win32::{
        Foundation::{ERROR_NO_MORE_ITEMS, ERROR_SUCCESS},
        System::Registry::*,
    },
    core::{PWSTR, w},
};

pub(super) fn installation() -> Result<PathBuf> {
    struct Key(HKEY);
    impl Drop for Key {
        fn drop(&mut self) {
            // Owned by this lookup, not the predefined current-user handle.
            let _ = unsafe { RegCloseKey(self.0) };
        }
    }
    let mut handle = HKEY::default();
    // A read-only, constant key, never enumerating projects.
    unsafe {
        RegOpenKeyExW(
            HKEY_CURRENT_USER,
            w!(r"SOFTWARE\Epic Games\Unreal Engine\Builds"),
            None,
            KEY_QUERY_VALUE,
            &mut handle,
        )
    }
    .ok()
    .map_err(|_| Error::Blocked)?;
    let key = Key(handle);
    let mut roots = Vec::new();
    for index in 0..128u32 {
        let mut name = [0u16; 4096];
        let mut n = name.len() as u32;
        let mut string = vec![0u16; 32768];
        let mut size = (string.len() * 2) as u32;
        let mut kind = 0;
        // Lengths refer to the full writable buffers above, in characters and bytes respectively.
        let status = unsafe {
            RegEnumValueW(
                key.0,
                index,
                Some(PWSTR(name.as_mut_ptr())),
                &mut n,
                None,
                Some(&mut kind),
                Some(string.as_mut_ptr().cast()),
                Some(&mut size),
            )
        };
        if status == ERROR_NO_MORE_ITEMS {
            if roots.len() == 1 {
                return Ok(roots.remove(0));
            }
            return Err(Error::Blocked);
        }
        if status != ERROR_SUCCESS || !size.is_multiple_of(2) || (size / 2) as usize > string.len()
        {
            return Err(Error::Blocked);
        }
        if kind != REG_SZ.0 {
            continue;
        }
        string.truncate((size / 2) as usize);
        if string.pop() != Some(0) || string.contains(&0) {
            return Err(Error::Blocked);
        }
        let path = PathBuf::from(OsString::from_wide(&string));
        if path
            .file_name()
            .is_some_and(|n| n.eq_ignore_ascii_case("UE_5.9"))
        {
            roots.push(path.join("Engine"))
        }
    }
    Err(Error::Blocked)
}

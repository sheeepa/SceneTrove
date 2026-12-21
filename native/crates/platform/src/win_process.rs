//! A model cannot outlive its owner, even if Core is forcibly terminated.
use shijing_domain::{Error, Result};
use std::{
    os::windows::io::{AsRawHandle, FromRawHandle, OwnedHandle},
    process::Child,
};
use windows::Win32::{
    Foundation::{ERROR_NO_MORE_FILES, HANDLE},
    System::{Diagnostics::ToolHelp::*, JobObjects::*},
};

pub(super) fn supervise(child: &Child) -> Result<OwnedHandle> {
    // Anonymous, non-inheritable handle. The child is blocked reading its bootstrap pipe.
    let job = unsafe { CreateJobObjectW(None, None) }.map_err(|_| Error::Blocked)?;
    // CreateJobObjectW returned a fresh handle. OwnedHandle is its only owner.
    let owned = unsafe { OwnedHandle::from_raw_handle(job.0) };
    let mut limit = JOBOBJECT_EXTENDED_LIMIT_INFORMATION::default();
    limit.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
    // Both process and limit live across the calls. No breakaway is granted.
    unsafe {
        SetInformationJobObject(
            job,
            JobObjectExtendedLimitInformation,
            std::ptr::from_ref(&limit).cast(),
            size_of_val(&limit) as u32,
        )
        .map_err(|_| Error::Blocked)?;
        AssignProcessToJobObject(job, HANDLE(child.as_raw_handle())).map_err(|_| Error::Blocked)?;
    }
    Ok(owned)
}

pub(crate) fn editor_present() -> Result<bool> {
    // Process names only, without reading command lines or opening user processes.
    let snapshot =
        unsafe { CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0) }.map_err(|_| Error::Blocked)?;
    // One owner, dropped when enumeration finishes.
    let _owned = unsafe { OwnedHandle::from_raw_handle(snapshot.0) };
    let mut entry = PROCESSENTRY32W {
        dwSize: size_of::<PROCESSENTRY32W>() as u32,
        ..Default::default()
    };
    // Output has its exact Win32 size and lifetime.
    unsafe { Process32FirstW(snapshot, &mut entry) }.map_err(|_| Error::Blocked)?;
    let mut desktop = false;
    loop {
        let len = entry
            .szExeFile
            .iter()
            .position(|&c| c == 0)
            .ok_or(Error::Blocked)?;
        let name = String::from_utf16_lossy(&entry.szExeFile[..len]).to_ascii_lowercase();
        desktop |= name == "explorer.exe";
        if [
            "unrealeditor",
            "ue4editor",
            "unrealbuildtool",
            "shadercompileworker",
        ]
        .iter()
        .any(|p| name.starts_with(p))
        {
            return Ok(true);
        }
        // The snapshot and writable entry are still held.
        if let Err(error) = unsafe { Process32NextW(snapshot, &mut entry) } {
            if error.code() != ERROR_NO_MORE_FILES.to_hresult() || !desktop {
                return Err(Error::Blocked);
            }
            return Ok(false);
        }
    }
}

/// Validate the OS identity behind a live observation. Never read another process's application data.
pub(crate) fn editor_started(pid: u32, expected: &std::path::Path) -> Result<u64> {
    use windows::{
        Win32::{
            Foundation::FILETIME,
            Security::{
                EqualSid, GetTokenInformation, TOKEN_INFORMATION_CLASS, TOKEN_QUERY, TOKEN_USER,
                TokenIsAppContainer, TokenSessionId, TokenUser,
            },
            System::Threading::*,
        },
        core::PWSTR,
    };
    fn user_token(process: HANDLE) -> Result<OwnedHandle> {
        let mut token = HANDLE::default();
        // Query-only handle. The caller holds the process for the duration of the call.
        unsafe { OpenProcessToken(process, TOKEN_QUERY, &mut token) }
            .map_err(|_| Error::Blocked)?;
        Ok(unsafe { OwnedHandle::from_raw_handle(token.0) })
    }
    fn get(
        handle: &OwnedHandle,
        class: TOKEN_INFORMATION_CLASS,
        buffer: &mut [u64],
    ) -> Result<u32> {
        let mut size = 0;
        // The caller provides aligned storage and checks the returned byte count.
        unsafe {
            GetTokenInformation(
                HANDLE(handle.as_raw_handle()),
                class,
                Some(buffer.as_mut_ptr().cast()),
                size_of_val(buffer) as u32,
                &mut size,
            )
        }
        .map_err(|_| Error::Blocked)?;
        Ok(size)
    }
    fn number(handle: &OwnedHandle, class: TOKEN_INFORMATION_CLASS) -> Result<u32> {
        let mut buf = [0u64];
        if get(handle, class, &mut buf)? != 4 {
            return Err(Error::Blocked);
        }
        Ok(buf[0] as u32)
    }
    if pid == 0 {
        return Err(Error::InvalidInput);
    }
    // PROCESS_QUERY_LIMITED_INFORMATION only. The owned handle prevents PID reuse during inspection.
    let raw = unsafe { OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid) }
        .map_err(|_| Error::Blocked)?;
    let _process = unsafe { OwnedHandle::from_raw_handle(raw.0) };
    let mut path = vec![0u16; 32768];
    let mut count = path.len() as u32;
    let mut times = [FILETIME::default(); 4];
    let [creation, exit, kernel, user] = &mut times;
    let mut status = 0u32;
    // All returned values are written to caller-owned buffers of the specified lengths.
    unsafe {
        QueryFullProcessImageNameW(
            raw,
            PROCESS_NAME_FORMAT(0),
            PWSTR(path.as_mut_ptr()),
            &mut count,
        )
        .map_err(|_| Error::Blocked)?;
        GetProcessTimes(raw, creation, exit, kernel, user).map_err(|_| Error::Blocked)?;
        GetExitCodeProcess(raw, &mut status).map_err(|_| Error::Blocked)?;
    }
    if status != 259
        || count as usize > path.len()
        || !String::from_utf16(&path[..count as usize])
            .map_err(|_| Error::Blocked)?
            .eq_ignore_ascii_case(&expected.to_str().ok_or(Error::Blocked)?.replace('/', "\\"))
    {
        return Err(Error::Blocked);
    }
    let editor = user_token(raw)?;
    // GetCurrentProcess returns a borrowed pseudo-handle.
    let current = user_token(unsafe { GetCurrentProcess() })?;
    if number(&editor, TokenIsAppContainer)? != 1
        || number(&editor, TokenSessionId)? != number(&current, TokenSessionId)?
    {
        return Err(Error::Blocked);
    }
    let mut a = [0u64; 128];
    let mut b = [0u64; 128];
    if get(&editor, TokenUser, &mut a)? < size_of::<TOKEN_USER>() as u32
        || get(&current, TokenUser, &mut b)? < size_of::<TOKEN_USER>() as u32
    {
        return Err(Error::Blocked);
    }
    // TOKEN_USER and both inline SID buffers remain alive and aligned until comparison completes.
    unsafe {
        EqualSid(
            (*a.as_ptr().cast::<TOKEN_USER>()).User.Sid,
            (*b.as_ptr().cast::<TOKEN_USER>()).User.Sid,
        )
    }
    .map_err(|_| Error::Blocked)?;
    Ok(u64::from(creation.dwHighDateTime) << 32 | u64::from(creation.dwLowDateTime))
}

pub(crate) fn free_bytes(p: &std::path::Path) -> Result<u64> {
    use std::os::windows::ffi::OsStrExt;
    let wide = p.as_os_str().encode_wide().chain([0]).collect::<Vec<_>>();
    let mut free = 0;
    // A nul-terminated absolute directory and an output value live for this call.
    unsafe {
        windows::Win32::Storage::FileSystem::GetDiskFreeSpaceExW(
            windows::core::PCWSTR(wide.as_ptr()),
            Some(&mut free),
            None,
            None,
        )
    }
    .map_err(|_| Error::Blocked)?;
    Ok(free)
}
pub(crate) fn memory_available() -> Result<u64> {
    use windows::Win32::System::SystemInformation::*;
    let mut m = MEMORYSTATUSEX {
        dwLength: size_of::<MEMORYSTATUSEX>() as u32,
        ..Default::default()
    };
    // A fresh, correctly sized caller-owned status record.
    unsafe { GlobalMemoryStatusEx(&mut m) }.map_err(|_| Error::Blocked)?;
    Ok(m.ullAvailPageFile)
}

/// Restrict a new, one-request validator. It cannot send requests before its input pipe is opened.
pub(super) fn validation_job(child: &Child) -> Result<OwnedHandle> {
    let handle = supervise(child)?;
    let job = HANDLE(handle.as_raw_handle());
    let mut limit = JOBOBJECT_EXTENDED_LIMIT_INFORMATION::default();
    limit.BasicLimitInformation.ActiveProcessLimit = 1;
    limit.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        | JOB_OBJECT_LIMIT_ACTIVE_PROCESS
        | JOB_OBJECT_LIMIT_PROCESS_MEMORY;
    limit.ProcessMemoryLimit = 96 * 1024 * 1024;
    // The fresh job has a single owner and no inheritable handles. This constrains
    // process count and private memory, not arbitrary third-party filesystem access.
    unsafe {
        SetInformationJobObject(
            job,
            JobObjectExtendedLimitInformation,
            std::ptr::from_ref(&limit).cast(),
            size_of_val(&limit) as u32,
        )
        .map_err(|_| Error::Blocked)?;
    }
    Ok(handle)
}

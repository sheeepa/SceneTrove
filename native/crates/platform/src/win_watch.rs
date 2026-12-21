//! One cancellable, overlapped directory handle per live root. Notifications
//! are only hints. All reads are re-authorized through discovery.
use super::*;
use shijing_application::library::Link;
use shijing_application::monitoring::{Events, Listener};
use std::{cell::UnsafeCell, os::windows::io::AsRawHandle};
use windows::Win32::{
    Foundation::{ERROR_IO_INCOMPLETE, HANDLE},
    Storage::FileSystem::*,
    System::IO::*,
};

struct Pending {
    state: UnsafeCell<OVERLAPPED>,
    bytes: UnsafeCell<[u32; 8192]>,
}
pub(super) struct Watch {
    file: File,
    pending: Box<Pending>,
    running: bool,
}
// SAFETY: the kernel is given only pointers into a stable heap allocation. The
// request has no callback or event borrowed from another thread. One owner polls
// or cancels it and Drop waits for completion before releasing memory.
unsafe impl Send for Watch {}

impl Watch {
    fn handle(&self) -> HANDLE {
        HANDLE(self.file.as_raw_handle())
    }
    pub(super) fn subscribe(source: &Link) -> Result<Box<dyn Listener>> {
        let _lock = discovery::guard_root(source)?;
        let file = OpenOptions::new()
            .access_mode(FILE_LIST_DIRECTORY.0 | FILE_READ_ATTRIBUTES.0)
            .share_mode(FILE_SHARE_READ.0 | FILE_SHARE_WRITE.0 | FILE_SHARE_DELETE.0)
            .custom_flags(
                FILE_FLAG_BACKUP_SEMANTICS.0
                    | FILE_FLAG_OPEN_REPARSE_POINT.0
                    | FILE_FLAG_OVERLAPPED.0,
            )
            .open(&source.root)
            .map_err(|_| Error::Blocked)?;
        let id = win::identity(&file)?;
        if !source.origin.chain.ends_with(&id) {
            return Err(Error::RevisionConflict);
        }
        let mut me = Self {
            file,
            pending: Box::new(Pending {
                state: UnsafeCell::new(OVERLAPPED::default()),
                bytes: UnsafeCell::new([0u32; 8192]),
            }),
            running: false,
        };
        me.arm()?;
        Ok(Box::new(me))
    }
    fn arm(&mut self) -> Result<()> {
        if self.running {
            return Err(Error::Busy);
        }
        *self.pending.state.get_mut() = OVERLAPPED::default();
        let changes = FILE_NOTIFY_CHANGE_DIR_NAME
            | FILE_NOTIFY_CHANGE_FILE_NAME
            | FILE_NOTIFY_CHANGE_LAST_WRITE
            | FILE_NOTIFY_CHANGE_SIZE
            | FILE_NOTIFY_CHANGE_CREATION;
        // SAFETY: both buffers remain allocated and exclusively used by this
        // request until GetOverlappedResult observes completion, including Drop.
        unsafe {
            ReadDirectoryChangesW(
                self.handle(),
                self.pending.bytes.get().cast(),
                32768,
                true,
                changes,
                None,
                Some(self.pending.state.get()),
                None,
            )
        }
        .map_err(|_| Error::Blocked)?;
        self.running = true;
        Ok(())
    }
}

impl Listener for Watch {
    fn take(&mut self) -> Result<Events> {
        if !self.running {
            return Err(Error::Blocked);
        }
        let mut count = 0;
        // SAFETY: no pointer escapes; state is the one used for this handle.
        if let Err(e) = unsafe {
            GetOverlappedResult(self.handle(), self.pending.state.get(), &mut count, false)
        } {
            if e.code() == ERROR_IO_INCOMPLETE.to_hresult() {
                return Ok(Events::Paths(vec![]));
            }
            return Err(Error::Blocked);
        }
        self.running = false;
        let parsed = if count == 0 || count > 32768 {
            Events::Overflow
        } else {
            let bytes: Vec<u8> = self
                .pending
                .bytes
                .get_mut()
                .iter()
                .take((count as usize).div_ceil(4))
                .flat_map(|v| v.to_le_bytes())
                .collect();
            records(&bytes[..count as usize])
                .map(Events::Paths)
                .unwrap_or(Events::Overflow)
        };
        self.arm()?;
        Ok(parsed)
    }
}
impl Drop for Watch {
    fn drop(&mut self) {
        if !self.running {
            return;
        }
        let mut count = 0;
        // SAFETY: the file remains open across cancellation and the mandatory
        // wait. ERROR_NOT_FOUND is possible if completion raced cancellation.
        unsafe {
            let _ = CancelIoEx(self.handle(), Some(self.pending.state.get()));
            let _ = GetOverlappedResult(self.handle(), self.pending.state.get(), &mut count, true);
        }
    }
}

fn records(mut raw: &[u8]) -> Option<Vec<String>> {
    let mut result = vec![];
    loop {
        let step = u32::from_le_bytes(raw.get(..4)?.try_into().ok()?) as usize;
        let size = u32::from_le_bytes(raw.get(8..12)?.try_into().ok()?) as usize;
        if size == 0 || size > 8192 || !size.is_multiple_of(2) || result.len() >= 256 {
            return None;
        }
        let name = raw
            .get(12..12 + size)?
            .as_chunks::<2>()
            .0
            .iter()
            .map(|b| u16::from_le_bytes(*b))
            .collect::<Vec<_>>();
        let path = String::from_utf16(&name).ok()?.replace('\\', "/");
        if path.contains([':', '\0']) || path.split('/').any(|part| matches!(part, "" | "." | ".."))
        {
            return None;
        }
        let action = u32::from_le_bytes(raw.get(4..8)?.try_into().ok()?);
        // Directory opens can emit FILE_ACTION_MODIFIED for metadata alone.
        // Names and renames always count. Modified contents require a relevant file.
        if action != 3
            || path.rsplit_once('.').is_some_and(|(_, ext)| {
                matches!(
                    ext.to_ascii_lowercase().as_str(),
                    "uasset"
                        | "umap"
                        | "uexp"
                        | "ubulk"
                        | "uptnl"
                        | "upayload"
                        | "uproject"
                        | "uplugin"
                        | "png"
                        | "jpg"
                        | "jpeg"
                        | "bin"
                        | "gltf"
                        | "glb"
                        | "obj"
                        | "mtl"
                        | "tga"
                        | "hdr"
                        | "exr"
                        | "fbx"
                )
            })
        {
            result.push(path);
        }
        if step == 0 {
            return Some(result);
        }
        if step < 12 + size {
            return None;
        }
        raw = raw.get(step..)?;
    }
}

#[cfg(test)]
mod tests {
    #[test]
    fn malformed_signal_requests_reconciliation() {
        assert!(super::records(&[0; 12]).is_none());
        let mut row = vec![0; 12];
        row[8] = 6;
        row.extend([65, 0, 92, 0, 66, 0]);
        assert_eq!(super::records(&row), Some(vec!["A/B".into()]));
        row[0] = 1;
        assert!(super::records(&row).is_none());
    }
}

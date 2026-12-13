use std::{
    cell::RefCell,
    io,
    os::windows::io::{AsRawHandle, FromRawHandle, OwnedHandle},
    ptr::null,
};

use windows_sys::Win32::System::Threading::{CreateEventW, ResetEvent};

thread_local! {
    static IDLE: RefCell<Option<OwnedHandle>> = const { RefCell::new(None) };
}

pub(super) fn acquire() -> io::Result<OwnedHandle> {
    let cached = IDLE
        .try_with(|slot| slot.try_borrow_mut().ok().and_then(|mut slot| slot.take()))
        .ok()
        .flatten();
    if let Some(event) = cached {
        // A completed operation can leave its manual-reset event signalled.
        if unsafe { ResetEvent(event.as_raw_handle()) } != 0 {
            return Ok(event);
        }
    }
    // Each lease exclusively owns its event, including nested or concurrent calls.
    let handle = unsafe { CreateEventW(null(), 1, 0, null()) };
    if handle.is_null() {
        return Err(io::Error::last_os_error());
    }
    Ok(unsafe { OwnedHandle::from_raw_handle(handle) })
}

pub(super) fn release(event: OwnedHandle) {
    // Only completed I/O may reach this point. At most one idle event is retained
    // per thread; a busy cache or thread teardown simply closes this lease.
    let _ = IDLE.try_with(move |slot| {
        if let Ok(mut slot) = slot.try_borrow_mut() {
            slot.get_or_insert(event);
        }
    });
}

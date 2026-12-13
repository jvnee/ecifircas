//! Reuse one Windows timer for serial audio deadlines without changing their cadence.

use std::{
    os::windows::io::{AsRawHandle, FromRawHandle, OwnedHandle},
    ptr::null,
    time::{Duration, Instant},
};

use windows_sys::Win32::{
    Foundation::WAIT_OBJECT_0,
    System::Threading::{
        CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, CreateWaitableTimerExW, INFINITE,
        SYNCHRONIZATION_SYNCHRONIZE, SetWaitableTimer, TIMER_MODIFY_STATE, WaitForSingleObject,
    },
};

pub struct Pacer {
    timer: Option<OwnedHandle>,
}

impl Default for Pacer {
    fn default() -> Self {
        // An unnamed, non-inheritable, auto-reset timer belongs only to this owner.
        let handle = unsafe {
            CreateWaitableTimerExW(
                null(),
                null(),
                CREATE_WAITABLE_TIMER_HIGH_RESOLUTION,
                TIMER_MODIFY_STATE | SYNCHRONIZATION_SYNCHRONIZE,
            )
        };
        Self {
            timer: (!handle.is_null()).then(|| unsafe { OwnedHandle::from_raw_handle(handle) }),
        }
    }
}

impl Pacer {
    pub fn sleep(&mut self, duration: Duration) {
        if duration.is_zero() {
            std::thread::sleep(duration);
            return;
        }
        let Some(deadline) = Instant::now().checked_add(duration) else {
            std::thread::sleep(duration);
            return;
        };
        if self.wait(duration) {
            return;
        }
        // Unsupported or failed timer operations retain the existing sleep path.
        // Discard the timer so a failed handle is never reused by the next deadline.
        self.timer = None;
        std::thread::sleep(deadline.saturating_duration_since(Instant::now()));
    }

    fn wait(&mut self, duration: Duration) -> bool {
        let Some(timer) = &self.timer else {
            return false;
        };
        let Ok(intervals) = i64::try_from(duration.as_nanos().div_ceil(100)) else {
            return false;
        };
        // Negative due times are relative 100 ns intervals. Round upward so
        // conversion cannot cause an early wake. No APC or recurring timer is used.
        let due = -intervals;
        unsafe {
            SetWaitableTimer(timer.as_raw_handle(), &due, 0, None, null(), 0) != 0
                && WaitForSingleObject(timer.as_raw_handle(), INFINITE) == WAIT_OBJECT_0
        }
    }
}

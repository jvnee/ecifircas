//! Observe the default playback endpoint's controls without changing them.
use std::time::{Duration, Instant};
use windows::Win32::{
    Media::Audio::{
        Endpoints::IAudioEndpointVolume, IMMDeviceEnumerator, MMDeviceEnumerator, eMultimedia,
        eRender,
    },
    System::Com::{
        CLSCTX_INPROC_SERVER, COINIT_MULTITHREADED, CoCreateInstance, CoInitializeEx,
        CoUninitialize,
    },
};

fn observe() -> windows::core::Result<()> {
    // All interfaces stay on this thread and are released before its apartment.
    let enumerator: IMMDeviceEnumerator =
        unsafe { CoCreateInstance(&MMDeviceEnumerator, None, CLSCTX_INPROC_SERVER)? };
    let device = unsafe { enumerator.GetDefaultAudioEndpoint(eRender, eMultimedia)? };
    let controls: IAudioEndpointVolume = unsafe { device.Activate(CLSCTX_INPROC_SERVER, None)? };
    let end = Instant::now() + Duration::from_secs(30);
    let mut previous = None;
    while Instant::now() < end {
        let muted = unsafe { controls.GetMute()? }.as_bool();
        let scalar = unsafe { controls.GetMasterVolumeLevelScalar()? };
        let db = unsafe { controls.GetMasterVolumeLevel()? };
        let current = (muted, scalar.to_bits(), db.to_bits());
        if previous != Some(current) {
            println!("ENDPOINT_CONTROLS muted={muted} scalar={scalar:.4} db={db:.2}");
            previous = Some(current);
        }
        std::thread::sleep(Duration::from_millis(100));
    }
    Ok(())
}

fn main() -> windows::core::Result<()> {
    unsafe { CoInitializeEx(None, COINIT_MULTITHREADED).ok()? };
    let result = observe();
    unsafe { CoUninitialize() };
    result
}

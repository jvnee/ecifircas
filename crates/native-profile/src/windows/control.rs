//! Bounded, local-only playback control. No client-supplied paths or commands.
use crate::playback::{Command, Control, REQUEST_LEN, Request, Settings};
use std::{
    io,
    os::windows::io::{AsRawHandle, FromRawHandle, OwnedHandle},
    ptr::{null, null_mut},
    sync::{
        Arc,
        atomic::{AtomicBool, Ordering},
    },
    thread::{self, JoinHandle},
    time::{Duration, Instant},
};
use windows_sys::{
    Win32::{
        Foundation::{ERROR_PIPE_CONNECTED, INVALID_HANDLE_VALUE, LocalFree},
        Security::{
            Authorization::ConvertStringSecurityDescriptorToSecurityDescriptorW,
            SECURITY_ATTRIBUTES,
        },
        Storage::FileSystem::{
            FILE_FLAG_FIRST_PIPE_INSTANCE, PIPE_ACCESS_DUPLEX, ReadFile, WriteFile,
        },
        System::{
            Pipes::{
                ConnectNamedPipe, CreateNamedPipeW, DisconnectNamedPipe, PIPE_NOWAIT,
                PIPE_REJECT_REMOTE_CLIENTS, PeekNamedPipe,
            },
            Registry::{
                HKEY, HKEY_LOCAL_MACHINE, KEY_QUERY_VALUE, KEY_SET_VALUE, REG_BINARY, REG_DWORD,
                RegCloseKey, RegCreateKeyExW, RegOpenKeyExW, RegQueryValueExW, RegSetValueExW,
            },
        },
    },
    w,
};

pub const PIPE_NAME: &str = "Ecifircas.Playback.v4";
struct Descriptor(*mut std::ffi::c_void);
impl Descriptor {
    fn new(sddl: &str) -> io::Result<Self> {
        let text: Vec<_> = sddl.encode_utf16().chain([0]).collect();
        let mut descriptor = null_mut();
        // Windows allocates a descriptor copied by CreateNamedPipe/RegCreateKeyEx.
        if unsafe {
            ConvertStringSecurityDescriptorToSecurityDescriptorW(
                text.as_ptr(),
                1,
                &mut descriptor,
                null_mut(),
            )
        } == 0
        {
            return Err(io::Error::last_os_error());
        }
        Ok(Self(descriptor))
    }
    fn attributes(&self) -> SECURITY_ATTRIBUTES {
        SECURITY_ATTRIBUTES {
            nLength: size_of::<SECURITY_ATTRIBUTES>() as u32,
            lpSecurityDescriptor: self.0,
            bInheritHandle: 0,
        }
    }
}
impl Drop for Descriptor {
    fn drop(&mut self) {
        unsafe {
            LocalFree(self.0);
        }
    }
}
struct Key(HKEY);
impl Drop for Key {
    fn drop(&mut self) {
        unsafe {
            RegCloseKey(self.0);
        }
    }
}
fn registry_path(key: u64) -> Vec<u16> {
    format!("SOFTWARE\\Ecifircas\\Playback\\{key:016X}")
        .encode_utf16()
        .chain([0])
        .collect()
}

pub fn load_settings(key: u64) -> Settings {
    let mut handle = null_mut();
    // This location is fixed by the service; the only variable is its device key.
    if unsafe {
        RegOpenKeyExW(
            HKEY_LOCAL_MACHINE,
            registry_path(key).as_ptr(),
            0,
            KEY_QUERY_VALUE,
            &mut handle,
        )
    } != 0
    {
        return Settings::first_connection();
    }
    let handle = Key(handle);
    let mut value = [0_u8; 4];
    let mut size = 4;
    let mut kind = 0;
    let status = unsafe {
        RegQueryValueExW(
            handle.0,
            w!("Preferences"),
            null(),
            &mut kind,
            value.as_mut_ptr(),
            &mut size,
        )
    };
    if status == 0 && size == 4 && kind == REG_DWORD {
        Settings::decode(u32::from_le_bytes(value)).unwrap_or_else(Settings::first_connection)
    } else {
        Settings::first_connection()
    }
}
pub fn save_settings(key: u64, settings: Settings) -> io::Result<()> {
    let descriptor = Descriptor::new("D:P(A;;KA;;;SY)(A;;KA;;;BA)(A;;KR;;;BU)")?;
    let attributes = descriptor.attributes();
    let mut handle = null_mut();
    let result = unsafe {
        RegCreateKeyExW(
            HKEY_LOCAL_MACHINE,
            registry_path(key).as_ptr(),
            0,
            null(),
            0,
            KEY_SET_VALUE,
            &attributes,
            &mut handle,
            null_mut(),
        )
    };
    if result != 0 {
        return Err(io::Error::from_raw_os_error(result as i32));
    }
    let handle = Key(handle);
    let bytes = settings.encode().to_le_bytes();
    let result =
        unsafe { RegSetValueExW(handle.0, w!("Preferences"), 0, REG_DWORD, bytes.as_ptr(), 4) };
    if result == 0 {
        Ok(())
    } else {
        Err(io::Error::from_raw_os_error(result as i32))
    }
}

pub fn start(control: Arc<Control>, stop: &'static AtomicBool) -> io::Result<JoinHandle<()>> {
    start_named(control, stop, PIPE_NAME)
}
pub fn load_equalizer(key: u64) -> Option<audio_io::equalizer::Preset> {
    use audio_io::equalizer::{PACKET_LEN, Preset};
    let mut handle = null_mut();
    // Only the service's fixed device-scoped registry key is read.
    if unsafe {
        RegOpenKeyExW(
            HKEY_LOCAL_MACHINE,
            registry_path(key).as_ptr(),
            0,
            KEY_QUERY_VALUE,
            &mut handle,
        )
    } != 0
    {
        return None;
    }
    let handle = Key(handle);
    let mut bytes = [0; PACKET_LEN];
    let mut size = PACKET_LEN as u32;
    let mut kind = 0;
    let result = unsafe {
        RegQueryValueExW(
            handle.0,
            w!("Equalizer"),
            null_mut(),
            &mut kind,
            bytes.as_mut_ptr(),
            &mut size,
        )
    };
    if result != 0 || kind != REG_BINARY || size != PACKET_LEN as u32 {
        return None;
    }
    let (owner, preset) = Preset::request(&bytes)?;
    (owner == key).then_some(preset?)
}
fn save_equalizer(key: u64, preset: audio_io::equalizer::Preset) -> io::Result<()> {
    if !preset.valid() {
        return Err(io::Error::new(
            io::ErrorKind::InvalidInput,
            "invalid EQ preset",
        ));
    }
    let descriptor = Descriptor::new("D:P(A;;GA;;;SY)(A;;GA;;;BA)")?;
    let attributes = descriptor.attributes();
    let mut handle = null_mut();
    let result = unsafe {
        RegCreateKeyExW(
            HKEY_LOCAL_MACHINE,
            registry_path(key).as_ptr(),
            0,
            null(),
            0,
            KEY_SET_VALUE,
            &attributes,
            &mut handle,
            null_mut(),
        )
    };
    if result != 0 {
        return Err(io::Error::from_raw_os_error(result as i32));
    }
    let handle = Key(handle);
    let mut bytes = preset.packet(key, 1);
    bytes[..4].copy_from_slice(b"SEQ1");
    let result = unsafe {
        RegSetValueExW(
            handle.0,
            w!("Equalizer"),
            0,
            REG_BINARY,
            bytes.as_ptr(),
            bytes.len() as u32,
        )
    };
    if result == 0 {
        Ok(())
    } else {
        Err(io::Error::from_raw_os_error(result as i32))
    }
}
pub fn start_equalizer(
    control: Arc<Control>,
    stop: &'static AtomicBool,
) -> io::Result<JoinHandle<()>> {
    start_server_named(control, stop, "Ecifircas.Equalizer.v1", true)
}
fn start_named(
    control: Arc<Control>,
    stop: &'static AtomicBool,
    name: &str,
) -> io::Result<JoinHandle<()>> {
    start_server_named(control, stop, name, false)
}
fn start_server_named(
    control: Arc<Control>,
    stop: &'static AtomicBool,
    name: &str,
    equalizer: bool,
) -> io::Result<JoinHandle<()>> {
    // Interactive users may exchange bytes, but cannot create another server
    // instance (FILE_CREATE_PIPE_INSTANCE aliases FILE_APPEND_DATA, bit 0x4).
    let descriptor =
        Descriptor::new("D:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;0x12019b;;;IU)(A;;0x12019b;;;OW)")?;
    let name: Vec<_> = format!("\\\\.\\pipe\\{name}")
        .encode_utf16()
        .chain([0])
        .collect();
    let attributes = descriptor.attributes();
    let handle = unsafe {
        CreateNamedPipeW(
            name.as_ptr(),
            PIPE_ACCESS_DUPLEX | FILE_FLAG_FIRST_PIPE_INSTANCE,
            PIPE_NOWAIT | PIPE_REJECT_REMOTE_CLIENTS,
            1,
            1024,
            1024,
            500,
            &attributes,
        )
    };
    if handle == INVALID_HANDLE_VALUE {
        return Err(io::Error::last_os_error());
    }
    let pipe = unsafe { OwnedHandle::from_raw_handle(handle) };
    thread::Builder::new()
        .name("playback controls".into())
        .spawn(move || {
            let handle = pipe.as_raw_handle();
            let mut connected_at = None;
            let mut received = 0;
            let request_len = if equalizer {
                audio_io::equalizer::PACKET_LEN
            } else {
                REQUEST_LEN
            };
            let mut bytes = vec![0; request_len];
            let mut answered = false;
            while !stop.load(Ordering::Acquire) {
                thread::sleep(Duration::from_millis(20));
                if connected_at.is_none() {
                    let connected = unsafe { ConnectNamedPipe(handle, null_mut()) } != 0
                        || io::Error::last_os_error().raw_os_error()
                            == Some(ERROR_PIPE_CONNECTED as i32);
                    if !connected {
                        continue;
                    }
                    connected_at = Some(Instant::now());
                    received = 0;
                    answered = false;
                    bytes.fill(0);
                }
                let mut available = 0;
                let readable = unsafe {
                    PeekNamedPipe(
                        handle,
                        null_mut(),
                        0,
                        null_mut(),
                        &mut available,
                        null_mut(),
                    )
                } != 0;
                if !readable
                    || connected_at.is_some_and(|at| at.elapsed() >= Duration::from_secs(2))
                {
                    unsafe {
                        DisconnectNamedPipe(handle);
                    }
                    connected_at = None;
                    continue;
                }
                if answered || available == 0 {
                    continue;
                }
                let mut valid = available as usize <= request_len - received;
                if valid {
                    let mut read = 0;
                    valid = unsafe {
                        ReadFile(
                            handle,
                            bytes[received..].as_mut_ptr(),
                            available,
                            &mut read,
                            null_mut(),
                        )
                    } != 0;
                    received += read as usize;
                    if valid && received < request_len {
                        continue;
                    }
                }
                let request = valid.then(|| Request::decode(&bytes)).flatten();
                let mut reply = if equalizer {
                    control
                        .equalizer_exchange_with(if valid { &bytes } else { &[] }, save_equalizer)
                        .to_vec()
                } else {
                    control
                        .handle(
                            request.unwrap_or(Request {
                                key: 0,
                                command: Command::Get,
                            }),
                            save_settings,
                        )
                        .to_vec()
                };
                if !equalizer && request.is_none() {
                    reply[5] = 1;
                } else if !equalizer {
                    reply[4] = reply[4].max(bytes[4]);
                }
                let mut written = 0;
                let sent = unsafe {
                    WriteFile(
                        handle,
                        reply.as_ptr(),
                        reply.len() as u32,
                        &mut written,
                        null_mut(),
                    )
                } != 0
                    && written == reply.len() as u32;
                if !sent {
                    unsafe {
                        DisconnectNamedPipe(handle);
                    }
                    connected_at = None;
                } else {
                    answered = true;
                    connected_at = Some(Instant::now());
                }
                // Keep the pipe alive until the client has read and closed. Flushing
                // a hostile client's pipe could otherwise block service shutdown.
            }
            unsafe {
                DisconnectNamedPipe(handle);
            }
        })
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::{
        fs::OpenOptions,
        io::{Read, Write},
        os::windows::fs::OpenOptionsExt,
    };
    use windows_sys::Win32::System::Pipes::SetNamedPipeHandleState;
    static STOP: AtomicBool = AtomicBool::new(false);
    struct Running(Option<JoinHandle<()>>);
    impl Drop for Running {
        fn drop(&mut self) {
            STOP.store(true, Ordering::Release);
            if let Some(thread) = self.0.take() {
                thread.join().unwrap();
            }
        }
    }
    fn client(name: &str) -> std::fs::File {
        let deadline = Instant::now() + Duration::from_secs(3);
        loop {
            match OpenOptions::new()
                .read(true)
                .write(true)
                .access_mode(0x12019b)
                .open(format!("\\\\.\\pipe\\{name}"))
            {
                Ok(file) => {
                    let mode = PIPE_NOWAIT;
                    assert_ne!(
                        unsafe {
                            SetNamedPipeHandleState(file.as_raw_handle(), &mode, null(), null())
                        },
                        0
                    );
                    return file;
                }
                Err(error) => {
                    assert!(Instant::now() < deadline, "{error}");
                    thread::sleep(Duration::from_millis(10));
                }
            }
        }
    }
    fn exchange(name: &str, bytes: &[u8]) -> [u8; 32] {
        let mut client = client(name);
        client.write_all(bytes).unwrap();
        let deadline = Instant::now() + Duration::from_secs(3);
        let mut reply = [0; 32];
        let mut offset = 0;
        while offset < reply.len() {
            assert!(Instant::now() < deadline, "bounded pipe reply timed out");
            match client.read(&mut reply[offset..]) {
                Ok(length) => offset += length,
                Err(error) if error.raw_os_error() == Some(232) => (),
                Err(error) => panic!("{error}"),
            }
            thread::sleep(Duration::from_millis(5));
        }
        reply
    }
    #[test]
    fn eq_pipe_rejects_cross_device_and_malformed_requests_without_registry_writes() {
        use audio_io::equalizer::{PACKET_LEN, Preset};
        static EQ_STOP: AtomicBool = AtomicBool::new(false);
        struct EqRunning(Option<JoinHandle<()>>);
        impl Drop for EqRunning {
            fn drop(&mut self) {
                EQ_STOP.store(true, Ordering::Release);
                if let Some(thread) = self.0.take() {
                    thread.join().unwrap();
                }
            }
        }
        EQ_STOP.store(false, Ordering::Release);
        let control = Arc::new(Control::default());
        control.bind(77, Settings::default);
        let name = format!("Ecifircas.Eq.Check.{}", std::process::id());
        let mut running = EqRunning(Some(
            start_server_named(control, &EQ_STOP, &name, true).unwrap(),
        ));
        let exchange = |request: &[u8]| {
            let mut connection = client(&name);
            connection.write_all(request).unwrap();
            let began = Instant::now();
            let mut reply = [0; PACKET_LEN];
            let mut offset = 0;
            while offset < reply.len() {
                assert!(began.elapsed() < Duration::from_secs(3));
                match connection.read(&mut reply[offset..]) {
                    Ok(0) => thread::sleep(Duration::from_millis(5)),
                    Ok(n) => offset += n,
                    Err(error) if error.raw_os_error() == Some(232) => {
                        thread::sleep(Duration::from_millis(5))
                    }
                    Err(error) => panic!("{error}"),
                }
            }
            reply
        };
        let mut get = [0; PACKET_LEN];
        get[..4].copy_from_slice(b"SEQ1");
        get[4] = 1;
        get[8..16].copy_from_slice(&77_u64.to_le_bytes());
        assert_eq!(exchange(&get)[5], 0);
        get[8..16].copy_from_slice(&78_u64.to_le_bytes());
        assert_eq!(exchange(&get)[5], 2);
        let mut invalid = Preset::default().packet(77, 1);
        invalid[..4].copy_from_slice(b"SEQ1");
        invalid[7] = 21;
        assert_eq!(exchange(&invalid)[5], 1);
        EQ_STOP.store(true, Ordering::Release);
        running.0.take().unwrap().join().unwrap();
    }
    #[test]
    fn local_pipe_is_bounded_rejects_bad_messages_and_stops_with_an_idle_client() {
        let name = format!("Ecifircas.Test.{}", std::process::id());
        let control = Arc::new(Control::default());
        control.bind(17, Settings::default);
        let mut server = Running(Some(start_named(control.clone(), &STOP, &name).unwrap()));
        assert!(
            start_named(control, &STOP, &name).is_err(),
            "first-instance ownership must reject a second server"
        );
        let mut request = [0; REQUEST_LEN];
        request[..4].copy_from_slice(b"OLDC");
        request[4] = 4;
        let response = exchange(&name, &request);
        assert_eq!(response[5], 0);
        assert_eq!(u64::from_le_bytes(response[16..24].try_into().unwrap()), 17);
        request[4] = 5;
        let response = exchange(&name, &request);
        assert_eq!((response[4], response[5]), (5, 0));
        request[4] = 4;
        request[5] = 77;
        assert_eq!(exchange(&name, &request)[5], 1);
        assert_eq!(exchange(&name, &[0; 64])[5], 1);
        request[5] = 1;
        request[8] = 1;
        request[16..].copy_from_slice(&18_u64.to_le_bytes());
        assert_eq!(exchange(&name, &request)[5], 3);
        let _idle_client = client(&name);
        let began = Instant::now();
        STOP.store(true, Ordering::Release);
        server.0.take().unwrap().join().unwrap();
        assert!(began.elapsed() < Duration::from_millis(500));
    }
}

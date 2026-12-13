use audio_io::equalizer::{Band, Preset};
use native_profile::playback::{Control, Settings};

fn request(key: u64, preset: Preset) -> [u8; audio_io::equalizer::PACKET_LEN] {
    let mut bytes = preset.packet(key, 1);
    bytes[..4].copy_from_slice(b"SEQ1");
    bytes
}
#[test]
fn equalizer_is_device_scoped_and_persistence_failures_do_not_apply() {
    let control = Control::default();
    control.bind(11, Settings::default);
    let mut preset = Preset {
        enabled: true,
        count: 1,
        preamp: -6.0,
        ..Preset::default()
    };
    preset.bands[0] = Band {
        kind: 0,
        enabled: true,
        hz: 1000.0,
        gain: 3.0,
        q: 1.0,
    };
    let failed = control.equalizer_exchange_with(&request(11, preset), |_, _| {
        Err(std::io::Error::other("fixture save failure"))
    });
    assert_eq!(failed[5], 4);
    assert!(!control.equalizer.snapshot().unwrap().2.enabled);
    let reply = control.equalizer_exchange_with(&request(11, preset), |key, value| {
        assert_eq!(key, 11);
        assert_eq!(value, preset);
        Ok(())
    });
    assert_eq!(reply[5], 0);
    assert_eq!(control.equalizer.snapshot().unwrap().2, preset);
    assert_eq!(
        control.equalizer_exchange(&request(12, Preset::default()))[5],
        2
    );
    assert_eq!(control.equalizer.snapshot().unwrap().2, preset);
    control.bind(11, Settings::default);
    assert_eq!(control.equalizer.snapshot().unwrap().2, preset);
    control.bind(12, Settings::default);
    assert!(!control.equalizer.snapshot().unwrap().2.enabled);
}
#[test]
fn invalid_filters_never_reach_persistence() {
    let control = Control::default();
    control.bind(7, Settings::default);
    let mut bytes = request(7, Preset::default());
    bytes[7] = 21;
    assert_eq!(
        control
            .equalizer_exchange_with(&bytes, |_, _| panic!("invalid packet reached persistence"))
            [5],
        1
    );
}

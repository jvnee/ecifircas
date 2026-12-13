//! Offline throughput check. Does not open an audio device.
use audio_io::equalizer::{Band, Preset, Processor};
fn main() {
    for rate in [44100, 48000, 88200, 96000] {
        let mut preset = Preset {
            enabled: true,
            count: 20,
            preamp: -12.0,
            ..Preset::default()
        };
        for (i, band) in preset.bands.iter_mut().enumerate() {
            *band = Band {
                kind: 0,
                enabled: true,
                hz: 30.0 * 1.35_f64.powi(i as i32),
                gain: if i % 2 == 0 { 1.0 } else { -1.0 },
                q: 1.0,
            };
        }
        let mut dsp = Processor::new(rate).unwrap();
        dsp.request(preset);
        let began = std::time::Instant::now();
        let frames = rate * 5;
        for i in 0..frames {
            if i % 128 == 0 {
                dsp.advance_pending();
            }
            std::hint::black_box(dsp.process([0.1, -0.1]));
        }
        println!(
            "{rate} Hz, 20 stereo filters: {:.2} ms to process 5000 ms of PCM",
            began.elapsed().as_secs_f64() * 1000.0
        );
    }
}

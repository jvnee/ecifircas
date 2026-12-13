//! Compare complete encoded frames with the original direct analysis path.
use ldac_core::{
    Channels, Header, Rate,
    encode::{Quality, Stereo},
};

#[path = "../examples/support/mdct_reference.rs"]
mod mdct;
#[allow(dead_code)]
#[path = "../src/encode.rs"]
mod reference_encoder;
#[allow(dead_code)]
#[path = "../src/spectrum.rs"]
mod spectrum;

#[test]
fn fft_analysis_preserves_encoded_frames_at_all_rates_and_quality_tiers() {
    for rate in [Rate::Hz44100, Rate::Hz48000, Rate::Hz88200, Rate::Hz96000] {
        let n = usize::from(rate.samples_per_channel());
        for (quality, reference_quality) in [
            (Quality::Kbps330, reference_encoder::Quality::Kbps330),
            (Quality::Kbps660, reference_encoder::Quality::Kbps660),
            (Quality::Kbps990, reference_encoder::Quality::Kbps990),
        ] {
            let mut before = reference_encoder::Stereo::new(rate, reference_quality);
            let mut after = Stereo::new(rate, quality);
            for hop in 0..64 {
                let left: Vec<_> = (0..n)
                    .map(|i| {
                        let t = (hop * n + i) as f64;
                        (t * 0.017).sin() * 0.42
                            + (((i * 19 + hop * 13) % 61) as f64 - 30.0) / 3000.0
                    })
                    .collect();
                let right: Vec<_> = (0..n)
                    .map(|i| {
                        let t = (hop * n + i) as f64;
                        (t * 0.030).sin() * 0.42
                            + (((i * 19 + hop * 13 + 7) % 61) as f64 - 30.0) / 3000.0
                    })
                    .collect();
                assert_eq!(
                    before.encode(&left, &right).unwrap(),
                    after.encode(&left, &right).unwrap(),
                    "{rate:?}, {quality:?}, hop {hop}"
                );
            }
        }
    }
}

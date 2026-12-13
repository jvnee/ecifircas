//! Benchmarks the complete encoder against its original transform, without hardware.
use std::{hint::black_box, time::Instant};

use ldac_core::{
    Channels, Header, Rate,
    encode::{Quality, Stereo},
};

#[allow(dead_code)]
#[path = "../src/spectrum.rs"]
mod spectrum;

#[path = "support/mdct_reference.rs"]
mod mdct;
#[allow(dead_code)]
#[path = "../src/encode.rs"]
mod reference_encoder;

fn signal(samples: usize) -> Vec<[Vec<f64>; 2]> {
    (0..16)
        .map(|frame| {
            std::array::from_fn(|channel| {
                (0..samples)
                    .map(|i| {
                        let t = (frame * samples + i) as f64;
                        (t * (0.017 + channel as f64 * 0.013)).sin() * 0.42
                            + (((i * 19 + frame * 13 + channel * 7) % 61) as f64 - 30.0) / 3000.0
                    })
                    .collect()
            })
        })
        .collect()
}

fn median(mut run: impl FnMut() -> f64) -> f64 {
    let mut values = [0.0; 5];
    for v in &mut values {
        *v = run();
    }
    values.sort_by(f64::total_cmp);
    values[2]
}

fn main() {
    println!("rate,reference_encode_ms,optimized_encode_ms,speedup,hops,exact_fixture_frames");
    for rate in [Rate::Hz44100, Rate::Hz48000, Rate::Hz88200, Rate::Hz96000] {
        let samples = usize::from(rate.samples_per_channel());
        let frames = signal(samples);
        let mut exact = 0;
        for quality in [Quality::Kbps330, Quality::Kbps660, Quality::Kbps990] {
            let before_quality = match quality {
                Quality::Kbps330 => reference_encoder::Quality::Kbps330,
                Quality::Kbps660 => reference_encoder::Quality::Kbps660,
                Quality::Kbps990 => reference_encoder::Quality::Kbps990,
            };
            let mut before = reference_encoder::Stereo::new(rate, before_quality);
            let mut after = Stereo::new(rate, quality);
            for i in 0..64 {
                let pair = &frames[i % frames.len()];
                let old = before.encode(&pair[0], &pair[1]).unwrap();
                let new = after.encode(&pair[0], &pair[1]).unwrap();
                assert_eq!(
                    old, new,
                    "Encoded payload changed at {rate:?}, {quality:?}, hop {i}"
                );
                exact += 1;
            }
        }
        let hops = 1000;
        let mut before = reference_encoder::Stereo::new(rate, reference_encoder::Quality::Kbps990);
        let mut after = Stereo::new(rate, Quality::Kbps990);
        let reference = median(|| {
            let start = Instant::now();
            for i in 0..hops {
                let pair = &frames[i % frames.len()];
                black_box(
                    before
                        .encode(black_box(&pair[0]), black_box(&pair[1]))
                        .unwrap(),
                );
            }
            start.elapsed().as_secs_f64() * 1000.0
        });
        let optimized = median(|| {
            let start = Instant::now();
            for i in 0..hops {
                let pair = &frames[i % frames.len()];
                black_box(
                    after
                        .encode(black_box(&pair[0]), black_box(&pair[1]))
                        .unwrap(),
                );
            }
            start.elapsed().as_secs_f64() * 1000.0
        });
        println!(
            "{},{reference:.3},{optimized:.3},{:.3},{hops},{exact}",
            rate.hertz(),
            reference / optimized
        );
    }
}

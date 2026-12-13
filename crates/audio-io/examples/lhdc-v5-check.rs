#[cfg(windows)]
fn main() -> Result<(), String> {
    use audio_io::fixed_encoder::FixedEncoder;
    use bt_avdtp::{Capability, lhdc::LhdcV5Config};
    for (rate, samples) in [(44_100, 240), (48_000, 240), (96_000, 480), (192_000, 960)] {
        for bits in [16, 24] {
            let mut cap = LhdcV5Config::local_capability();
            cap[9] = if bits == 16 { 0x14 } else { 0x12 };
            let config = LhdcV5Config::select_format(
                &[
                    Capability {
                        category: 1,
                        bytes: &[],
                    },
                    Capability {
                        category: 7,
                        bytes: &cap,
                    },
                ],
                rate,
                Some(bits),
            )
            .map_err(|e| format!("{e:?}"))?;
            let mut encoder = FixedEncoder::new(bt_avdtp::a2dp::FixedCodec::LhdcV5(config))?;
            let mut reference = FixedEncoder::new(bt_avdtp::a2dp::FixedCodec::LhdcV5(config))?;
            let mut untouched = vec![0x5a];
            if encoder
                .append(
                    &vec![f64::NAN; samples],
                    &vec![0.0; samples],
                    &mut untouched,
                )
                .is_ok()
                || untouched != [0x5a]
            {
                return Err("LHDC V5 accepted invalid PCM or changed the output buffer.".into());
            }
            for frame in 0..400 {
                let left: Vec<_> = (0..samples)
                    .map(|n| {
                        ((frame * samples + n) as f64 * std::f64::consts::TAU * 440.0
                            / f64::from(rate))
                        .sin()
                            * 0.3
                    })
                    .collect();
                let right: Vec<_> = (0..samples)
                    .map(|n| {
                        ((frame * samples + n) as f64 * std::f64::consts::TAU * 997.0
                            / f64::from(rate))
                        .sin()
                            * 0.2
                    })
                    .collect();
                let mut encoded = Vec::new();
                encoder.append(&left, &right, &mut encoded)?;
                let mut expected = Vec::new();
                reference.append(&left, &right, &mut expected)?;
                if encoded != expected {
                    return Err("Rejected PCM advanced the LHDC encoder state.".into());
                }
                if config.frame_count(&encoded).map_err(|e| format!("{e:?}"))? != 1
                    || encoded.len() > config.frame_bytes()
                {
                    return Err("LHDC V5 packet boundary failure.".into());
                }
            }
            println!(
                "Bundled LHDC V5 ABI: {rate} Hz {bits}-bit, 400 complete frames within budget"
            );
        }
    }
    Ok(())
}
#[cfg(not(windows))]
fn main() {}

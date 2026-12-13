//! Exercise the USB encoder and packetizer without opening an audio device.
use audio_io::fixed_encoder::FixedEncoder;
use bt_avdtp::{
    Capability,
    a2dp::{FixedCodec, RtpStream},
    aac::AacConfig,
};

fn main() -> Result<(), String> {
    let directory = std::env::args()
        .nth(1)
        .ok_or("Provide a fixture directory")?;
    std::fs::create_dir_all(&directory).map_err(|e| e.to_string())?;
    let config = AacConfig::select_with_ceiling(
        &[
            Capability {
                category: 1,
                bytes: &[],
            },
            Capability {
                category: 7,
                bytes: &[0, 2, 0x40, 0, 0x84, 3, 0xe8, 0],
            },
        ],
        256_000,
    )
    .map_err(|e| format!("AAC selection: {e:?}"))?;
    if std::env::args().nth(2).as_deref() == Some("--mtu-changes") {
        return mtu_change_fixtures(std::path::Path::new(&directory), config);
    }
    if let Some(mode @ ("--fragments" | "--latm-v1-fragments")) = std::env::args().nth(2).as_deref()
    {
        return fragment_fixtures(
            std::path::Path::new(&directory),
            config,
            mode == "--latm-v1-fragments",
        );
    }
    for mtu in [220, 440, 672, 895] {
        let codec = FixedCodec::Aac { config, mtu };
        let mut encoder = FixedEncoder::new(codec)?;
        let mut rtp = RtpStream::new(0, 0, 1);
        let mut loas = Vec::new();
        let mut frames = 0_u32;
        let mut largest = 0;
        for block in 0..600 {
            let (mut left, mut right) = ([0.0; 1024], [0.0; 1024]);
            for i in 0..1024 {
                let t = (block * 1024 + i) as f64 / 48_000.0;
                left[i] = (t * 440.0 * std::f64::consts::TAU).sin() * 0.15;
                right[i] = (t * 997.0 * std::f64::consts::TAU).sin() * 0.15;
            }
            let mut element = Vec::new();
            encoder.append(&left, &right, &mut element)?;
            if element.is_empty() {
                continue;
            }
            let packet = rtp
                .fixed_packet(codec, &element, 1024, mtu)
                .map_err(|e| format!("USB AAC packet: {e:?}"))?;
            if packet.len() > usize::from(mtu)
                || packet[1] & 0x80 == 0
                || u32::from_be_bytes(packet[4..8].try_into().unwrap()) != frames * 1024
            {
                return Err("Incorrect USB AAC packet size, marker or clock".into());
            }
            largest = largest.max(packet.len());
            let element = &packet[12..];
            loas.extend_from_slice(&[0x56, 0xe0 | (element.len() >> 8) as u8, element.len() as u8]);
            loas.extend_from_slice(element);
            frames += 1;
        }
        if frames < 590 {
            return Err("AAC encoder failed to produce continuous output".into());
        }
        let path = std::path::Path::new(&directory).join(format!("usb-{mtu}.loas"));
        std::fs::write(&path, loas).map_err(|e| e.to_string())?;
        std::fs::write(path.with_extension("frames"), frames.to_string())
            .map_err(|e| e.to_string())?;
        println!("USB AAC MTU {mtu}: {frames} complete frames, largest packet {largest}");
    }
    Ok(())
}

fn mtu_change_fixtures(directory: &std::path::Path, config: AacConfig) -> Result<(), String> {
    let mut codec = FixedCodec::Aac { config, mtu: 440 };
    let mut encoder = FixedEncoder::new(codec)?;
    let mut rtp = RtpStream::new(65530, 0, 1);
    let mut total_frames = 0_u32;
    for (stage, mtu) in [440, 895, 1024, 440].into_iter().enumerate() {
        let changed = encoder.update_aac_mtu(&mut codec, mtu)?;
        if changed != (stage != 0) {
            return Err("AAC MTU change tracking failed".into());
        }
        let before = codec;
        if encoder.update_aac_mtu(&mut codec, 48).is_ok() || codec != before {
            return Err("A failed AAC budget change replaced the working configuration".into());
        }
        let mut loas = Vec::new();
        let (mut count, mut bytes, mut largest) = (0_u32, 0_usize, 0_usize);
        for block in 0..300 {
            let (mut left, mut right) = ([0.0; 1024], [0.0; 1024]);
            for i in 0..1024 {
                let t = (stage * 300 * 1024 + block * 1024 + i) as f64 / 48000.0;
                left[i] = (t * 440.0 * std::f64::consts::TAU).sin() * 0.12
                    + (t * 6113.0 * std::f64::consts::TAU).sin() * 0.04;
                right[i] = (t * 997.0 * std::f64::consts::TAU).sin() * 0.12
                    + (t * 11953.0 * std::f64::consts::TAU).sin() * 0.04;
            }
            let mut element = Vec::new();
            encoder.append(&left, &right, &mut element)?;
            if element.is_empty() {
                return Err("AAC MTU update inserted an empty encoded frame".into());
            }
            let packet = rtp
                .fixed_packet(codec, &element, 1024, mtu)
                .map_err(|e| format!("AAC MTU update packet: {e:?}"))?;
            if packet.len() > usize::from(mtu)
                || packet[1] & 0x80 == 0
                || u32::from_be_bytes(packet[4..8].try_into().unwrap()) != total_frames * 1024
                || u16::from_be_bytes(packet[2..4].try_into().unwrap())
                    != 65530_u16.wrapping_add(total_frames as u16)
            {
                return Err("AAC MTU update broke packet size or RTP continuity".into());
            }
            loas.extend_from_slice(&[0x56, 0xe0 | (element.len() >> 8) as u8, element.len() as u8]);
            loas.extend_from_slice(&element);
            largest = largest.max(packet.len());
            bytes += element.len();
            count += 1;
            total_frames += 1;
        }
        let measured = bytes as f64 * 8.0 * 48000.0 / (f64::from(count) * 1024.0);
        if mtu >= 895 && measured < 250000.0 {
            return Err("Confirmed large-MTU AAC did not reach the 256 kbps tier".into());
        }
        let file = directory.join(format!("mtu-stage-{stage}-{mtu}.loas"));
        std::fs::write(&file, loas).map_err(|e| e.to_string())?;
        std::fs::write(file.with_extension("frames"), count.to_string())
            .map_err(|e| e.to_string())?;
        println!(
            "AAC_MTU_CHANGE stage={stage} confirmed_mtu={mtu} target_bps={} measured_bps={measured:.0} largest_packet={largest} frames={count}",
            encoder.actual_aac_bitrate().unwrap_or(0)
        );
    }
    Ok(())
}

fn fragment_fixtures(
    directory: &std::path::Path,
    config: AacConfig,
    latm: bool,
) -> Result<(), String> {
    for (bitrate, mtu) in [(154000, 220), (256000, 440)] {
        let create = if latm {
            audio_io::fdk_aac_encoder::FdkAacEncoder::new_latm
        } else {
            audio_io::fdk_aac_encoder::FdkAacEncoder::new
        };
        let mut encoder = create(bitrate, 895)?;
        let mut baseline = if bitrate == 154000 {
            Some(create(256000, 440)?)
        } else {
            None
        };
        let mut rtp = RtpStream::new(65535, 0, 1);
        let mut loas = Vec::new();
        let (mut frames, mut fragment_count, mut bytes) = (0_u32, 0_usize, 0_usize);
        for block in 0..600 {
            let (mut left, mut right) = ([0.0; 1024], [0.0; 1024]);
            for i in 0..1024 {
                let t = (block * 1024 + i) as f64 / 48_000.0;
                left[i] = (t * 440.0 * std::f64::consts::TAU).sin() * 0.12
                    + (t * 6113.0 * std::f64::consts::TAU).sin() * 0.04;
                right[i] = (t * 997.0 * std::f64::consts::TAU).sin() * 0.12
                    + (t * 11953.0 * std::f64::consts::TAU).sin() * 0.04;
            }
            let encoded = encoder.encode(&left, &right)?;
            if let Some(baseline) = &mut baseline {
                if encoded != baseline.encode(&left, &right)? {
                    return Err(
                        "Low-rate fragmentation comparison changed the working AAC encoder output"
                            .into(),
                    );
                }
            }
            for raw in encoded {
                let element = if latm {
                    raw
                } else {
                    config.latm(&raw).map_err(|e| format!("LATM: {e:?}"))?
                };
                if latm && element.first().is_none_or(|byte| byte & 0xe0 != 0x40) {
                    return Err("FDK did not emit in-band LATM version 1 configuration".into());
                }
                let packets = rtp
                    .aac_packets(&element, mtu)
                    .map_err(|e| format!("Fragment: {e:?}"))?;
                let mut assembled = Vec::new();
                for (i, packet) in packets.iter().enumerate() {
                    if packet.len() > usize::from(mtu)
                        || u32::from_be_bytes(packet[4..8].try_into().unwrap()) != frames * 1024
                        || (packet[1] & 0x80 != 0) != (i + 1 == packets.len())
                        || u16::from_be_bytes(packet[2..4].try_into().unwrap())
                            != (65535_u16).wrapping_add(fragment_count as u16)
                    {
                        return Err(
                            "Fragment size, marker, sequence or audio clock mismatch".into()
                        );
                    }
                    assembled.extend_from_slice(&packet[12..]);
                    fragment_count += 1;
                }
                if assembled != element {
                    return Err("Fragment reassembly changed encoded audio".into());
                }
                bytes += assembled.len();
                loas.extend_from_slice(&[
                    0x56,
                    0xe0 | (assembled.len() >> 8) as u8,
                    assembled.len() as u8,
                ]);
                loas.extend_from_slice(&assembled);
                frames += 1;
            }
        }
        if frames < 590 || fragment_count <= frames as usize {
            return Err("Fixture did not exercise continuous fragmented AAC".into());
        }
        let measured = bytes as f64 * 8.0 * 48000.0 / (f64::from(frames) * 1024.0);
        if (measured - f64::from(bitrate)).abs() > f64::from(bitrate) * 0.08 {
            return Err("AAC fixture missed its target bitrate".into());
        }
        let file = directory.join(format!("fragments-{bitrate}-{mtu}.loas"));
        std::fs::write(&file, loas).map_err(|e| e.to_string())?;
        std::fs::write(file.with_extension("frames"), frames.to_string())
            .map_err(|e| e.to_string())?;
        println!(
            "AAC_FRAGMENT_CHECK target_bps={bitrate} measured_bps={measured:.0} packet_mtu={mtu} frames={frames} fragments={fragment_count}"
        );
    }
    Ok(())
}

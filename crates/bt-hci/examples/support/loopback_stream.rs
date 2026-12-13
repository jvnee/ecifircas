use std::collections::VecDeque;
use std::io::Read;
use std::sync::atomic::{AtomicU32, Ordering};
use std::sync::mpsc::{Receiver, RecvTimeoutError, SyncSender, TrySendError};
use std::time::{Duration, Instant};

use audio_io::{PcmDepth, loopback::Loopback};
use bt_avdtp::a2dp::{FixedCodec, SbcOptions};
use ldac_core::{
    Rate,
    encode::{Quality, Stereo},
};
use windows_sys::Win32::Foundation::HANDLE;
use windows_sys::Win32::System::Threading::{
    AvRevertMmThreadCharacteristics, AvSetMmThreadCharacteristicsW,
};

const CAPTURE_POLL: Duration = Duration::from_millis(2);

#[derive(Default)]
struct SignalLevel {
    samples: u64,
    squares: f64,
    peak: f64,
}
impl SignalLevel {
    fn add(&mut self, frame: [f64; 2]) {
        for value in frame {
            if value.is_finite() {
                self.samples += 1;
                self.squares += value * value;
                self.peak = self.peak.max(value.abs());
            }
        }
    }
    fn rms(&self) -> f64 {
        (self.squares / self.samples.max(1) as f64).sqrt()
    }
}

fn enqueue_batch(
    sender: &SyncSender<Batch>,
    mut batch: Batch,
    mut wait: impl FnMut() -> Result<(), String>,
) -> Result<bool, String> {
    loop {
        match sender.try_send(batch) {
            Ok(()) => return Ok(true),
            Err(TrySendError::Full(pending)) => {
                batch = pending;
                wait()?;
            }
            Err(TrySendError::Disconnected(_)) => return Ok(false),
        }
    }
}

#[path = "sbc_encoder.rs"]
mod sbc_encoder;

pub(super) fn sample_offset(samples: u64, rate: u32) -> Duration {
    Duration::from_secs_f64(samples as f64 / f64::from(rate))
}

fn packet_frames(
    payload: usize,
    codec: Option<FixedCodec>,
    rate: u32,
    hop: usize,
    latency: u8,
) -> usize {
    let bytes = match codec {
        Some(codec) => codec.frame_bytes(),
        None => {
            // Keep LDAC packet duration unchanged across live quality tiers.
            let Some(tier) = [Quality::Kbps990, Quality::Kbps660, Quality::Kbps330]
                .into_iter()
                .find(|tier| tier.frame_bytes() <= payload)
            else {
                return 0;
            };
            tier.frame_bytes()
        }
    };
    let budget = if matches!(codec, Some(FixedCodec::Opus(_) | FixedCodec::Aac { .. })) {
        1
    } else {
        (rate as usize * [20, 12, 8][usize::from(latency.min(2))] / 1000 / hop).clamp(1, 15)
    };
    (payload / bytes).min(budget)
}

pub(super) struct Batch {
    pub rate: u32,
    pub latency: u8,
    pub first_sample: u64,
    pub codec: Option<FixedCodec>,
    pub bytes: Vec<u8>,
    pub samples: u64,
    pub quality: Quality,
    pub depth: Option<PcmDepth>,
    pub adaptive: bool,
    pub encoder_kbps: Option<usize>,
}

impl Batch {
    pub fn target_kbps(&self) -> usize {
        self.encoder_kbps.unwrap_or_else(|| {
            self.codec
                .map_or(self.quality.frame_bytes() * 3, FixedCodec::bitrate_kbps)
        })
    }
}

pub(super) struct EncodedQueue {
    ready: VecDeque<Batch>,
    receiver: Receiver<Batch>,
    stalled_since: Option<Instant>,
}

impl EncodedQueue {
    pub(super) fn prime(receiver: Receiver<Batch>) -> Result<Self, String> {
        let mut ready = VecDeque::new();
        let mut samples = 0;
        loop {
            let batch = receiver
                .recv_timeout(Duration::from_secs(2))
                .map_err(|error| format!("Prime live audio buffer: {error}"))?;
            samples += batch.samples;
            let target = u64::from(batch.rate)
                * u64::from([120_u32, 72, 32][usize::from(batch.latency.min(2))])
                / 1000;
            ready.push_back(batch);
            if samples >= target {
                break;
            }
        }
        Ok(Self {
            ready,
            receiver,
            stalled_since: None,
        })
    }

    pub(super) fn next(&mut self) -> Result<Option<Batch>, String> {
        let received = match self.ready.pop_front() {
            Some(packet) => Ok(packet),
            None => self.receiver.recv_timeout(Duration::from_millis(10)),
        };
        match received {
            Ok(packet) => {
                self.stalled_since = None;
                Ok(Some(packet))
            }
            Err(RecvTimeoutError::Timeout) => {
                let since = self.stalled_since.get_or_insert_with(Instant::now);
                if since.elapsed() >= Duration::from_secs(2) {
                    return Err("Windows audio capture stalled for two seconds".into());
                }
                // Let the transport service Bluetooth events and stop requests
                // while a temporarily delayed producer catches up.
                Ok(None)
            }
            Err(RecvTimeoutError::Disconnected) => Err("Windows audio producer stopped".into()),
        }
    }
}

pub(super) fn produce(
    (mut quality, mut fixed): (Quality, Option<FixedCodec>),
    payload_limit: usize,
    bitrate_file: Option<&std::path::Path>,
    radio_limit: &AtomicU32,
    media_mtu: &AtomicU32,
    format: (u32, bool),
    sender: SyncSender<Batch>,
) -> Result<(), String> {
    let _priority = AudioPriority::enter();
    // Keep SBC within a 2-DH5-sized L2CAP transfer, matching native playback.
    let payload_limit = if matches!(fixed, Some(FixedCodec::Sbc(_))) {
        payload_limit.min(662)
    } else {
        payload_limit
    };
    let (requested_rate, use_sony) = format;
    let rate = if fixed.is_none() {
        {
            Rate::from_hertz(requested_rate).ok_or("Unsupported USB LDAC rate")?;
            requested_rate
        }
    } else if let Some(FixedCodec::LhdcV5(config)) = fixed {
        config.rate()
    } else {
        48_000
    };
    let latency = bitrate_file.and_then(read_latency).unwrap_or(0);
    let mut capture = Loopback::start_converted(None, rate)?;
    let source_format = capture.source_format();
    println!(
        "ECIFIRCAS_CAPTURE_FORMAT source_rate={} source_bits={} source_channels={} target_rate={rate} encoder={}",
        source_format.0,
        source_format.1,
        source_format.2,
        fixed.map_or(
            if use_sony { "sony" } else { "serenecore" },
            FixedCodec::name
        )
    );
    if bitrate_file.is_some() {
        println!("ECIFIRCAS_PCM {:?}", capture.pcm_format());
    }
    let mut encoder = Stereo::new(Rate::from_hertz(rate).unwrap_or(Rate::Hz48000), quality);
    let mut sony = if fixed.is_none() && use_sony {
        Some(audio_io::sony_ldac_encoder::SonyLdacEncoder::new(rate)?)
    } else {
        None
    };
    let mut fixed_encoder = fixed.map(sbc_encoder::FixedEncoder::new).transpose()?;
    let hop = fixed.map_or(
        usize::from(
            Rate::from_hertz(rate)
                .unwrap_or(Rate::Hz48000)
                .samples_per_channel(),
        ),
        FixedCodec::samples_per_frame,
    );
    let mut ceiling = quality;
    let mut depth = fixed.map(|codec| match codec {
        FixedCodec::Aptx { hd: true } => PcmDepth::Bits24,
        FixedCodec::LhdcV5(config) if config.bits() == 24 => PcmDepth::Bits24,
        _ => PcmDepth::Bits16,
    });
    let mut adaptive = false;
    let mut samples = VecDeque::new();
    let mut origin = Instant::now() + Duration::from_millis([40, 25, 15][usize::from(latency)]);
    let mut encoded_samples = 0;
    let mut next_setting = Instant::now();
    let mut queue_waits = 0_u64;
    let mut missing_samples = 0_u64;
    let mut discarded_samples = 0_u64;
    let mut max_capture = Duration::ZERO;
    let mut max_encode = Duration::ZERO;
    let mut equalizer =
        audio_io::equalizer::Processor::new(rate).ok_or("Unsupported USB EQ sample rate")?;
    let mut eq_revision = 0;
    let mut next_eq = Instant::now();
    let mut next_diagnostics = Instant::now() + Duration::from_secs(3);
    let mut source_level = SignalLevel::default();
    let mut processed_level = SignalLevel::default();
    loop {
        let now = Instant::now();
        if now >= next_eq {
            next_eq = now + Duration::from_millis(250);
            if let Some((revision, preset)) = bitrate_file.and_then(read_equalizer) {
                if revision != eq_revision && equalizer.request(preset) {
                    eq_revision = revision;
                    println!("ECIFIRCAS_EQ_APPLIED {revision:016x}");
                }
            }
        }
        if let (Some(codec @ FixedCodec::Aac { .. }), Some(encoder)) =
            (&mut fixed, &mut fixed_encoder)
        {
            let mtu = u16::try_from(media_mtu.load(Ordering::Relaxed))
                .map_err(|_| "Invalid confirmed media MTU")?;
            if encoder.update_aac_mtu(codec, mtu)? {
                println!(
                    "ECIFIRCAS_AAC_BUDGET mtu={mtu} encoder_bps={}",
                    encoder.actual_aac_bitrate().unwrap_or(0)
                );
            }
        }
        let offset = sample_offset(encoded_samples, rate);
        let delay = now.saturating_duration_since(origin + offset);
        // Catch up after ordinary scheduler stalls instead of permanently
        // delaying the producer and draining the listener's buffered audio.
        if delay >= Duration::from_millis(500) {
            origin += delay;
        }
        // Capture cadence must not depend on codec packet duration. Low SBC
        // bitpools can put 40 ms in one packet, longer than an engine period.
        while Instant::now() < origin + offset {
            let measure = Instant::now();
            capture.drain(&mut samples)?;
            max_capture = max_capture.max(measure.elapsed());
            capture.wait_for_data((origin + offset).saturating_duration_since(Instant::now()))?;
        }
        if now >= next_setting {
            if let Some(FixedCodec::Sbc(config)) = fixed {
                next_setting = now + Duration::from_millis(100);
                if let Some(options) = bitrate_file.and_then(read_sbc_options) {
                    let next = config.with_bitpool(options.bitpool);
                    if next.frame_bytes() <= payload_limit {
                        fixed = Some(FixedCodec::Sbc(next));
                        if let Some(encoder) = &mut fixed_encoder {
                            encoder.set_sbc_config(next);
                        }
                    }
                }
            }
        }
        if fixed.is_none() && now >= next_setting {
            next_setting = now + Duration::from_millis(250);
            if let Some(value) = bitrate_file.and_then(read_settings) {
                let mut fields = value.split_whitespace();
                if let Some(requested) = fields
                    .next()
                    .and_then(|value| value.parse().ok())
                    .and_then(Quality::from_kbps)
                    .filter(|requested| requested.frame_bytes() <= payload_limit)
                {
                    ceiling = requested;
                }
                if let Some(requested) = fields
                    .next()
                    .and_then(|value| value.parse().ok())
                    .and_then(PcmDepth::from_bits)
                {
                    depth = Some(requested);
                }
                if let Some(mode) = fields.next() {
                    adaptive = mode == "auto";
                }
            }
        }
        let requested = if adaptive {
            let limit = radio_limit.load(Ordering::Relaxed);
            Quality::from_kbps(limit.min(ceiling.frame_bytes() as u32 * 3)).unwrap_or(ceiling)
        } else {
            ceiling
        };
        if requested != quality {
            quality = requested;
            encoder.set_quality(quality);
        }
        let frame_bytes = fixed.map_or_else(|| quality.frame_bytes(), FixedCodec::frame_bytes);
        let current_payload = match fixed {
            Some(FixedCodec::Aac { mtu, .. }) => usize::from(mtu).saturating_sub(12),
            _ => payload_limit,
        };
        let frames_per_packet = packet_frames(current_payload, fixed, rate, hop, latency);
        if frames_per_packet == 0 {
            return Err("Media MTU cannot fit one encoded frame".into());
        }
        let measure = Instant::now();
        capture.drain(&mut samples)?;
        let retained_ms = [500_usize, 300, 180][usize::from(latency)];
        let excess = samples
            .len()
            .saturating_sub(rate as usize * retained_ms / 1000);
        discarded_samples += excess as u64;
        samples.drain(..excess);
        max_capture = max_capture.max(measure.elapsed());

        let measure = Instant::now();
        let mut encoded = Vec::with_capacity(frames_per_packet * frame_bytes);
        for _ in 0..frames_per_packet {
            equalizer.advance_pending();
            let mut left = [0.0; 1024];
            let mut right = [0.0; 1024];
            for (l, r) in left[..hop].iter_mut().zip(&mut right[..hop]) {
                let frame = samples.pop_front().unwrap_or_else(|| {
                    missing_samples += 1;
                    [0.0; 2]
                });
                let filtered = equalizer.process(frame);
                source_level.add(frame);
                processed_level.add(filtered);
                [*l, *r] = match depth {
                    Some(depth) => filtered.map(|sample| depth.quantize(sample)),
                    None => filtered,
                };
            }
            if let Some(encoder) = &mut fixed_encoder {
                encoder.append(&left[..hop], &right[..hop], &mut encoded)?;
            } else if let Some(sony) = &mut sony {
                encoded.extend(sony.encode(&left[..hop], &right[..hop], quality.frame_bytes())?);
            } else {
                encoded.extend(
                    encoder
                        .encode(&left[..hop], &right[..hop])
                        .map_err(|error| format!("Encode Windows audio: {error:?}"))?,
                );
            }
        }
        max_encode = max_encode.max(measure.elapsed());
        let batch_samples = (frames_per_packet * hop) as u64;
        // AAC has encoder priming delay. Advance capture time without sending
        // empty media packets or counting them toward the receiver prebuffer.
        if encoded.is_empty() {
            encoded_samples += batch_samples;
            continue;
        }
        let batch = Batch {
            encoder_kbps: fixed_encoder
                .as_ref()
                .and_then(sbc_encoder::FixedEncoder::actual_aac_bitrate)
                .map(|bps| bps as usize / 1000),
            rate,
            latency,
            first_sample: encoded_samples,
            codec: fixed,
            bytes: encoded,
            samples: batch_samples,
            quality,
            depth,
            adaptive,
        };
        if !enqueue_batch(&sender, batch, || {
            queue_waits += 1;
            let measure = Instant::now();
            capture.drain(&mut samples)?;
            max_capture = max_capture.max(measure.elapsed());
            // Keep servicing WASAPI while the bounded encoded queue is full.
            // Never advance RTP by discarding an already encoded batch.
            let excess = samples
                .len()
                .saturating_sub(rate as usize * retained_ms / 1000);
            discarded_samples += excess as u64;
            samples.drain(..excess);
            std::thread::sleep(CAPTURE_POLL);
            Ok(())
        })? {
            break;
        }
        encoded_samples += batch_samples;
        if Instant::now() >= next_diagnostics {
            next_diagnostics = Instant::now() + Duration::from_secs(3);
            println!(
                "ECIFIRCAS_PRODUCER samples={encoded_samples} queue_waits={queue_waits} missing_pcm={missing_samples} discarded_pcm={discarded_samples} capture_max_ms={:.1} encode_max_ms={:.1}",
                max_capture.as_secs_f64() * 1000.0,
                max_encode.as_secs_f64() * 1000.0
            );
            let (captured, discontinuities) = capture.capture_counts();
            println!(
                "ECIFIRCAS_SIGNAL source_peak={:.6} source_rms={:.6} processed_peak={:.6} processed_rms={:.6} captured_frames={captured} discontinuities={discontinuities}",
                source_level.peak,
                source_level.rms(),
                processed_level.peak,
                processed_level.rms()
            );
            source_level = SignalLevel::default();
            processed_level = SignalLevel::default();
        }
    }
    println!(
        "Capture used a bounded queue. Queue waits: {queue_waits}. Missing PCM frames: {missing_samples}. Longest capture and encode steps: {:.1} and {:.1} ms.",
        max_capture.as_secs_f64() * 1000.0,
        max_encode.as_secs_f64() * 1000.0
    );
    let (captured, discontinuities) = capture.capture_counts();
    println!(
        "ECIFIRCAS_CAPTURE frames={captured} discontinuities={discontinuities} discarded={discarded_samples}"
    );
    Ok(())
}

fn read_equalizer(control: &std::path::Path) -> Option<(u64, audio_io::equalizer::Preset)> {
    let path = control.with_file_name("equalizer");
    let mut file = std::fs::File::open(path).ok()?;
    if !file.metadata().ok()?.is_file() {
        return None;
    }
    let mut bytes = [0; audio_io::equalizer::PACKET_LEN + 1];
    let mut read = 0;
    while read < bytes.len() {
        let n = file.read(&mut bytes[read..]).ok()?;
        if n == 0 {
            break;
        }
        read += n;
    }
    let (key, preset) = audio_io::equalizer::Preset::request(&bytes[..read])?;
    Some((key, preset?))
}

pub(super) fn read_sbc_options(path: &std::path::Path) -> Option<SbcOptions> {
    SbcOptions::from_control(&read_settings(path)?)
}

fn read_settings(path: &std::path::Path) -> Option<String> {
    let file = std::fs::File::open(path).ok()?;
    if !file.metadata().ok()?.is_file() {
        return None;
    }
    let mut value = String::new();
    file.take(65).read_to_string(&mut value).ok()?;
    (value.len() <= 64).then_some(value)
}
pub(super) fn read_depth(path: &std::path::Path) -> Option<u8> {
    read_settings(path)?
        .split_whitespace()
        .nth(1)?
        .parse()
        .ok()
        .filter(|bits| [16, 24, 32].contains(bits))
}

pub(super) fn read_format(path: &std::path::Path) -> Option<(u32, bool)> {
    let value = read_settings(path)?;
    let fields: Vec<_> = value.split_whitespace().collect();
    let at = fields.iter().position(|field| *field == "format")?;
    if at + 3 != fields.len() && at + 5 != fields.len() {
        return None;
    }
    let rate = fields[at + 1].parse().ok()?;
    if ![44100, 48000, 88200, 96000, 192000].contains(&rate) {
        return None;
    }
    let sony = match fields[at + 2] {
        "sony" => true,
        "serenecore" | "lhdc" => false,
        _ => return None,
    };
    if (rate == 192000 && fields[at + 2] != "lhdc") || (rate == 88200 && fields[at + 2] == "lhdc") {
        return None;
    }
    if at + 5 == fields.len()
        && (fields[at + 3] != "buffer"
            || !matches!(fields[at + 4], "stable" | "balanced" | "responsive"))
    {
        return None;
    }
    Some((rate, sony))
}

fn read_latency(path: &std::path::Path) -> Option<u8> {
    let value = read_settings(path)?;
    let fields: Vec<_> = value.split_whitespace().collect();
    let at = fields.iter().position(|field| *field == "buffer")?;
    if at + 2 != fields.len() {
        return None;
    }
    match fields[at + 1] {
        "stable" => Some(0),
        "balanced" => Some(1),
        "responsive" => Some(2),
        _ => None,
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn a_temporary_capture_stall_does_not_end_the_stream() {
        let (sender, receiver) = std::sync::mpsc::sync_channel(1);
        let producer = std::thread::spawn(move || {
            std::thread::sleep(Duration::from_millis(350));
            let _ = sender.send(batch(256));
        });
        let mut queue = EncodedQueue {
            ready: VecDeque::new(),
            receiver,
            stalled_since: None,
        };
        let mut polls = 0;
        let result = loop {
            match queue.next() {
                Ok(None) => polls += 1,
                result => break result,
            }
        };
        producer.join().unwrap();
        assert_eq!(result.unwrap().unwrap().first_sample, 256);
        assert!(
            polls > 0,
            "transport must remain responsive during the stall"
        );
        assert!(queue.stalled_since.is_none());
        assert!(matches!(queue.next(), Err(error) if error.contains("producer stopped")));
    }
    #[test]
    fn a_permanently_stalled_producer_has_a_bounded_recovery_deadline() {
        let (_sender, receiver) = std::sync::mpsc::sync_channel(1);
        let mut queue = EncodedQueue {
            ready: VecDeque::new(),
            receiver,
            stalled_since: Some(Instant::now() - Duration::from_secs(2)),
        };
        assert!(matches!(queue.next(), Err(error) if error.contains("two seconds")));
    }
    #[test]
    fn level_diagnostics_distinguish_silence_and_preserve_known_signal_energy() {
        let mut level = SignalLevel::default();
        assert_eq!(level.rms(), 0.0);
        level.add([0.5, -0.5]);
        assert_eq!(level.peak, 0.5);
        assert_eq!(level.rms(), 0.5);
        level.add([0.0, 0.0]);
        assert!((level.rms() - (0.125_f64).sqrt()).abs() < 1e-12);
        level.add([f64::NAN, f64::INFINITY]);
        assert_eq!(level.samples, 4);
        let mut quiet = SignalLevel::default();
        quiet.add([0.0, 0.0]);
        assert_eq!(quiet.peak, 0.0);
        assert_eq!(quiet.rms(), 0.0);
    }
    fn batch(first_sample: u64) -> Batch {
        Batch {
            rate: 48000,
            latency: 0,
            first_sample,
            codec: None,
            bytes: vec![7; 660],
            samples: 256,
            quality: Quality::Kbps990,
            depth: None,
            adaptive: false,
            encoder_kbps: None,
        }
    }
    #[test]
    fn actual_encoder_target_is_distinct_from_the_receiver_ceiling() {
        let mut value = batch(0);
        assert_eq!(value.target_kbps(), 990);
        value.encoder_kbps = Some(154);
        assert_eq!(value.target_kbps(), 154);
    }
    #[test]
    fn a_full_encoded_queue_preserves_audio_and_rtp_continuity() {
        let (sender, receiver) = std::sync::mpsc::sync_channel(1);
        assert!(enqueue_batch(&sender, batch(0), || panic!("empty queue")).unwrap());
        let mut waits = 0;
        assert!(
            enqueue_batch(&sender, batch(256), || {
                waits += 1;
                assert_eq!(receiver.try_recv().unwrap().first_sample, 0);
                Ok(())
            })
            .unwrap()
        );
        assert_eq!(waits, 1);
        let next = receiver.try_recv().unwrap();
        assert_eq!(next.first_sample, 256);
        assert_eq!(next.bytes, vec![7; 660]);
        drop(receiver);
        assert!(!enqueue_batch(&sender, batch(512), || panic!("closed queue")).unwrap());
    }
    #[test]
    fn priming_budgets_cover_each_rate_without_reordering_samples() {
        for rate in [44100_u32, 48000, 88200, 96000, 192000] {
            for (latency, milliseconds) in [(0, 120_u64), (1, 72), (2, 32)] {
                let (sender, receiver) = std::sync::mpsc::sync_channel(64);
                let hop = u64::from(rate / 250);
                for i in 0..64 {
                    let mut packet = batch(i * hop);
                    packet.rate = rate;
                    packet.latency = latency;
                    packet.samples = hop;
                    sender.send(packet).unwrap();
                }
                let mut queue = EncodedQueue::prime(receiver).unwrap();
                let primed: u64 = queue.ready.iter().map(|packet| packet.samples).sum();
                let target = u64::from(rate) * milliseconds / 1000;
                assert!(primed >= target && primed < target + hop);
                for i in 0..64 {
                    assert_eq!(queue.next().unwrap().unwrap().first_sample, i * hop);
                }
            }
        }
    }
    #[test]
    fn ldac_packet_duration_is_valid_for_every_admitted_quality_tier() {
        for rate in [44100, 48000, 88200, 96000] {
            let hop = usize::from(Rate::from_hertz(rate).unwrap().samples_per_channel());
            for payload in [110, 220, 330, 662, 1000] {
                for latency in 0..3 {
                    let count = packet_frames(payload, None, rate, hop, latency);
                    assert!(count > 0);
                    for tier in [Quality::Kbps990, Quality::Kbps660, Quality::Kbps330] {
                        if tier.frame_bytes() <= payload {
                            assert!(count * tier.frame_bytes() <= payload);
                        }
                    }
                }
            }
        }
        assert_eq!(packet_frames(1000, None, 48000, 128, 0), 3);
        assert_eq!(packet_frames(662, None, 48000, 128, 0), 2);
        assert_eq!(packet_frames(109, None, 48000, 128, 0), 0);
    }
    #[test]
    fn live_ldac_quality_changes_preserve_real_packet_duration_and_rtp_clock() {
        use bt_avdtp::a2dp::RtpStream;
        for rate in [Rate::Hz44100, Rate::Hz48000, Rate::Hz88200, Rate::Hz96000] {
            let hop = usize::from(rate.samples_per_channel());
            let count = packet_frames(662, None, rate.hertz(), hop, 0);
            let mut encoder = Stereo::new(rate, Quality::Kbps990);
            let mut rtp = RtpStream::new(0, 0, 1);
            let mut samples = 0_u32;
            for (sequence, quality) in [
                Quality::Kbps990,
                Quality::Kbps660,
                Quality::Kbps330,
                Quality::Kbps660,
                Quality::Kbps990,
            ]
            .into_iter()
            .enumerate()
            {
                encoder.set_quality(quality);
                let mut frames = Vec::new();
                for _ in 0..count {
                    let left = vec![0.02; hop];
                    let right = vec![-0.02; hop];
                    frames.extend(encoder.encode(&left, &right).unwrap());
                }
                let packet = rtp
                    .ldac_transport_packet(&frames, rate, ldac_core::Channels::Stereo, 675)
                    .unwrap();
                assert_eq!(
                    u16::from_be_bytes(packet[2..4].try_into().unwrap()),
                    sequence as u16
                );
                assert_eq!(
                    u32::from_be_bytes(packet[4..8].try_into().unwrap()),
                    samples
                );
                assert_eq!(usize::from(packet[12] & 0x0f), count);
                assert_eq!(packet.len(), 13 + count * quality.frame_bytes());
                samples += (count * hop) as u32;
            }
        }
    }
    #[test]
    fn format_and_equalizer_controls_are_bounded_and_validated() {
        let directory =
            std::env::temp_dir().join(format!("ecifircas-usb-controls-{}", std::process::id()));
        std::fs::create_dir_all(&directory).unwrap();
        let control = directory.join("bitrate");
        for rate in [44100, 48000, 88200, 96000] {
            std::fs::write(&control, format!("990 24 manual format {rate} sony")).unwrap();
            assert_eq!(read_format(&control), Some((rate, true)));
            assert_eq!(sample_offset(u64::from(rate), rate), Duration::from_secs(1));
        }
        for rate in [44100, 48000, 96000, 192000] {
            std::fs::write(
                &control,
                format!("990 16 manual format {rate} lhdc buffer stable"),
            )
            .unwrap();
            assert_eq!(read_format(&control), Some((rate, false)));
            assert_eq!(read_depth(&control), Some(16));
        }
        for invalid in [
            "990 24 manual format 192000 sony",
            "990 24 manual format 48000 unknown",
            "990 24 manual format 48000 sony extra",
        ] {
            std::fs::write(&control, invalid).unwrap();
            assert_eq!(read_format(&control), None);
        }
        for (label, latency) in [("stable", 0), ("balanced", 1), ("responsive", 2)] {
            std::fs::write(
                &control,
                format!("990 24 manual format 96000 sony buffer {label}"),
            )
            .unwrap();
            assert_eq!(read_format(&control), Some((96000, true)));
            assert_eq!(read_latency(&control), Some(latency));
        }
        let mut bytes = audio_io::equalizer::Preset::default().packet(7, 0);
        bytes[..4].copy_from_slice(b"SEQ1");
        bytes[5] = 1;
        let eq = control.with_file_name("equalizer");
        std::fs::write(&eq, bytes).unwrap();
        assert_eq!(read_equalizer(&control).unwrap().0, 7);
        let mut oversized = bytes.to_vec();
        oversized.push(0);
        std::fs::write(&eq, oversized).unwrap();
        assert!(read_equalizer(&control).is_none());
        bytes[16..24].copy_from_slice(&f64::NAN.to_le_bytes());
        std::fs::write(&eq, bytes).unwrap();
        assert!(read_equalizer(&control).is_none());
        std::fs::remove_file(&eq).unwrap();
        std::fs::remove_file(&control).unwrap();
        std::fs::remove_dir(directory).unwrap();
    }
}

#[link(name = "winmm")]
unsafe extern "system" {
    fn timeBeginPeriod(period: u32) -> u32;
    fn timeEndPeriod(period: u32) -> u32;
}

pub(super) struct AudioPriority {
    task: HANDLE,
    fine_timer: bool,
}

impl AudioPriority {
    pub(super) fn enter() -> Self {
        let mut task_index = 0;
        // MMCSS changes only the calling thread. Its task handle is kept until Drop.
        let handle =
            unsafe { AvSetMmThreadCharacteristicsW(windows_sys::w!("Pro Audio"), &mut task_index) };
        if handle.is_null() {
            eprintln!(
                "Could not register multimedia thread priority: {}",
                std::io::Error::last_os_error()
            );
        }
        // Scope the finer scheduling request to active audio, including failure paths.
        let fine_timer = unsafe { timeBeginPeriod(1) } == 0;
        Self {
            task: handle,
            fine_timer,
        }
    }
}

impl Drop for AudioPriority {
    fn drop(&mut self) {
        if self.fine_timer {
            unsafe { timeEndPeriod(1) };
        }
        if !self.task.is_null() {
            // This is the same thread and the task handle returned by MMCSS.
            unsafe { AvRevertMmThreadCharacteristics(self.task) };
        }
    }
}

//! Fixed-capacity stereo parametric EQ. Processing performs no allocation or I/O.
use std::sync::{
    Mutex,
    atomic::{AtomicU64, Ordering},
};

pub const MAX_BANDS: usize = 20;
pub const PACKET_LEN: usize = 32 + MAX_BANDS * 32;
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Band {
    pub kind: u8,
    pub enabled: bool,
    pub hz: f64,
    pub gain: f64,
    pub q: f64,
}
impl Default for Band {
    fn default() -> Self {
        Self {
            kind: 0,
            enabled: false,
            hz: 1000.0,
            gain: 0.0,
            q: 1.0,
        }
    }
}
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Preset {
    pub enabled: bool,
    pub preamp: f64,
    pub count: usize,
    pub bands: [Band; MAX_BANDS],
}
impl Default for Preset {
    fn default() -> Self {
        Self {
            enabled: false,
            preamp: 0.0,
            count: 0,
            bands: [Band::default(); MAX_BANDS],
        }
    }
}
impl Preset {
    pub fn valid(&self) -> bool {
        self.count <= MAX_BANDS
            && self.preamp.is_finite()
            && (-30.0..=0.0).contains(&self.preamp)
            && self.bands[..self.count.min(MAX_BANDS)].iter().all(|b| {
                b.kind <= 4
                    && b.hz.is_finite()
                    && (20.0..=20000.0).contains(&b.hz)
                    && b.gain.is_finite()
                    && (-18.0..=18.0).contains(&b.gain)
                    && b.q.is_finite()
                    && (0.1..=20.0).contains(&b.q)
            })
    }
    pub fn packet(&self, key: u64, status: u8) -> [u8; PACKET_LEN] {
        let mut out = [0; PACKET_LEN];
        out[..4].copy_from_slice(b"SER1");
        out[4] = 1;
        out[5] = status;
        out[6] = u8::from(self.enabled);
        out[7] = self.count.min(MAX_BANDS) as u8;
        out[8..16].copy_from_slice(&key.to_le_bytes());
        out[16..24].copy_from_slice(&self.preamp.to_le_bytes());
        for (i, b) in self.bands[..self.count.min(MAX_BANDS)].iter().enumerate() {
            let o = 32 + i * 32;
            out[o] = b.kind;
            out[o + 1] = u8::from(b.enabled);
            out[o + 8..o + 16].copy_from_slice(&b.hz.to_le_bytes());
            out[o + 16..o + 24].copy_from_slice(&b.gain.to_le_bytes());
            out[o + 24..o + 32].copy_from_slice(&b.q.to_le_bytes());
        }
        out
    }
    pub fn request(bytes: &[u8]) -> Option<(u64, Option<Self>)> {
        if bytes.len() != PACKET_LEN
            || &bytes[..4] != b"SEQ1"
            || bytes[4] != 1
            || bytes[5] > 1
            || bytes[24..32] != [0; 8]
        {
            return None;
        }
        let key = u64::from_le_bytes(bytes[8..16].try_into().ok()?);
        if key == 0 {
            return None;
        }
        if bytes[5] == 0 {
            return (bytes[6..8] == [0; 2]
                && bytes[16..24] == [0; 8]
                && bytes[32..].iter().all(|&v| v == 0))
            .then_some((key, None));
        }
        if bytes[6] > 1 || usize::from(bytes[7]) > MAX_BANDS {
            return None;
        }
        let mut preset = Self {
            enabled: bytes[6] != 0,
            count: usize::from(bytes[7]),
            preamp: f64::from_le_bytes(bytes[16..24].try_into().ok()?),
            ..Self::default()
        };
        for i in 0..MAX_BANDS {
            let o = 32 + i * 32;
            if i >= preset.count {
                if bytes[o..o + 32].iter().any(|&v| v != 0) {
                    return None;
                }
                continue;
            }
            if bytes[o + 1] > 1 || bytes[o + 2..o + 8] != [0; 6] {
                return None;
            }
            preset.bands[i] = Band {
                kind: bytes[o],
                enabled: bytes[o + 1] != 0,
                hz: f64::from_le_bytes(bytes[o + 8..o + 16].try_into().ok()?),
                gain: f64::from_le_bytes(bytes[o + 16..o + 24].try_into().ok()?),
                q: f64::from_le_bytes(bytes[o + 24..o + 32].try_into().ok()?),
            };
        }
        preset.valid().then_some((key, Some(preset)))
    }
}

const WORDS: usize = 3 + MAX_BANDS * 4;
/// Writers serialize outside the audio thread. Readers take at most two bounded
/// snapshots and retain their previous preset if a writer is in progress.
pub struct Shared {
    write: Mutex<()>,
    revision: AtomicU64,
    words: [AtomicU64; WORDS],
}
impl Default for Shared {
    fn default() -> Self {
        Self {
            write: Mutex::new(()),
            revision: AtomicU64::new(0),
            words: std::array::from_fn(|_| AtomicU64::new(0)),
        }
    }
}
impl Shared {
    pub fn generation(&self) -> u64 {
        self.revision.load(Ordering::Acquire)
    }
    pub fn publish(&self, key: u64, preset: Preset) -> bool {
        if !preset.valid() {
            return false;
        }
        let _writer = self.write.lock().unwrap_or_else(|p| p.into_inner());
        let mut values = [0_u64; WORDS];
        values[0] = key;
        values[1] = u64::from(preset.enabled) | ((preset.count as u64) << 8);
        values[2] = preset.preamp.to_bits();
        for (i, b) in preset.bands[..preset.count].iter().enumerate() {
            let o = 3 + i * 4;
            values[o] = u64::from(b.kind) | (u64::from(b.enabled) << 8);
            values[o + 1] = b.hz.to_bits();
            values[o + 2] = b.gain.to_bits();
            values[o + 3] = b.q.to_bits();
        }
        self.revision.fetch_add(1, Ordering::SeqCst);
        for (word, value) in self.words.iter().zip(values) {
            word.store(value, Ordering::SeqCst);
        }
        self.revision.fetch_add(1, Ordering::SeqCst);
        true
    }
    pub fn snapshot(&self) -> Option<(u64, u64, Preset)> {
        for _ in 0..2 {
            let revision = self.revision.load(Ordering::SeqCst);
            if revision & 1 != 0 {
                continue;
            }
            let values = self
                .words
                .each_ref()
                .map(|word| word.load(Ordering::SeqCst));
            if revision != self.revision.load(Ordering::SeqCst) {
                continue;
            }
            let mut preset = Preset {
                enabled: values[1] & 1 != 0,
                count: ((values[1] >> 8) & 255) as usize,
                preamp: f64::from_bits(values[2]),
                ..Preset::default()
            };
            if preset.count > MAX_BANDS {
                return None;
            }
            for i in 0..preset.count {
                let o = 3 + i * 4;
                preset.bands[i] = Band {
                    kind: values[o] as u8,
                    enabled: values[o] & (1 << 8) != 0,
                    hz: f64::from_bits(values[o + 1]),
                    gain: f64::from_bits(values[o + 2]),
                    q: f64::from_bits(values[o + 3]),
                };
            }
            return preset.valid().then_some((revision, values[0], preset));
        }
        None
    }
}

#[derive(Clone, Copy, Default)]
struct Section {
    b: [f64; 3],
    a: [f64; 2],
    z: [[f64; 2]; 2],
}
impl Section {
    fn new(band: Band, rate: u32) -> Self {
        let w = std::f64::consts::TAU * band.hz / f64::from(rate);
        let c = w.cos();
        let alpha = w.sin() / (2.0 * band.q);
        let a = 10_f64.powf(band.gain / 40.0);
        let root = 2.0 * a.sqrt() * alpha;
        let (b, a0, a1, a2) = match band.kind {
            0 => (
                [1.0 + alpha * a, -2.0 * c, 1.0 - alpha * a],
                1.0 + alpha / a,
                -2.0 * c,
                1.0 - alpha / a,
            ),
            1 => (
                [
                    a * ((a + 1.0) - (a - 1.0) * c + root),
                    2.0 * a * ((a - 1.0) - (a + 1.0) * c),
                    a * ((a + 1.0) - (a - 1.0) * c - root),
                ],
                (a + 1.0) + (a - 1.0) * c + root,
                -2.0 * ((a - 1.0) + (a + 1.0) * c),
                (a + 1.0) + (a - 1.0) * c - root,
            ),
            2 => (
                [
                    a * ((a + 1.0) + (a - 1.0) * c + root),
                    -2.0 * a * ((a - 1.0) + (a + 1.0) * c),
                    a * ((a + 1.0) + (a - 1.0) * c - root),
                ],
                (a + 1.0) - (a - 1.0) * c + root,
                2.0 * ((a - 1.0) - (a + 1.0) * c),
                (a + 1.0) - (a - 1.0) * c - root,
            ),
            3 => (
                [(1.0 + c) / 2.0, -(1.0 + c), (1.0 + c) / 2.0],
                1.0 + alpha,
                -2.0 * c,
                1.0 - alpha,
            ),
            _ => (
                [(1.0 - c) / 2.0, 1.0 - c, (1.0 - c) / 2.0],
                1.0 + alpha,
                -2.0 * c,
                1.0 - alpha,
            ),
        };
        Self {
            b: b.map(|v| v / a0),
            a: [a1 / a0, a2 / a0],
            z: [[0.0; 2]; 2],
        }
    }
    fn process(&mut self, mut frame: [f64; 2]) -> [f64; 2] {
        for (ch, sample) in frame.iter_mut().enumerate() {
            let out = self.b[0] * *sample + self.z[ch][0];
            self.z[ch][0] = clean(self.b[1] * *sample - self.a[0] * out + self.z[ch][1]);
            self.z[ch][1] = clean(self.b[2] * *sample - self.a[1] * out);
            *sample = clean(out);
        }
        frame
    }
}
fn clean(value: f64) -> f64 {
    if !value.is_finite() || value.abs() < 1e-24 {
        0.0
    } else {
        value
    }
}
struct Bank {
    sections: [Section; MAX_BANDS],
    count: usize,
    gain: f64,
}
impl Default for Bank {
    fn default() -> Self {
        Self {
            sections: [Section::default(); MAX_BANDS],
            count: 0,
            gain: 1.0,
        }
    }
}
impl Bank {
    fn prepare(preset: Preset, rate: u32) -> Self {
        let mut bank = Self::default();
        if !preset.enabled {
            return bank;
        }
        bank.gain = 10_f64.powf(preset.preamp / 20.0);
        for band in preset.bands[..preset.count].iter().filter(|b| b.enabled) {
            bank.sections[bank.count] = Section::new(*band, rate);
            bank.count += 1;
        }
        bank
    }
    fn process(&mut self, frame: [f64; 2]) -> [f64; 2] {
        let mut frame = frame.map(|v| v * self.gain);
        for section in &mut self.sections[..self.count] {
            frame = section.process(frame);
        }
        frame
    }
}
pub struct Processor {
    banks: [Bank; 2],
    active: usize,
    remaining: u32,
    fade: u32,
    rate: u32,
    pending: Option<Preset>,
}
impl Processor {
    pub fn new(rate: u32) -> Option<Self> {
        [44100, 48000, 88200, 96000, 192000]
            .contains(&rate)
            .then(|| Self {
                banks: [Bank::default(), Bank::default()],
                active: 0,
                remaining: 0,
                fade: rate * 30 / 1000,
                rate,
                pending: None,
            })
    }
    pub fn request(&mut self, preset: Preset) -> bool {
        if !preset.valid() {
            return false;
        }
        if self.remaining != 0 {
            self.pending = Some(preset);
            return true;
        }
        self.pending = None;
        self.banks[1 - self.active] = Bank::prepare(preset, self.rate);
        self.remaining = self.fade;
        true
    }
    pub fn process(&mut self, input: [f64; 2]) -> [f64; 2] {
        let input = input.map(|v| {
            if v.is_finite() {
                v.clamp(-1.0, 1.0)
            } else {
                0.0
            }
        });
        let old = self.banks[self.active].process(input);
        let output = if self.remaining > 0 {
            let new = self.banks[1 - self.active].process(input);
            let mix = f64::from(self.fade - self.remaining + 1) / f64::from(self.fade);
            self.remaining -= 1;
            let out = std::array::from_fn(|i| old[i] + (new[i] - old[i]) * mix);
            if self.remaining == 0 {
                self.active = 1 - self.active;
            }
            out
        } else {
            old
        };
        output.map(|v| clean(v).clamp(-1.0, 1.0))
    }
    /// Called once per block, not inside process(). Coefficient preparation is
    /// fixed-capacity; the most recent edit wins after an in-flight crossfade.
    pub fn advance_pending(&mut self) {
        if self.remaining == 0 {
            if let Some(preset) = self.pending.take() {
                self.request(preset);
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    fn peak() -> Preset {
        let mut p = Preset {
            enabled: true,
            count: 1,
            preamp: -7.0,
            ..Preset::default()
        };
        p.bands[0] = Band {
            kind: 0,
            enabled: true,
            hz: 1000.0,
            gain: 6.0,
            q: 1.0,
        };
        p
    }
    #[test]
    fn packets_are_strict_and_bounded() {
        let p = peak();
        let mut bytes = p.packet(7, 1);
        bytes[..4].copy_from_slice(b"SEQ1");
        assert_eq!(Preset::request(&bytes), Some((7, Some(p))));
        bytes[34] = 1;
        assert!(Preset::request(&bytes).is_none());
        bytes[34] = 0;
        bytes[7] = 21;
        assert!(Preset::request(&bytes).is_none());
    }
    #[test]
    fn shared_snapshot_roundtrips_and_is_coherent() {
        let s = Shared::default();
        assert_eq!(s.snapshot().unwrap().2, Preset::default());
        assert!(s.publish(7, peak()));
        let (_, key, p) = s.snapshot().unwrap();
        assert_eq!(key, 7);
        assert_eq!(p, peak());
        let mut bad = p;
        bad.preamp = f64::NAN;
        assert!(!s.publish(8, bad));
        assert_eq!(s.snapshot().unwrap().1, 7);
    }
    #[test]
    fn flat_stays_exact_and_channels_do_not_leak() {
        let mut dsp = Processor::new(48000).unwrap();
        for _ in 0..1000 {
            assert_eq!(dsp.process([0.25, -0.1]), [0.25, -0.1]);
        }
        dsp.request(peak());
        for n in 0..48000 {
            let v = (std::f64::consts::TAU * 1000.0 * f64::from(n) / 48000.0).sin() * 0.1;
            assert_eq!(dsp.process([v, 0.0])[1], 0.0);
        }
    }
    #[test]
    fn peak_has_expected_gain_and_updates_are_finite() {
        let mut dsp = Processor::new(48000).unwrap();
        dsp.request(peak());
        let mut power = 0.0;
        for n in 0..48000 {
            let v = (std::f64::consts::TAU * 1000.0 * f64::from(n) / 48000.0).sin() * 0.1;
            let out = dsp.process([v, v]);
            if n >= 24000 {
                power += out[0] * out[0];
            }
        }
        let expected = 0.1 / 2_f64.sqrt() * 10_f64.powf(-1.0 / 20.0);
        assert!(((power / 24000.0).sqrt() - expected).abs() < 1e-6);
        for n in 0..10000 {
            if n % 37 == 0 {
                dsp.request(if n % 2 == 0 {
                    peak()
                } else {
                    Preset::default()
                });
            }
            dsp.advance_pending();
            assert!(
                dsp.process([0.1, -0.1])
                    .iter()
                    .all(|v| v.is_finite() && v.abs() <= 1.0)
            );
        }
    }
    #[test]
    fn invalid_input_and_rates_cannot_poison_state() {
        assert!(Processor::new(0).is_none());
        let mut dsp = Processor::new(96000).unwrap();
        assert_eq!(dsp.process([f64::NAN, f64::INFINITY]), [0.0; 2]);
        let mut p = peak();
        p.bands[0].q = 0.0;
        assert!(!dsp.request(p));
        assert_eq!(dsp.process([0.1, 0.2]), [0.1, 0.2]);
    }
}

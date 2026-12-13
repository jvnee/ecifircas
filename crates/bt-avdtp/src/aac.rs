//! AAC-LC capability selection and in-band LATM framing (RFC 3016).
use crate::{Capability, Error, MEDIA_CODEC, MEDIA_TRANSPORT};

/// Explicit local experiment, never selected by normal playback preferences.
/// Each fragment still respects the receiver's media packet limit.
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub struct FragmentTrial {
    pub bitrate: u32,
    pub packet_mtu: u16,
    pub latm_v1: bool,
    pub clock_90k: bool,
}
impl FragmentTrial {
    pub fn parse(text: &str) -> Option<Self> {
        if text.len() > 32 {
            return None;
        }
        let mut fields = text.split_whitespace();
        let bitrate = fields.next()?.parse().ok()?;
        let packet_mtu = fields.next()?.parse().ok()?;
        let latm_v1 = match fields.next() {
            None => false,
            Some("latm1") => true,
            _ => return None,
        };
        let clock_90k = match fields.next() {
            None => false,
            Some("clock90") => true,
            _ => return None,
        };
        if fields.next().is_some()
            || !(96_000..=256_000).contains(&bitrate)
            || !(220..=1024).contains(&packet_mtu)
        {
            return None;
        }
        Some(Self {
            bitrate,
            packet_mtu,
            latm_v1,
            clock_90k,
        })
    }
    pub fn timestamp(self, sample: u64) -> u32 {
        if self.clock_90k {
            // AAC trials are 48 kHz. Calculate from absolute sample position;
            // never accumulate rounded durations across frames or fragments.
            ((u128::from(sample) * 90_000 + 24_000) / 48_000) as u32
        } else {
            sample as u32
        }
    }
}

/// AAC-LC at 48 kHz, with room for RTP and a complete in-band LATM configuration.
/// Peak-size control is required in the encoder as well as an average bitrate.
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub struct AacFrameBudget {
    raw_bytes: usize,
    bitrate: u32,
}
impl AacFrameBudget {
    pub fn for_mtu(mtu: u16, receiver_ceiling: u32) -> Result<Self, Error> {
        let payload = usize::from(mtu)
            .checked_sub(12)
            .ok_or(Error::UnsupportedCodec)?;
        let mut raw_bytes = payload.min(8192);
        // StreamMuxConfig uses 45 bits; PayloadLengthInfo uses one byte per
        // 255 raw bytes plus its terminating byte. Include final bit padding.
        while raw_bytes > 0 && (45 + (raw_bytes / 255 + 1 + raw_bytes) * 8).div_ceil(8) > payload {
            raw_bytes -= 1;
        }
        let peak = (raw_bytes as u64 * 8 * 48_000 / 1024).min(256_000) as u32;
        let bitrate = peak.min(receiver_ceiling) / 1000 * 1000;
        if bitrate < 64_000 {
            return Err(Error::UnsupportedCodec);
        }
        Ok(Self { raw_bytes, bitrate })
    }
    pub fn maximum_raw_bytes(self) -> usize {
        self.raw_bytes
    }
    pub fn bitrate(self) -> u32 {
        self.bitrate
    }
}

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub struct AacConfig {
    object: u8,
    bitrate: u32,
    vbr_supported: bool,
    vbr: bool,
}
impl AacConfig {
    pub fn select(capabilities: &[Capability<'_>]) -> Result<Self, Error> {
        Self::select_with_ceiling(capabilities, 320_000)
    }
    pub fn select_with_ceiling(
        capabilities: &[Capability<'_>],
        local_maximum: u32,
    ) -> Result<Self, Error> {
        if !capabilities
            .iter()
            .any(|c| c.category == MEDIA_TRANSPORT && c.bytes.is_empty())
        {
            return Err(Error::UnsupportedCodec);
        }
        for cap in capabilities.iter().filter(|c| c.category == MEDIA_CODEC) {
            let [0, 2, object, _frequency, channels, high, middle, low] = cap.bytes else {
                continue;
            };
            // 48 kHz, two channels; reserved channel bits must be zero.
            if channels & 0x84 != 0x84 || channels & 3 != 0 {
                continue;
            }
            // Prefer the mandatory MPEG-2 AAC-LC mode when both are offered.
            // MPEG-4-only receivers remain supported; the LC payload is shared.
            let object = if object & 0x80 != 0 {
                0x80
            } else if object & 0x40 != 0 {
                0x40
            } else {
                continue;
            };
            let maximum =
                (u32::from(high & 0x7f) << 16) | (u32::from(*middle) << 8) | u32::from(*low);
            // Zero means unspecified. Never exceed an advertised nonzero ceiling.
            let Some(bitrate) = [320_000, 256_000, 192_000, 160_000, 128_000, 96_000]
                .into_iter()
                .find(|r| *r <= local_maximum && (maximum == 0 || *r <= maximum))
            else {
                continue;
            };
            return Ok(Self {
                object,
                bitrate,
                vbr_supported: high & 0x80 != 0,
                vbr: false,
            });
        }
        Err(Error::UnsupportedCodec)
    }
    pub fn bitrate(self) -> u32 {
        self.bitrate
    }
    pub fn with_vbr(mut self) -> Result<Self, Error> {
        if !self.vbr_supported {
            return Err(Error::UnsupportedCodec);
        }
        self.vbr = true;
        Ok(self)
    }
    pub fn capability(self) -> [u8; 8] {
        [
            0,
            2,
            self.object,
            0,
            0x84,
            (self.bitrate >> 16) as u8 | if self.vbr { 0x80 } else { 0 },
            (self.bitrate >> 8) as u8,
            self.bitrate as u8,
        ]
    }
    pub fn latm(self, raw: &[u8]) -> Result<Vec<u8>, Error> {
        self.latm_payload(raw, true)
    }
    pub fn latm_reusing_config(self, raw: &[u8]) -> Result<Vec<u8>, Error> {
        self.latm_payload(raw, false)
    }
    fn latm_payload(self, raw: &[u8], include_config: bool) -> Result<Vec<u8>, Error> {
        if raw.is_empty() || raw.len() > 8192 {
            return Err(Error::UnsupportedCodec);
        }
        let mut bits = Bits {
            bytes: Vec::with_capacity(raw.len() + 48),
            count: 0,
        };
        bits.put(u32::from(!include_config), 1); // useSameStreamMux
        if include_config {
            bits.put(0, 1); // audioMuxVersion
            bits.put(1, 1); // allStreamsSameTimeFraming
            bits.put(0, 6); // numSubFrames
            bits.put(0, 4); // numProgram
            bits.put(0, 3); // numLayer
            bits.put(0x1190, 16); // AAC-LC, 48 kHz, stereo, 1024 samples.
            bits.put(0, 3); // frameLengthType
            bits.put(0xff, 8); // latmBufferFullness
            bits.put(0, 1); // otherDataPresent
            bits.put(0, 1); // crcCheckPresent
        }
        let mut remaining = raw.len();
        while remaining >= 255 {
            bits.put(255, 8);
            remaining -= 255;
        }
        bits.put(remaining as u32, 8);
        for &byte in raw {
            bits.put(u32::from(byte), 8);
        }
        Ok(bits.bytes)
    }
}
struct Bits {
    bytes: Vec<u8>,
    count: usize,
}
impl Bits {
    fn put(&mut self, value: u32, width: usize) {
        for shift in (0..width).rev() {
            if self.count % 8 == 0 {
                self.bytes.push(0);
            }
            let last = self.bytes.len() - 1;
            self.bytes[last] |= (((value >> shift) & 1) as u8) << (7 - self.count % 8);
            self.count += 1;
        }
    }
}

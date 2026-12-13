//! RFCOMM wire primitives; callers own DLC state, timers and L2CAP scheduling.
//! Bluetooth RFCOMM 1.2 (TS 07.10 adaptations) and SIG RFCOMM Test Suite:
//! https://www.bluetooth.com/specifications/specs/rfcomm-1-2/
//! https://files.bluetooth.com/wp-content/uploads/2024/10/RFCOMM.TS_.p7.pdf
//! MSC extension bits: ETSI TS 127 010, section 5.4.6.3.7.

pub const PSM: u16 = 3;
pub const PN: u8 = 0x80;
pub const MSC: u8 = 0xe0;
pub const TEST: u8 = 0x20;
pub const NSC: u8 = 0x10;

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Error {
    Length,
    Limit,
    Address,
    Control,
    Fcs,
    Credit,
    NoCredits,
    State,
    Mcc,
}

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Control {
    Sabm,
    Ua,
    Dm,
    Disc,
    Uih,
}

impl Control {
    fn byte(self) -> u8 {
        match self {
            Self::Sabm => 0x2f,
            Self::Ua => 0x63,
            Self::Dm => 0x0f,
            Self::Disc => 0x43,
            Self::Uih => 0xef,
        }
    }
    fn parse(byte: u8) -> Result<Self, Error> {
        match byte & !0x10 {
            0x2f => Ok(Self::Sabm),
            0x63 => Ok(Self::Ua),
            0x0f => Ok(Self::Dm),
            0x43 => Ok(Self::Disc),
            0xef => Ok(Self::Uih),
            _ => Err(Error::Control),
        }
    }
}

/// C/R is the actual address bit. The caller derives it from the multiplexer
/// initiator/responder role and command/response direction, not the ACL role.
#[derive(Clone, Debug, Eq, PartialEq)]
pub struct Frame {
    pub dlci: u8,
    pub cr: bool,
    pub control: Control,
    pub pf: bool,
    pub credits: Option<u8>,
    pub payload: Vec<u8>,
}

fn valid_dlci(dlci: u8) -> bool {
    dlci == 0 || (2..=61).contains(&dlci)
}

/// Reflected CRC-8 (x^8+x^2+x+1), initial register 0xff, complemented output.
/// UIH protects address/control only; other supported frames include length.
pub fn fcs(header: &[u8]) -> u8 {
    let mut register = 0xffu8;
    for byte in header {
        register ^= byte;
        for _ in 0..8 {
            register = (register >> 1) ^ if register & 1 != 0 { 0xe0 } else { 0 };
        }
    }
    !register
}

impl Frame {
    /// N1 limits information plus the optional credit byte. A caller must also
    /// ensure the resulting frame fits the negotiated L2CAP send MTU.
    pub fn encode(&self, max_frame_size: u16) -> Result<Vec<u8>, Error> {
        check_limit(max_frame_size)?;
        if !valid_dlci(self.dlci) {
            return Err(Error::Address);
        }
        if self.payload.len() + usize::from(self.credits.is_some()) > usize::from(max_frame_size) {
            return Err(Error::Limit);
        }
        if self.control != Control::Uih {
            if !self.payload.is_empty()
                || self.credits.is_some()
                || (!self.pf && self.control != Control::Dm)
            {
                return Err(Error::Control);
            }
        } else if self.credits.is_some() != (self.pf && self.dlci != 0) {
            return Err(Error::Credit);
        }
        let mut bytes = vec![
            (self.dlci << 2) | (u8::from(self.cr) << 1) | 1,
            self.control.byte() | (u8::from(self.pf) << 4),
        ];
        let len = self.payload.len();
        if len < 128 {
            bytes.push(((len as u8) << 1) | 1);
        } else {
            bytes.push((len as u8) << 1);
            bytes.push((len >> 7) as u8);
        }
        let checksum = fcs(if self.control == Control::Uih {
            &bytes[..2]
        } else {
            &bytes
        });
        if let Some(credits) = self.credits {
            bytes.push(credits);
        }
        bytes.extend_from_slice(&self.payload);
        bytes.push(checksum);
        Ok(bytes)
    }
}

fn check_limit(limit: u16) -> Result<(), Error> {
    if limit == 0 || limit > 32767 {
        Err(Error::Limit)
    } else {
        Ok(())
    }
}

/// Incremental, bounded decoder for split/coalesced RFCOMM frames. Set credit
/// mode only after negotiation, before feeding the data DLC's first frame.
/// An invalid frame poisons the decoder; discard it with the failed RFCOMM DLC.
pub struct Decoder {
    max_frame_size: u16,
    credit_mode: bool,
    buffer: Vec<u8>,
    failed: bool,
}

impl Decoder {
    pub fn new(max_frame_size: u16, credit_mode: bool) -> Result<Self, Error> {
        check_limit(max_frame_size)?;
        Ok(Self {
            max_frame_size,
            credit_mode,
            buffer: Vec::new(),
            failed: false,
        })
    }

    pub fn push(&mut self, input: &[u8]) -> Result<Vec<Frame>, Error> {
        if self.failed {
            return Err(Error::State);
        }
        let result = self.decode(input);
        if result.is_err() {
            self.failed = true;
            self.buffer.clear();
        }
        result
    }

    /// Call at the end of a byte stream to reject a truncated final frame.
    pub fn finish(&self) -> Result<(), Error> {
        if self.failed {
            Err(Error::State)
        } else if !self.buffer.is_empty() {
            Err(Error::Length)
        } else {
            Ok(())
        }
    }

    fn decode(&mut self, input: &[u8]) -> Result<Vec<Frame>, Error> {
        if input.len() > 64 * (usize::from(self.max_frame_size) + 6) {
            return Err(Error::Limit);
        }
        let mut output = Vec::new();
        for byte in input {
            self.buffer.push(*byte);
            let bytes = &self.buffer;
            if bytes[0] & 1 == 0 || !valid_dlci(bytes[0] >> 2) {
                return Err(Error::Address);
            }
            if bytes.len() < 2 {
                continue;
            }
            let control = Control::parse(bytes[1])?;
            let pf = bytes[1] & 0x10 != 0;
            if control != Control::Uih && control != Control::Dm && !pf {
                return Err(Error::Control);
            }
            if bytes.len() < 3 {
                continue;
            }
            let long = bytes[2] & 1 == 0;
            if long && bytes.len() < 4 {
                continue;
            }
            let header_len = if long { 4 } else { 3 };
            let length =
                usize::from(bytes[2] >> 1) + if long { usize::from(bytes[3]) << 7 } else { 0 };
            if long && length < 128 {
                return Err(Error::Length);
            }
            let dlci = bytes[0] >> 2;
            let credit = control == Control::Uih && dlci != 0 && pf;
            if credit && !self.credit_mode {
                return Err(Error::Credit);
            }
            if length + usize::from(credit) > usize::from(self.max_frame_size) {
                return Err(Error::Limit);
            }
            if control != Control::Uih && length != 0 {
                return Err(Error::Control);
            }
            let total = header_len + usize::from(credit) + length + 1;
            if bytes.len() < total {
                continue;
            }
            let checksum_end = if control == Control::Uih {
                2
            } else {
                header_len
            };
            if fcs(&bytes[..checksum_end]) != bytes[total - 1] {
                return Err(Error::Fcs);
            }
            if output.len() >= 64 {
                return Err(Error::Limit);
            }
            output.push(Frame {
                dlci,
                cr: bytes[0] & 2 != 0,
                control,
                pf,
                credits: credit.then(|| bytes[header_len]),
                payload: bytes[header_len + usize::from(credit)..total - 1].to_vec(),
            });
            self.buffer.clear();
        }
        Ok(output)
    }
}

/// Multiplexer command type with EA/C/R bits removed. Unknown command types
/// remain available so a session can reply with NSC instead of silently stalling.
#[derive(Clone, Debug, Eq, PartialEq)]
pub struct Mcc {
    pub kind: u8,
    pub command: bool,
    pub payload: Vec<u8>,
}

impl Mcc {
    /// These client primitives support single-octet MCC lengths (up to 127).
    pub fn encode(&self) -> Result<Vec<u8>, Error> {
        if self.kind & 3 != 0 || self.payload.len() > 127 {
            return Err(Error::Mcc);
        }
        let mut bytes = vec![
            self.kind | (u8::from(self.command) << 1) | 1,
            ((self.payload.len() as u8) << 1) | 1,
        ];
        bytes.extend_from_slice(&self.payload);
        Ok(bytes)
    }
    pub fn parse_all(mut bytes: &[u8]) -> Result<Vec<Self>, Error> {
        let mut output = Vec::new();
        while !bytes.is_empty() {
            let [kind, length, rest @ ..] = bytes else {
                return Err(Error::Length);
            };
            if kind & 1 == 0 || length & 1 == 0 {
                return Err(Error::Mcc);
            }
            let length = usize::from(length >> 1);
            let payload = rest.get(..length).ok_or(Error::Length)?;
            if output.len() >= 32 {
                return Err(Error::Limit);
            }
            output.push(Self {
                kind: kind & !3,
                command: kind & 2 != 0,
                payload: payload.to_vec(),
            });
            bytes = &rest[length..];
        }
        Ok(output)
    }
}

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum CreditMode {
    None,
    Request,
    Response,
}

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub struct Pn {
    pub dlci: u8,
    pub credit_mode: CreditMode,
    pub priority: u8,
    pub max_frame_size: u16,
    pub initial_credits: u8,
}

impl Pn {
    pub fn message(self, command: bool) -> Result<Mcc, Error> {
        check_limit(self.max_frame_size)?;
        if self.dlci < 2 || !valid_dlci(self.dlci) || self.priority > 63 || self.initial_credits > 7
        {
            return Err(Error::Mcc);
        }
        let mode = match (self.credit_mode, command) {
            (CreditMode::None, _) => 0,
            (CreditMode::Request, true) => 0xf0,
            (CreditMode::Response, false) => 0xe0,
            _ => return Err(Error::Credit),
        };
        let [low, high] = self.max_frame_size.to_le_bytes();
        Ok(Mcc {
            kind: PN,
            command,
            payload: vec![
                self.dlci,
                mode,
                self.priority,
                0,
                low,
                high,
                0,
                self.initial_credits,
            ],
        })
    }
    pub fn parse(message: &Mcc) -> Result<Self, Error> {
        if message.kind != PN {
            return Err(Error::Mcc);
        }
        let [dlci, mode, priority, _, low, high, _, credits] = message.payload.as_slice() else {
            return Err(Error::Length);
        };
        let credit_mode = match (*mode, message.command) {
            (0, _) => CreditMode::None,
            (0xf0, true) => CreditMode::Request,
            (0xe0, false) => CreditMode::Response,
            _ => return Err(Error::Credit),
        };
        let pn = Self {
            dlci: *dlci,
            credit_mode,
            priority: *priority,
            max_frame_size: u16::from_le_bytes([*low, *high]),
            initial_credits: *credits,
        };
        pn.message(message.command)?;
        Ok(pn)
    }
}

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub struct Msc {
    pub dlci: u8,
    /// Raw V.24 octet: EA is zero when a break octet follows, one otherwise.
    pub signals: u8,
    pub break_signal: Option<u8>,
}

impl Msc {
    pub fn message(self, command: bool) -> Result<Mcc, Error> {
        if self.dlci < 2
            || !valid_dlci(self.dlci)
            || (self.signals & 1 != 0) == self.break_signal.is_some()
            || self.signals & 0x30 != 0
            || self.break_signal.is_some_and(|value| value & 0x0d != 1)
        {
            return Err(Error::Mcc);
        }
        let mut payload = vec![(self.dlci << 2) | 3, self.signals];
        if let Some(value) = self.break_signal {
            payload.push(value);
        }
        Ok(Mcc {
            kind: MSC,
            command,
            payload,
        })
    }
    pub fn parse(message: &Mcc) -> Result<Self, Error> {
        if message.kind != MSC || !(2..=3).contains(&message.payload.len()) {
            return Err(Error::Mcc);
        }
        if message.payload[0] & 3 != 3 {
            return Err(Error::Address);
        }
        let msc = Self {
            dlci: message.payload[0] >> 2,
            signals: message.payload[1],
            break_signal: message.payload.get(2).copied(),
        };
        msc.message(message.command)?;
        Ok(msc)
    }
}

/// Bounded transmit-credit counter. Only frames carrying user data consume a
/// credit; the caller must not call take() for a credit-only empty UIH frame.
pub struct Credits {
    available: u16,
    limit: u16,
}

impl Credits {
    pub fn new(initial: u16, limit: u16) -> Result<Self, Error> {
        if limit == 0 || initial > limit {
            return Err(Error::Limit);
        }
        Ok(Self {
            available: initial,
            limit,
        })
    }
    pub fn available(&self) -> u16 {
        self.available
    }
    pub fn grant(&mut self, count: u8) -> Result<(), Error> {
        let total = self
            .available
            .checked_add(u16::from(count))
            .ok_or(Error::Limit)?;
        if total > self.limit {
            return Err(Error::Limit);
        }
        self.available = total;
        Ok(())
    }
    pub fn take(&mut self) -> Result<(), Error> {
        self.available = self.available.checked_sub(1).ok_or(Error::NoCredits)?;
        Ok(())
    }
}

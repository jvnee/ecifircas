//! Nonblocking Sony noise controls, ported from this project's SonyControl.cs.
//! One Client belongs to one RFCOMM stream. Times are monotonic milliseconds.
//! There is no transaction ID on the Sony wire: timed-out sessions must be
//! replaced, and callers must not replay bytes from an older RFCOMM stream.

const MAX_PAYLOAD: usize = 1024;
const MAX_BODY: usize = MAX_PAYLOAD + 7;
const TIMEOUT_MS: u64 = 3500;

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Error {
    State,
    Length,
    Limit,
    Escape,
    Checksum,
    Frame,
    Parameter,
    Timeout,
    Unconfirmed,
    Clock,
}

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum NoiseMode {
    Off,
    Anc,
    Ambient,
}

#[derive(Clone, Debug, Eq, PartialEq)]
pub struct NoiseState {
    pub mode: NoiseMode,
    pub level: u8,
    parameter: Vec<u8>,
}

impl NoiseState {
    pub fn parse(payload: &[u8]) -> Result<Self, Error> {
        if !matches!(payload.len(), 7 | 8)
            || !matches!(payload[0], 0x67 | 0x69)
            || !matches!((payload[1], payload.len()), (0x17, 7) | (0x15, 8))
            || payload[2] != 1
            || payload[3] > 1
            || payload[4] > 1
            || payload[payload.len() - 2] > 1
            || payload[payload.len() - 1] > 20
        {
            return Err(Error::Parameter);
        }
        Ok(Self {
            mode: if payload[3] == 0 {
                NoiseMode::Off
            } else if payload[4] == 1 {
                NoiseMode::Ambient
            } else {
                NoiseMode::Anc
            },
            level: payload[payload.len() - 1],
            parameter: payload.to_vec(),
        })
    }
    pub fn parameter(&self) -> &[u8] {
        &self.parameter
    }
    pub fn set_payload(&self, mode: NoiseMode) -> Vec<u8> {
        let mut payload = self.parameter.clone();
        payload[0] = 0x68;
        payload[3] = u8::from(mode != NoiseMode::Off);
        payload[4] = u8::from(mode == NoiseMode::Ambient);
        payload
    }
}

#[derive(Clone, Debug, Eq, PartialEq)]
pub struct Frame {
    pub kind: u8,
    pub sequence: u8,
    pub payload: Vec<u8>,
}

impl Frame {
    pub fn encode(&self) -> Result<Vec<u8>, Error> {
        if self.sequence > 1
            || !matches!(self.kind, 1 | 0x0c)
            || (self.kind == 1 && !self.payload.is_empty())
        {
            return Err(Error::Frame);
        }
        if self.payload.len() > MAX_PAYLOAD {
            return Err(Error::Limit);
        }
        let mut body = vec![
            self.kind,
            self.sequence,
            0,
            0,
            (self.payload.len() >> 8) as u8,
            self.payload.len() as u8,
        ];
        body.extend_from_slice(&self.payload);
        body.push(body.iter().fold(0u8, |sum, byte| sum.wrapping_add(*byte)));
        let mut bytes = vec![0x3e];
        for byte in body {
            if (0x3c..=0x3e).contains(&byte) {
                bytes.extend_from_slice(&[0x3d, byte & 0xef]);
            } else {
                bytes.push(byte);
            }
        }
        bytes.push(0x3c);
        Ok(bytes)
    }
    fn parse(body: &[u8]) -> Result<Self, Error> {
        if !(7..=MAX_BODY).contains(&body.len()) {
            return Err(Error::Length);
        }
        let length = usize::from(u16::from_be_bytes([body[4], body[5]]));
        if body.len() != length + 7 {
            return Err(Error::Length);
        }
        if body[..body.len() - 1]
            .iter()
            .fold(0u8, |sum, byte| sum.wrapping_add(*byte))
            != body[body.len() - 1]
        {
            return Err(Error::Checksum);
        }
        if body[1] > 1 || body[2] != 0 || body[3] != 0 || (body[0] == 1 && length != 0) {
            return Err(Error::Frame);
        }
        Ok(Self {
            kind: body[0],
            sequence: body[1],
            payload: body[6..body.len() - 1].to_vec(),
        })
    }
}

#[derive(Default)]
pub struct Decoder {
    body: Vec<u8>,
    receiving: bool,
    escaped: bool,
    failed: bool,
}

impl Decoder {
    /// At most 32 complete frames per input and one bounded partial body.
    /// Junk outside frame markers is ignored, as in the native implementation.
    pub fn push(&mut self, bytes: &[u8]) -> Result<Vec<Frame>, Error> {
        if self.failed {
            return Err(Error::State);
        }
        let result = self.decode(bytes);
        if result.is_err() {
            self.failed = true;
            self.body.clear();
        }
        result
    }
    pub fn finish(&self) -> Result<(), Error> {
        if self.failed {
            Err(Error::State)
        } else if self.receiving {
            Err(Error::Length)
        } else {
            Ok(())
        }
    }
    fn decode(&mut self, bytes: &[u8]) -> Result<Vec<Frame>, Error> {
        if bytes.len() > 32 * (MAX_BODY * 2 + 2) {
            return Err(Error::Limit);
        }
        let mut frames = Vec::new();
        for byte in bytes {
            if *byte == 0x3e {
                self.receiving = true;
                self.escaped = false;
                self.body.clear();
                continue;
            }
            if !self.receiving {
                continue;
            }
            if self.escaped {
                if !(0x2c..=0x2e).contains(byte) {
                    return Err(Error::Escape);
                }
                self.body.push(*byte | 0x10);
                self.escaped = false;
            } else if *byte == 0x3c {
                if frames.len() >= 32 {
                    return Err(Error::Limit);
                }
                frames.push(Frame::parse(&self.body)?);
                self.body.clear();
                self.receiving = false;
            } else if *byte == 0x3d {
                self.escaped = true;
            } else {
                self.body.push(*byte);
            }
            if self.body.len() > MAX_BODY {
                return Err(Error::Limit);
            }
        }
        Ok(frames)
    }
}

#[derive(Clone, Debug, Default, Eq, PartialEq)]
pub struct Update {
    /// Send in this order on the same RFCOMM stream. Never block the media loop.
    pub outbound: Vec<Vec<u8>>,
    /// Present only after a completed read or a successful write/readback.
    pub confirmed: Option<NoiseState>,
}

#[derive(Clone, Copy)]
enum Phase {
    Initialize,
    Probe(u8),
    Write,
    Confirm(u8),
}

struct Pending {
    phase: Phase,
    sequence: u8,
    acknowledged: bool,
    reply: Option<Vec<u8>>,
    deadline: u64,
}

pub struct Client {
    decoder: Decoder,
    pending: Option<Pending>,
    desired: Option<NoiseMode>,
    current: Option<NoiseState>,
    sequence: u8,
    last_received: Option<u8>,
    initialized: bool,
    failed: bool,
    now: u64,
}

impl Default for Client {
    fn default() -> Self {
        Self::new()
    }
}

impl Client {
    pub fn new() -> Self {
        Self {
            decoder: Decoder::default(),
            pending: None,
            desired: None,
            current: None,
            sequence: 0,
            last_received: None,
            initialized: false,
            failed: false,
            now: 0,
        }
    }
    pub fn is_busy(&self) -> bool {
        self.pending.is_some()
    }
    pub fn next_deadline(&self) -> Option<u64> {
        self.pending.as_ref().map(|pending| pending.deadline)
    }
    pub fn read(&mut self, now: u64) -> Result<Update, Error> {
        self.start(None, now)
    }
    pub fn set(&mut self, mode: NoiseMode, now: u64) -> Result<Update, Error> {
        self.start(Some(mode), now)
    }
    fn start(&mut self, desired: Option<NoiseMode>, now: u64) -> Result<Update, Error> {
        if self.failed || self.is_busy() {
            return Err(Error::State);
        }
        self.clock(now)?;
        self.desired = desired;
        self.current = None;
        let phase = if self.initialized {
            Phase::Probe(0x17)
        } else {
            Phase::Initialize
        };
        let mut update = Update::default();
        self.issue(phase, now, &mut update)?;
        Ok(update)
    }
    fn clock(&mut self, now: u64) -> Result<(), Error> {
        if now < self.now {
            self.fail();
            return Err(Error::Clock);
        }
        self.now = now;
        Ok(())
    }
    fn fail(&mut self) {
        self.failed = true;
        self.pending = None;
        self.current = None;
    }
    fn issue(&mut self, phase: Phase, now: u64, output: &mut Update) -> Result<(), Error> {
        let payload = match phase {
            Phase::Initialize => vec![0, 0],
            Phase::Probe(kind) | Phase::Confirm(kind) => vec![0x66, kind],
            Phase::Write => self
                .current
                .as_ref()
                .ok_or(Error::State)?
                .set_payload(self.desired.ok_or(Error::State)?),
        };
        let deadline = now.checked_add(TIMEOUT_MS).ok_or(Error::Clock)?;
        output.outbound.push(
            Frame {
                kind: 0x0c,
                sequence: self.sequence,
                payload,
            }
            .encode()?,
        );
        self.pending = Some(Pending {
            phase,
            sequence: self.sequence,
            acknowledged: false,
            reply: None,
            deadline,
        });
        Ok(())
    }
    pub fn poll(&mut self, now: u64) -> Result<Update, Error> {
        if self.failed {
            return Err(Error::State);
        }
        self.clock(now)?;
        let mut output = Update::default();
        if self
            .pending
            .as_ref()
            .is_some_and(|pending| now >= pending.deadline)
        {
            if matches!(
                self.pending.as_ref().map(|p| p.phase),
                Some(Phase::Probe(0x17))
            ) {
                self.issue(Phase::Probe(0x15), now, &mut output)?;
            } else {
                self.fail();
                return Err(Error::Timeout);
            }
        }
        Ok(output)
    }
    pub fn receive(&mut self, bytes: &[u8], now: u64) -> Result<Update, Error> {
        self.receive_inner(bytes, now, true)
    }
    /// Acknowledge valid bytes received before the current request reached
    /// the wire, without allowing them to complete that request.
    pub fn receive_unsolicited(&mut self, bytes: &[u8], now: u64) -> Result<Update, Error> {
        self.receive_inner(bytes, now, false)
    }
    fn receive_inner(&mut self, bytes: &[u8], now: u64, eligible: bool) -> Result<Update, Error> {
        if self.failed {
            return Err(Error::State);
        }
        // Check deadlines before processing input: late replies cannot revive an
        // expired request, even when the caller has not polled its timer yet.
        let mut output = self.poll(now)?;
        // poll may have just built a fallback request. These input bytes were
        // received before that request was sent and cannot answer it.
        let correlate = eligible && output.outbound.is_empty();
        let frames = match self.decoder.push(bytes) {
            Ok(frames) => frames,
            Err(error) => {
                self.fail();
                return Err(error);
            }
        };
        for frame in frames {
            if frame.kind == 1 {
                if !correlate {
                    continue;
                }
                if let Some(pending) = &mut self.pending {
                    if frame.sequence == 1 - pending.sequence {
                        pending.acknowledged = true;
                        self.sequence = frame.sequence;
                    }
                }
                continue;
            }
            if frame.kind != 0x0c {
                continue;
            }
            output.outbound.push(
                Frame {
                    kind: 1,
                    sequence: 1 - frame.sequence,
                    payload: vec![],
                }
                .encode()?,
            );
            if self.last_received == Some(frame.sequence) {
                continue;
            }
            self.last_received = Some(frame.sequence);
            if !correlate {
                continue;
            }
            let Some(pending) = &mut self.pending else {
                continue;
            };
            let matches = match pending.phase {
                Phase::Initialize => frame.payload.len() == 8 && frame.payload[0] == 1,
                Phase::Probe(kind) | Phase::Confirm(kind) => {
                    frame.payload.len() >= 2 && frame.payload[..2] == [0x67, kind]
                }
                Phase::Write => false,
            };
            if matches && pending.reply.is_none() {
                pending.reply = Some(frame.payload);
            }
        }
        // Advance once per batch, preventing trailing stale frames in one read
        // from satisfying a request that has not yet been sent by the caller.
        let complete = self.pending.as_ref().is_some_and(|p| {
            p.acknowledged && (matches!(p.phase, Phase::Write) || p.reply.is_some())
        });
        if complete {
            let pending = self.pending.take().ok_or(Error::State)?;
            let result = self.advance(pending, now, &mut output);
            if let Err(error) = result {
                self.fail();
                return Err(error);
            }
        }
        Ok(output)
    }
    fn advance(&mut self, pending: Pending, now: u64, output: &mut Update) -> Result<(), Error> {
        match pending.phase {
            Phase::Initialize => {
                self.initialized = true;
                self.issue(Phase::Probe(0x17), now, output)?;
            }
            Phase::Probe(kind) => {
                match NoiseState::parse(pending.reply.as_deref().ok_or(Error::State)?) {
                    Ok(state) => self.current = Some(state),
                    Err(_) if kind == 0x17 => {
                        self.issue(Phase::Probe(0x15), now, output)?;
                        return Ok(());
                    }
                    Err(error) => return Err(error),
                }
                if self.desired.is_some() {
                    self.issue(Phase::Write, now, output)?;
                } else {
                    output.confirmed = self.current.take();
                }
            }
            Phase::Write => {
                let kind = self.current.as_ref().ok_or(Error::State)?.parameter[1];
                self.issue(Phase::Confirm(kind), now, output)?;
            }
            Phase::Confirm(_) => {
                let state = NoiseState::parse(pending.reply.as_deref().ok_or(Error::State)?)?;
                if Some(state.mode) != self.desired {
                    return Err(Error::Unconfirmed);
                }
                output.confirmed = Some(state);
                self.current = None;
            }
        }
        Ok(())
    }
}

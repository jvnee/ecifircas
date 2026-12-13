//! Bounded RFCOMM initiator for one remote server DLC, without I/O.
//! See rfcomm module's Bluetooth/ETSI references for the wire primitives.
//! Every instance belongs to one authenticated L2CAP PSM 3 channel. Discard on
//! errors, peer closure or L2CAP reconnection; timers use monotonic milliseconds.

use crate::rfcomm::{self, Control, CreditMode, Credits, Decoder, Frame, Mcc, Msc, Pn};

const TIMEOUT_MS: u64 = 20_000;
const RECEIVE_WINDOW: u8 = 7;
const MAX_DATA: usize = 16_384;

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Error {
    State,
    Address,
    Direction,
    Negotiation,
    Timeout,
    Clock,
    Limit,
    NoCredits,
    Wire(rfcomm::Error),
}

impl From<rfcomm::Error> for Error {
    fn from(error: rfcomm::Error) -> Self {
        Self::Wire(error)
    }
}

#[derive(Clone, Debug, Default, Eq, PartialEq)]
pub struct Update {
    pub outbound: Vec<Vec<u8>>,
    pub data: Vec<Vec<u8>>,
    pub opened: bool,
    pub closed: bool,
}

#[derive(Clone, Copy, Eq, PartialEq)]
enum Stage {
    Mux,
    Pn,
    Dlc,
    Msc,
    Open,
    ClosingDlc,
    ClosingMux,
    Closed,
    Failed,
}

pub struct Client {
    decoder: Decoder,
    stage: Stage,
    dlci: u8,
    offered: u16,
    n1: u16,
    l2cap_mtu: u16,
    tx: Credits,
    rx: u8,
    msc_response: bool,
    msc_command: bool,
    now: u64,
    deadline: u64,
    generation: u64,
}

impl Client {
    /// mtu is the minimum of local/remote L2CAP MTUs. Five bytes are reserved
    /// for the longest RFCOMM header/FCS; N1 includes any optional credit byte.
    pub fn new(server_channel: u8, l2cap_mtu: u16, now: u64) -> Result<(Self, Update), Error> {
        if !(1..=30).contains(&server_channel) {
            return Err(Error::Address);
        }
        if l2cap_mtu < 28 {
            return Err(Error::Limit);
        }
        let offered = (l2cap_mtu - 5).min(512);
        let mut client = Self {
            decoder: Decoder::new(offered, true)?,
            stage: Stage::Mux,
            dlci: server_channel * 2,
            offered,
            n1: offered,
            l2cap_mtu,
            tx: Credits::new(0, 1024)?,
            rx: RECEIVE_WINDOW,
            msc_response: false,
            msc_command: false,
            now,
            deadline: 0,
            generation: 0,
        };
        let mut output = Update::default();
        client.request(Stage::Mux, Control::Sabm, 0, now, &mut output)?;
        Ok((client, output))
    }
    pub fn is_open(&self) -> bool {
        self.stage == Stage::Open
    }
    pub fn next_deadline(&self) -> Option<u64> {
        (!matches!(self.stage, Stage::Open | Stage::Closed | Stage::Failed))
            .then_some(self.deadline)
    }
    fn clock(&mut self, now: u64) -> Result<(), Error> {
        if now < self.now {
            return Err(Error::Clock);
        }
        self.now = now;
        if matches!(self.stage, Stage::Closed | Stage::Failed) {
            return Err(Error::State);
        }
        if self.stage != Stage::Open && now >= self.deadline {
            return Err(Error::Timeout);
        }
        Ok(())
    }
    fn fail(&mut self) {
        self.stage = Stage::Failed;
    }
    pub fn poll(&mut self, now: u64) -> Result<Update, Error> {
        if let Err(error) = self.clock(now) {
            self.fail();
            return Err(error);
        }
        Ok(Update::default())
    }
    fn emit(
        &self,
        control: Control,
        dlci: u8,
        cr: bool,
        payload: Vec<u8>,
        credits: Option<u8>,
        output: &mut Update,
    ) -> Result<(), Error> {
        if output.outbound.len() >= 64 {
            return Err(Error::Limit);
        }
        let frame_limit = if dlci == 0 { self.offered } else { self.n1 };
        let bytes = Frame {
            control,
            dlci,
            cr,
            pf: control != Control::Uih || credits.is_some(),
            payload,
            credits,
        }
        .encode(frame_limit)?;
        if bytes.len() > usize::from(self.l2cap_mtu) {
            return Err(Error::Limit);
        }
        output.outbound.push(bytes);
        Ok(())
    }
    fn message(&self, message: Mcc, output: &mut Update) -> Result<(), Error> {
        self.emit(Control::Uih, 0, true, message.encode()?, None, output)
    }
    fn wait(&mut self, stage: Stage, now: u64) -> Result<(), Error> {
        self.stage = stage;
        self.deadline = now.checked_add(TIMEOUT_MS).ok_or(Error::Clock)?;
        self.generation += 1;
        Ok(())
    }
    fn request(
        &mut self,
        stage: Stage,
        control: Control,
        dlci: u8,
        now: u64,
        output: &mut Update,
    ) -> Result<(), Error> {
        self.wait(stage, now)?;
        self.emit(control, dlci, true, vec![], None, output)
    }
    pub fn receive(&mut self, bytes: &[u8], now: u64) -> Result<Update, Error> {
        let result = self.receive_inner(bytes, now);
        if result.is_err() {
            self.fail();
        }
        result
    }
    fn receive_inner(&mut self, bytes: &[u8], now: u64) -> Result<Update, Error> {
        self.clock(now)?;
        let frames = self.decoder.push(bytes)?;
        let mut output = Update::default();
        let generation = self.generation;
        for frame in frames {
            if !matches!(self.stage, Stage::Closed) {
                // A response in this same input batch cannot acknowledge a new
                // command which is only now being returned for transmission.
                self.frame(frame, now, generation == self.generation, &mut output)?;
            }
        }
        // Grants returned by this call cannot justify additional frames which
        // were already present in the same received batch.
        if self.stage == Stage::Open && self.rx <= 3 {
            let grant = RECEIVE_WINDOW - self.rx;
            self.emit(
                Control::Uih,
                self.dlci,
                true,
                vec![],
                Some(grant),
                &mut output,
            )?;
            self.rx = RECEIVE_WINDOW;
        }
        Ok(output)
    }
    fn frame(
        &mut self,
        frame: Frame,
        now: u64,
        correlate: bool,
        output: &mut Update,
    ) -> Result<(), Error> {
        if frame.dlci != 0 && frame.dlci != self.dlci {
            return Err(Error::Address);
        }
        let expected_cr = matches!(frame.control, Control::Ua | Control::Dm);
        if frame.cr != expected_cr {
            return Err(Error::Direction);
        }
        let frame_limit = if frame.dlci == 0 {
            self.offered
        } else {
            self.n1
        };
        if frame.payload.len() + usize::from(frame.credits.is_some()) > usize::from(frame_limit) {
            return Err(Error::Limit);
        }
        match frame.control {
            Control::Dm => {
                self.stage = Stage::Closed;
                output.closed = true;
            }
            Control::Disc => {
                self.emit(Control::Ua, frame.dlci, false, vec![], None, output)?;
                self.stage = Stage::Closed;
                output.closed = true;
            }
            Control::Sabm => {
                if frame.dlci == 0 || matches!(self.stage, Stage::Dlc | Stage::Msc | Stage::Open) {
                    self.emit(Control::Ua, frame.dlci, false, vec![], None, output)?;
                } else {
                    return Err(Error::State);
                }
            }
            Control::Ua if correlate => match (self.stage, frame.dlci) {
                (Stage::Mux, 0) => {
                    self.wait(Stage::Pn, now)?;
                    self.message(
                        Pn {
                            dlci: self.dlci,
                            credit_mode: CreditMode::Request,
                            priority: 7,
                            max_frame_size: self.offered,
                            initial_credits: RECEIVE_WINDOW,
                        }
                        .message(true)?,
                        output,
                    )?;
                }
                (Stage::Dlc, dlci) if dlci == self.dlci => {
                    self.wait(Stage::Msc, now)?;
                    self.message(
                        Msc {
                            dlci: self.dlci,
                            signals: 0x8d,
                            break_signal: None,
                        }
                        .message(true)?,
                        output,
                    )?;
                }
                (Stage::ClosingDlc, dlci) if dlci == self.dlci => {
                    self.request(Stage::ClosingMux, Control::Disc, 0, now, output)?;
                }
                (Stage::ClosingMux, 0) => {
                    self.stage = Stage::Closed;
                    output.closed = true;
                }
                _ => (), // Duplicate UA is not a new handshake response.
            },
            Control::Ua => (),
            Control::Uih if frame.dlci == 0 => {
                for message in Mcc::parse_all(&frame.payload)? {
                    self.mcc(message, now, correlate, output)?;
                }
            }
            Control::Uih => {
                if !matches!(self.stage, Stage::Msc | Stage::Open) {
                    return Err(Error::State);
                }
                if let Some(credits) = frame.credits {
                    self.tx.grant(credits)?;
                }
                if !frame.payload.is_empty() {
                    if self.stage != Stage::Open {
                        return Err(Error::State);
                    }
                    self.rx = self.rx.checked_sub(1).ok_or(Error::NoCredits)?;
                    if output.data.iter().map(Vec::len).sum::<usize>() + frame.payload.len()
                        > MAX_DATA
                    {
                        return Err(Error::Limit);
                    }
                    output.data.push(frame.payload);
                }
            }
        }
        Ok(())
    }
    fn mcc(
        &mut self,
        message: Mcc,
        now: u64,
        correlate: bool,
        output: &mut Update,
    ) -> Result<(), Error> {
        if !message.command && !correlate {
            return Ok(());
        }
        match message.kind {
            rfcomm::PN => {
                let pn = Pn::parse(&message)?;
                if pn.dlci != self.dlci
                    || self.stage != Stage::Pn
                    || pn.max_frame_size > self.offered
                    || pn.max_frame_size < 23
                {
                    return Err(Error::Negotiation);
                }
                if message.command {
                    if pn.credit_mode != CreditMode::Request {
                        return Err(Error::Negotiation);
                    }
                    self.message(
                        Pn {
                            credit_mode: CreditMode::Response,
                            initial_credits: RECEIVE_WINDOW,
                            ..pn
                        }
                        .message(false)?,
                        output,
                    )?;
                } else {
                    if pn.credit_mode != CreditMode::Response {
                        return Err(Error::Negotiation);
                    }
                    self.n1 = pn.max_frame_size;
                    self.tx = Credits::new(u16::from(pn.initial_credits), 1024)?;
                    self.request(Stage::Dlc, Control::Sabm, self.dlci, now, output)?;
                }
            }
            rfcomm::MSC => {
                let msc = Msc::parse(&message)?;
                if msc.dlci != self.dlci || !matches!(self.stage, Stage::Msc | Stage::Open) {
                    return Err(Error::State);
                }
                if message.command {
                    self.message(msc.message(false)?, output)?;
                    self.msc_command = true;
                } else {
                    self.msc_response = true;
                }
                if self.stage == Stage::Msc && self.msc_command && self.msc_response {
                    self.stage = Stage::Open;
                    output.opened = true;
                }
            }
            rfcomm::TEST if message.command => {
                self.message(
                    Mcc {
                        command: false,
                        ..message
                    },
                    output,
                )?;
            }
            rfcomm::NSC if !message.command => {
                if matches!(self.stage, Stage::Pn | Stage::Msc) {
                    return Err(Error::Negotiation);
                }
            }
            _ if message.command => {
                self.message(
                    Mcc {
                        kind: rfcomm::NSC,
                        command: false,
                        payload: vec![message.kind | 3],
                    },
                    output,
                )?;
            }
            _ => (),
        }
        Ok(())
    }
    /// No internal user-data queue. Insufficient credits returns NoCredits
    /// without spending credits or consuming input; retry on a later grant.
    pub fn send(&mut self, bytes: &[u8], now: u64) -> Result<Update, Error> {
        if let Err(error) = self.clock(now) {
            self.fail();
            return Err(error);
        }
        if self.stage != Stage::Open {
            return Err(Error::State);
        }
        if bytes.len() > MAX_DATA {
            return Err(Error::Limit);
        }
        let count = bytes.len().div_ceil(usize::from(self.n1));
        if count > 32 {
            return Err(Error::Limit);
        }
        if count > usize::from(self.tx.available()) {
            return Err(Error::NoCredits);
        }
        let mut output = Update::default();
        for chunk in bytes.chunks(usize::from(self.n1)) {
            self.emit(
                Control::Uih,
                self.dlci,
                true,
                chunk.to_vec(),
                None,
                &mut output,
            )?;
        }
        for _ in 0..count {
            self.tx.take()?;
        }
        Ok(output)
    }
    pub fn close(&mut self, now: u64) -> Result<Update, Error> {
        if let Err(error) = self.clock(now) {
            self.fail();
            return Err(error);
        }
        if self.stage != Stage::Open {
            return Err(Error::State);
        }
        let mut output = Update::default();
        self.request(
            Stage::ClosingDlc,
            Control::Disc,
            self.dlci,
            now,
            &mut output,
        )?;
        Ok(output)
    }
}

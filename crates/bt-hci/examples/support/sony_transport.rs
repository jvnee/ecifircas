//! Optional Sony controls share the authenticated ACL; media always owns pacing.
use bt_hci::{rfcomm_client, sdp, sony};
use bt_l2cap::{Channel, Frame};
use std::collections::VecDeque;

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub struct Request {
    pub revision: u64,
    pub mode: Option<sony::NoiseMode>,
}

impl Request {
    pub fn parse(text: &str) -> Option<Self> {
        if text.len() > 64 {
            return None;
        }
        let mut fields = text.split_whitespace();
        let revision = fields.next()?;
        if revision.len() != 16 || !revision.bytes().all(|b| b.is_ascii_hexdigit()) {
            return None;
        }
        let revision = u64::from_str_radix(revision, 16).ok()?;
        if revision == 0 {
            return None;
        }
        let mode = match fields.next()? {
            "read" => None,
            "0" => Some(sony::NoiseMode::Off),
            "1" => Some(sony::NoiseMode::Anc),
            "2" => Some(sony::NoiseMode::Ambient),
            _ => return None,
        };
        if fields.next().is_some() {
            return None;
        }
        Some(Self { revision, mode })
    }
}

pub struct Controls {
    confirmed_once: bool,
    sdp_channel: Channel,
    rfcomm_channel: Option<Channel>,
    discovery: sdp::Client,
    discovery_started: bool,
    rfcomm: Option<rfcomm_client::Client>,
    server: Option<u8>,
    sony: sony::Client,
    sony_outgoing: VecDeque<Vec<u8>>,
    outgoing: VecDeque<Vec<u8>>,
    incoming: VecDeque<(u64, Vec<u8>)>,
    arrival: u64,
    request_fence: u64,
    eligible: bool,
    pending: Option<Request>,
    active: Option<Request>,
    last_revision: u64,
    opening_deadline: u64,
    failed: bool,
}

impl Controls {
    pub fn new(now: u64) -> Result<Self, String> {
        let mut channel = Channel::new(sdp::PSM, 0x44, 672, 80).map_err(error)?;
        let first = channel.connect().map_err(error)?;
        println!("ECIFIRCAS_SONY_STAGE sdp-connect");
        Ok(Self {
            confirmed_once: false,
            sdp_channel: channel,
            rfcomm_channel: None,
            discovery: sdp::Client::new(1),
            discovery_started: false,
            rfcomm: None,
            server: None,
            sony: sony::Client::new(),
            sony_outgoing: VecDeque::new(),
            outgoing: VecDeque::from([first]),
            incoming: VecDeque::new(),
            arrival: 0,
            request_fence: 0,
            eligible: true,
            pending: None,
            active: None,
            last_revision: 0,
            opening_deadline: now.saturating_add(20_000),
            failed: false,
        })
    }
    pub fn take_outgoing(&mut self) -> Option<Vec<u8>> {
        self.outgoing.pop_front()
    }
    pub fn confirmed_once(&self) -> bool {
        self.confirmed_once
    }
    pub fn put_back(&mut self, frame: Vec<u8>) {
        self.outgoing.push_front(frame);
    }
    fn queue(&mut self, frame: Vec<u8>) -> Result<(), String> {
        if self.outgoing.len() >= 16 || frame.len() > 676 {
            return Err("Headphone control queue exceeded its limit.".into());
        }
        self.outgoing.push_back(frame);
        Ok(())
    }
    pub fn poll(&mut self, now: u64, request: Option<Request>) -> Result<(), String> {
        if let Some(request) = request.filter(|r| r.revision != self.last_revision) {
            self.last_revision = request.revision;
            if self.failed {
                unavailable(request);
                return Ok(());
            }
            self.pending = Some(request);
        }
        if self.failed {
            return Ok(());
        }
        if !self.rfcomm.as_ref().is_some_and(|r| r.is_open()) && now >= self.opening_deadline {
            return Err("Headphone control discovery timed out.".into());
        }
        if !self.outgoing.is_empty()
            && (self
                .sony
                .next_deadline()
                .is_some_and(|deadline| now >= deadline)
                || self
                    .rfcomm
                    .as_ref()
                    .and_then(|client| client.next_deadline())
                    .is_some_and(|deadline| now >= deadline))
        {
            return Err("Headphone control transmission timed out.".into());
        }
        // Complete each wire update before processing another protocol input.
        // In particular a peer cannot spend credits we have not sent yet.
        if !self.outgoing.is_empty() {
            return Ok(());
        }
        if let Some((arrival, packet)) = self.incoming.pop_front() {
            self.eligible = arrival > self.request_fence;
            self.process(&packet, now)?;
            if !self.outgoing.is_empty() {
                return Ok(());
            }
        }
        if self.rfcomm.is_some() {
            let update = self.rfcomm.as_mut().unwrap().poll(now).map_err(error)?;
            self.rfcomm_update(update, now)?;
            if !self.outgoing.is_empty() {
                return Ok(());
            }
        }
        if self.rfcomm.as_ref().is_some_and(|r| r.is_open()) {
            let update = self.sony.poll(now).map_err(error)?;
            self.sony_update(update, now)?;
            if !self.sony.is_busy() && self.active.is_none() {
                if let Some(request) = self.pending.take() {
                    self.active = Some(request);
                    let update = match request.mode {
                        Some(mode) => self.sony.set(mode, now),
                        None => self.sony.read(now),
                    }
                    .map_err(error)?;
                    self.sony_update(update, now)?;
                }
            }
        }
        Ok(())
    }
    pub fn receive(&mut self, packet: &[u8], _now: u64) -> Result<bool, String> {
        let frame = Frame::parse(packet).map_err(error)?;
        if self.failed {
            return Ok(matches!(frame.cid, 0x44 | 0x45));
        }
        if matches!(frame.cid, 1 | 0x44 | 0x45) {
            if self.incoming.len() >= 16 {
                return Err("Headphone control input queue exceeded its limit.".into());
            }
            self.arrival = self
                .arrival
                .checked_add(1)
                .ok_or("Headphone control counter overflow")?;
            self.incoming.push_back((self.arrival, packet.to_vec()));
        }
        Ok(matches!(frame.cid, 0x44 | 0x45))
    }
    fn process(&mut self, packet: &[u8], now: u64) -> Result<bool, String> {
        let frame = Frame::parse(packet).map_err(error)?;
        if frame.cid == 1 {
            for reply in self
                .sdp_channel
                .on_additional_signalling(packet)
                .map_err(error)?
            {
                self.queue(reply)?;
            }
            if let Some(channel) = &mut self.rfcomm_channel {
                let replies = channel.on_additional_signalling(packet).map_err(error)?;
                for reply in replies {
                    self.queue(reply)?;
                }
            }
            if self.failed {
                return Ok(false);
            }
            if self.sdp_channel.is_open() && !self.discovery_started {
                println!("ECIFIRCAS_SONY_STAGE sdp-search");
                self.discovery_started = true;
                let request = self.discovery.request().map_err(error)?;
                self.queue(self.sdp_channel.send(&request).map_err(error)?)?;
            }
            if self.rfcomm.is_none() {
                if let Some(channel) = self.rfcomm_channel.as_ref().filter(|c| c.is_open()) {
                    let mtu = channel.remote_mtu().ok_or("Missing RFCOMM MTU")?.min(672);
                    let server = self.server_channel()?;
                    let (client, update) =
                        rfcomm_client::Client::new(server, mtu, now).map_err(error)?;
                    self.rfcomm = Some(client);
                    println!("ECIFIRCAS_SONY_STAGE rfcomm-handshake");
                    self.rfcomm_update(update, now)?;
                }
            }
            return Ok(false);
        }
        if self.failed {
            return Ok(matches!(frame.cid, 0x44 | 0x45));
        }
        if frame.cid == 0x44 {
            let bytes = self.sdp_channel.receive(packet).map_err(error)?;
            match self.discovery.on_response(bytes).map_err(error)? {
                sdp::Progress::Continue => {
                    println!("ECIFIRCAS_SONY_STAGE sdp-continue");
                    let request = self.discovery.request().map_err(error)?;
                    self.queue(self.sdp_channel.send(&request).map_err(error)?)?;
                }
                sdp::Progress::Complete(Some(server)) => {
                    println!("ECIFIRCAS_SONY_STAGE rfcomm-connect");
                    self.server = Some(server);
                    let mut channel = Channel::new(3, 0x45, 672, 96).map_err(error)?;
                    self.queue(channel.connect().map_err(error)?)?;
                    self.rfcomm_channel = Some(channel);
                }
                sdp::Progress::Complete(None) => {
                    return Err("Sony controls are not advertised by these headphones.".into());
                }
            }
            return Ok(true);
        }
        if frame.cid == 0x45 {
            let bytes = self
                .rfcomm_channel
                .as_ref()
                .ok_or("Unexpected headphone control channel")?
                .receive(packet)
                .map_err(error)?;
            let update = self
                .rfcomm
                .as_mut()
                .ok_or("RFCOMM is not initialized")?
                .receive(bytes, now)
                .map_err(error)?;
            self.rfcomm_update(update, now)?;
            return Ok(true);
        }
        Ok(false)
    }
    fn rfcomm_update(&mut self, update: rfcomm_client::Update, now: u64) -> Result<(), String> {
        if update.opened {
            println!("ECIFIRCAS_SONY_STAGE rfcomm-open");
        }
        for bytes in update.outbound {
            self.queue(
                self.rfcomm_channel
                    .as_ref()
                    .ok_or("Missing RFCOMM channel")?
                    .send(&bytes)
                    .map_err(error)?,
            )?;
        }
        if update.closed {
            return Err("Headphone control channel closed.".into());
        }
        if !update.data.is_empty() {
            // One RFCOMM receive batch must remain one Sony receive batch.
            // Trailing old replies cannot satisfy a request generated midway.
            let bytes = update.data.concat();
            let update = if self.eligible {
                self.sony.receive(&bytes, now)
            } else {
                self.sony.receive_unsolicited(&bytes, now)
            }
            .map_err(error)?;
            self.sony_update(update, now)?;
        }
        Ok(())
    }
    fn sony_update(&mut self, update: sony::Update, now: u64) -> Result<(), String> {
        if let Some(state) = update.confirmed {
            self.confirmed_once = true;
            if let Some(request) = self.active.take() {
                let mode = match state.mode {
                    sony::NoiseMode::Off => 0,
                    sony::NoiseMode::Anc => 1,
                    sony::NoiseMode::Ambient => 2,
                };
                println!(
                    "ECIFIRCAS_SONY {:016x} confirmed {mode} {}",
                    request.revision, state.level
                );
            }
        }
        for bytes in update.outbound {
            if sony::Decoder::default()
                .push(&bytes)
                .map_err(error)?
                .iter()
                .any(|frame| frame.kind == 0x0c)
            {
                self.request_fence = self.arrival;
            }
            if self.sony_outgoing.len() >= 16 {
                return Err("Headphone command queue exceeded its limit.".into());
            }
            self.sony_outgoing.push_back(bytes);
        }
        if self.outgoing.is_empty() {
            if let Some(bytes) = self.sony_outgoing.front() {
                let update = match self
                    .rfcomm
                    .as_mut()
                    .ok_or("Missing RFCOMM client")?
                    .send(bytes, now)
                {
                    Ok(update) => update,
                    Err(bt_hci::rfcomm_client::Error::NoCredits) => return Ok(()),
                    Err(e) => return Err(error(e)),
                };
                self.sony_outgoing.pop_front();
                self.rfcomm_update(update, now)?;
            }
        }
        Ok(())
    }
    fn server_channel(&self) -> Result<u8, String> {
        self.server.ok_or("Missing RFCOMM server channel".into())
    }
    pub fn disable(&mut self) {
        self.failed = true;
        self.outgoing.clear();
        self.sony_outgoing.clear();
        self.incoming.clear();
        if let Some(request) = self.active.take() {
            unavailable(request);
        }
        if let Some(request) = self.pending.take() {
            unavailable(request);
        }
        for channel in [&mut self.sdp_channel]
            .into_iter()
            .chain(self.rfcomm_channel.iter_mut())
        {
            if channel.is_open() {
                if let Ok(frame) = channel.disconnect() {
                    self.outgoing.push_back(frame);
                }
            }
        }
    }
}
fn unavailable(request: Request) {
    println!("ECIFIRCAS_SONY {:016x} unavailable", request.revision);
}
fn error<E: std::fmt::Debug>(value: E) -> String {
    format!("Headphone controls: {value:?}")
}

pub fn can_send_with_returned_credit(available: u16, frame_bytes: usize, acl_mtu: u16) -> bool {
    acl_mtu > 0
        && frame_bytes > 0
        && usize::from(available) >= frame_bytes.div_ceil(usize::from(acl_mtu.max(1)))
}

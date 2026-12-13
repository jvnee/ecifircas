//! Bounded SDP discovery for the Sony control service. No transport ownership.
//! Wire format: Bluetooth Core, Vol 3 Part B, sections 3 and 4.
//! https://www.bluetooth.com/specifications/specs/core-specification-6-0/

pub const PSM: u16 = 1;
pub const SONY_CONTROL_UUID: [u8; 16] = [
    0x95, 0x6c, 0x7b, 0x26, 0xd4, 0x9a, 0x4b, 0xa8, 0xb0, 0x3f, 0xb1, 0x7d, 0x39, 0x3c, 0xb6, 0xe2,
];
const RESPONSE_BYTES: u16 = 512;
const ATTRIBUTE_LIMIT: usize = 4096;
const ROUND_LIMIT: usize = 16;

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Error {
    State,
    Length,
    Limit,
    Transaction,
    Continuation,
    Element,
    Channel,
    Ambiguous,
    Server(u16),
}

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Progress {
    Continue,
    Complete(Option<u8>),
}

/// One outstanding request, at most 16 rounds and 4096 attribute bytes.
/// A malformed response terminates this discovery; create a fresh client to retry.
pub struct Client {
    transaction: u16,
    pending: bool,
    finished: bool,
    tokens: Vec<Vec<u8>>,
    attributes: Vec<u8>,
    rounds: usize,
}

impl Client {
    pub fn new(transaction: u16) -> Self {
        Self {
            transaction,
            pending: false,
            finished: false,
            tokens: Vec::new(),
            attributes: Vec::new(),
            rounds: 0,
        }
    }

    pub fn request(&mut self) -> Result<Vec<u8>, Error> {
        if self.pending || self.finished {
            return Err(Error::State);
        }
        if self.rounds >= ROUND_LIMIT {
            self.finished = true;
            return Err(Error::Limit);
        }
        let mut params = vec![0x35, 17, 0x1c];
        params.extend_from_slice(&SONY_CONTROL_UUID);
        params.extend_from_slice(&RESPONSE_BYTES.to_be_bytes());
        params.extend_from_slice(&[0x35, 3, 0x09, 0, 4]);
        let token = self.tokens.last().map_or(&[][..], Vec::as_slice);
        params.push(token.len() as u8);
        params.extend_from_slice(token);
        let mut pdu = vec![6];
        pdu.extend_from_slice(&self.transaction.to_be_bytes());
        pdu.extend_from_slice(&(params.len() as u16).to_be_bytes());
        pdu.extend(params);
        self.pending = true;
        self.rounds += 1;
        Ok(pdu)
    }

    pub fn on_response(&mut self, packet: &[u8]) -> Result<Progress, Error> {
        if !self.pending || self.finished {
            return Err(Error::State);
        }
        let result = self.response(packet);
        self.pending = false;
        if !matches!(result, Ok(Progress::Continue)) {
            self.finished = true;
        }
        if result.is_ok() {
            self.transaction = self.transaction.wrapping_add(1);
        }
        result
    }

    fn response(&mut self, packet: &[u8]) -> Result<Progress, Error> {
        if packet.len() < 5 {
            return Err(Error::Length);
        }
        if u16::from_be_bytes([packet[1], packet[2]]) != self.transaction {
            return Err(Error::Transaction);
        }
        let body = &packet[5..];
        if body.len() != usize::from(u16::from_be_bytes([packet[3], packet[4]])) {
            return Err(Error::Length);
        }
        if packet[0] == 1 {
            if body.len() != 2 {
                return Err(Error::Length);
            }
            return Err(Error::Server(u16::from_be_bytes([body[0], body[1]])));
        }
        if packet[0] != 7 || body.len() < 3 {
            return Err(Error::Length);
        }
        let count = usize::from(u16::from_be_bytes([body[0], body[1]]));
        if count > usize::from(RESPONSE_BYTES) || self.attributes.len() + count > ATTRIBUTE_LIMIT {
            return Err(Error::Limit);
        }
        let data = body.get(2..2 + count).ok_or(Error::Length)?;
        let continuation = body.get(2 + count..).ok_or(Error::Length)?;
        let token_length = usize::from(*continuation.first().ok_or(Error::Length)?);
        if token_length > 16 || continuation.len() != token_length + 1 {
            return Err(Error::Continuation);
        }
        let token = &continuation[1..];
        if !token.is_empty() {
            if count == 0 || self.tokens.iter().any(|prior| prior == token) {
                return Err(Error::Continuation);
            }
            if self.rounds >= ROUND_LIMIT {
                return Err(Error::Limit);
            }
            self.tokens.push(token.to_vec());
        }
        self.attributes.extend_from_slice(data);
        if token.is_empty() {
            Ok(Progress::Complete(rfcomm_channel(&self.attributes)?))
        } else {
            Ok(Progress::Continue)
        }
    }
}

#[derive(Clone, Copy)]
struct Element<'a> {
    kind: u8,
    value: &'a [u8],
}

fn element(input: &[u8]) -> Result<(Element<'_>, &[u8]), Error> {
    let (&header, rest) = input.split_first().ok_or(Error::Length)?;
    let kind = header >> 3;
    let size = header & 7;
    let (length, rest) = match (kind, size) {
        (0, 0) => (0, rest),
        (1 | 2, 0..=4) | (3, 1 | 2 | 4) | (5, 0) => (1usize << size, rest),
        (4 | 6 | 7 | 8, 5..=7) => {
            let width = 1usize << (size - 5);
            let bytes = rest.get(..width).ok_or(Error::Length)?;
            let length = bytes.iter().fold(0usize, |n, b| (n << 8) | usize::from(*b));
            (length, &rest[width..])
        }
        _ => return Err(Error::Element),
    };
    let value = rest.get(..length).ok_or(Error::Length)?;
    if kind == 5 && value[0] > 1 {
        return Err(Error::Element);
    }
    Ok((Element { kind, value }, &rest[length..]))
}

fn validate(mut bytes: &[u8], depth: usize, budget: &mut usize) -> Result<(), Error> {
    if depth > 12 {
        return Err(Error::Limit);
    }
    while !bytes.is_empty() {
        *budget = budget.checked_sub(1).ok_or(Error::Limit)?;
        let (item, tail) = element(bytes)?;
        if matches!(item.kind, 6 | 7) {
            validate(item.value, depth + 1, budget)?;
        }
        bytes = tail;
    }
    Ok(())
}

fn sequence(item: Element<'_>) -> Result<&[u8], Error> {
    if item.kind != 6 {
        return Err(Error::Element);
    }
    Ok(item.value)
}

fn uuid_is(item: Element<'_>, uuid: u16) -> bool {
    if item.kind != 3 {
        return false;
    }
    match item.value {
        [a, b] => u16::from_be_bytes([*a, *b]) == uuid,
        [0, 0, a, b] => u16::from_be_bytes([*a, *b]) == uuid,
        [
            0,
            0,
            a,
            b,
            0,
            0,
            0x10,
            0,
            0x80,
            0,
            0,
            0x80,
            0x5f,
            0x9b,
            0x34,
            0xfb,
        ] => u16::from_be_bytes([*a, *b]) == uuid,
        _ => false,
    }
}

fn protocol_channel(item: Element<'_>) -> Result<Option<u8>, Error> {
    let mut descriptors = sequence(item)?;
    let mut l2cap = false;
    let mut channel = None;
    while !descriptors.is_empty() {
        let (descriptor, tail) = element(descriptors)?;
        descriptors = tail;
        let (protocol, params) = element(sequence(descriptor)?)?;
        if uuid_is(protocol, 0x0100) {
            l2cap = true;
        }
        if uuid_is(protocol, 3) {
            if !l2cap || channel.is_some() {
                return Err(Error::Element);
            }
            let (number, tail) = element(params)?;
            let [value @ 1..=30] = number.value else {
                return Err(Error::Channel);
            };
            if number.kind != 1 || !tail.is_empty() {
                return Err(Error::Channel);
            }
            channel = Some(*value);
        }
    }
    Ok(channel)
}

/// Inspect complete ServiceSearchAttribute attribute lists. Never scans arbitrary
/// bytes for UUIDs: only attribute 0x0004's ordered protocol descriptors qualify.
pub fn rfcomm_channel(bytes: &[u8]) -> Result<Option<u8>, Error> {
    if bytes.len() > ATTRIBUTE_LIMIT {
        return Err(Error::Limit);
    }
    validate(bytes, 0, &mut 512)?;
    let (root, tail) = element(bytes)?;
    if !tail.is_empty() {
        return Err(Error::Element);
    }
    let mut records = sequence(root)?;
    let mut result = None;
    while !records.is_empty() {
        let (record, tail) = element(records)?;
        records = tail;
        let mut attributes = sequence(record)?;
        let mut seen_protocols = false;
        while !attributes.is_empty() {
            let (id, tail) = element(attributes)?;
            let (value, tail) = element(tail)?;
            attributes = tail;
            if id.kind != 1 || id.value.len() != 2 {
                return Err(Error::Element);
            }
            if id.value == [0, 4] {
                if seen_protocols {
                    return Err(Error::Element);
                }
                seen_protocols = true;
                if let Some(channel) = protocol_channel(value)? {
                    if result.is_some_and(|prior| prior != channel) {
                        return Err(Error::Ambiguous);
                    }
                    result = Some(channel);
                }
            }
        }
    }
    Ok(result)
}

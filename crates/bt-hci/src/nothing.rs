//! Bounded Nothing/CMF control framing, independent of Bluetooth transport.
//! Requests cover header and payload in their CRC; replies cover only payload.
pub const READ_MODEL: u16 = 0xc01c;
pub const READ_NOISE: u16 = 0xc01e;
pub const SET_NOISE: u16 = 0xf00f;
pub const MAX_PAYLOAD: usize = 512;

pub fn crc(bytes: &[u8]) -> u16 {
    let mut crc = 0xffff;
    for &byte in bytes {
        crc ^= u16::from(byte);
        for _ in 0..8 {
            crc = if crc & 1 != 0 {
                (crc >> 1) ^ 0xa001
            } else {
                crc >> 1
            };
        }
    }
    crc
}
pub fn request(command: u16, sequence: u8, payload: &[u8]) -> Option<Vec<u8>> {
    if !matches!(command, READ_MODEL | READ_NOISE | SET_NOISE) || payload.len() > MAX_PAYLOAD {
        return None;
    }
    let mut frame = vec![0x55, 0x60, 1];
    frame.extend(command.to_le_bytes());
    frame.extend((payload.len() as u16).to_le_bytes());
    frame.push(sequence);
    frame.extend(payload);
    frame.extend(crc(&frame).to_le_bytes());
    Some(frame)
}
#[derive(Debug, PartialEq)]
pub struct Reply {
    pub command: u16,
    pub sequence: u8,
    pub payload: Vec<u8>,
}
pub fn reply(frame: &[u8]) -> Option<Reply> {
    if frame.len() < 8 || frame[0] != 0x55 {
        return None;
    }
    let control = u16::from_le_bytes([frame[1], frame[2]]);
    if !matches!(control, 0x0100 | 0x0160) {
        return None;
    }
    let length = usize::from(u16::from_le_bytes([frame[5], frame[6]]));
    let checksum = if control & 0x20 != 0 { 2 } else { 0 };
    if length > MAX_PAYLOAD || frame.len() != 8 + length + checksum {
        return None;
    }
    let payload = &frame[8..8 + length];
    if checksum != 0 && crc(payload) != u16::from_le_bytes(frame[8 + length..].try_into().ok()?) {
        return None;
    }
    Some(Reply {
        command: u16::from_le_bytes([frame[3], frame[4]]),
        sequence: frame[7],
        payload: payload.to_vec(),
    })
}
pub fn noise_payload(mode: u8) -> Option<[u8; 3]> {
    Some([
        1,
        match mode {
            0 => 5,
            1 => 1,
            2 => 7,
            _ => return None,
        },
        0,
    ])
}
pub fn noise_mode(payload: &[u8]) -> Option<u8> {
    if payload.is_empty() || payload.len() % 3 != 0 {
        return None;
    }
    let mut result = None;
    for group in payload.chunks_exact(3) {
        let mode = match group[1] {
            1..=4 => 1,
            5 => 0,
            7 => 2,
            _ => return None,
        };
        if result.is_some_and(|previous| previous != mode) {
            return None;
        }
        result = Some(mode);
    }
    result
}
pub fn cmf_pro_2(model: &[u8]) -> bool {
    let model = model.strip_suffix(&[0]).unwrap_or(model);
    matches!(model, b"B172" | b"B187" | b"espeon" | b"CMF Buds Pro 2")
}

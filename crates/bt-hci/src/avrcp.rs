//! Bounded AVRCP target commands over single-packet AVCTP (AVRCP 1.6.3 §4.4).
//! Only an explicit media-key allowlist can produce an operating-system action.

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Action {
    PlayPause,
    Stop,
    Next,
    Previous,
}

pub struct Update {
    pub response: Option<Vec<u8>>,
    pub action: Option<Action>,
}

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Error {
    Length,
    UnsupportedPacket,
    Command,
}

#[derive(Default)]
pub struct Target {
    pressed: Option<(u8, u64)>,
}

impl Target {
    pub fn receive(&mut self, bytes: &[u8], now_ms: u64) -> Result<Update, Error> {
        let [header, pid_hi, pid_lo, avc @ ..] = bytes else {
            return Err(Error::Length);
        };
        if bytes.len() > 512 {
            return Err(Error::Length);
        }
        if header & 0x0c != 0 {
            return Err(Error::UnsupportedPacket);
        }
        let mut update = Update {
            response: None,
            action: None,
        };
        // Never answer responses, including invalid-profile responses.
        if header & 2 != 0 {
            return Ok(update);
        }
        if header & 1 != 0 {
            return Err(Error::Command);
        }
        if [*pid_hi, *pid_lo] != [0x11, 0x0e] {
            update.response = Some(vec![header | 3, *pid_hi, *pid_lo]);
            return Ok(update);
        }
        let [ctype, subunit, opcode, operands @ ..] = avc else {
            return Err(Error::Length);
        };
        if ctype & 0xf0 != 0 {
            return Err(Error::Command);
        }
        let mut response = vec![header | 2, 0x11, 0x0e, 8, *subunit, *opcode];
        match (*ctype, *subunit, *opcode, operands) {
            (0, 0x48, 0x7c, [operation, 0]) => {
                let key = operation & 0x7f;
                let action = match key {
                    0x44 | 0x46 => Some(Action::PlayPause),
                    0x45 => Some(Action::Stop),
                    0x4b => Some(Action::Next),
                    0x4c => Some(Action::Previous),
                    _ => None,
                };
                if action.is_some() {
                    response[3] = 9; // Accepted, echo the operation and state.
                    if operation & 0x80 != 0 {
                        if self.pressed.is_some_and(|(held, _)| held == key) {
                            self.pressed = None;
                        }
                    } else if !self.pressed.is_some_and(|(held, since)| {
                        held == key && now_ms.saturating_sub(since) < 2000
                    }) {
                        self.pressed = Some((key, now_ms));
                        update.action = action;
                    }
                }
                response.extend_from_slice(operands);
            }
            (_, _, 0x7c, _) => return Err(Error::Command),
            (1, 0xff, 0x30, [0xff, 0xff, 0xff, 0xff, 0xff]) => {
                response[3] = 12; // Stable unit information; no company identifier.
                response.extend_from_slice(&[7, 0x48, 0xff, 0xff, 0xff]);
            }
            (1, 0xff, 0x31, [7, 0xff, 0xff, 0xff, 0xff]) => {
                response[3] = 12;
                response.extend_from_slice(&[7, 0x48, 0xff, 0xff, 0xff]);
            }
            (1, 0x48, 0, [0, 0x19, 0x58, 0x10, 0, 0, 1, capability])
                if matches!(capability, 2 | 3) =>
            {
                response[3] = 12;
                let values: &[u8] = if *capability == 2 {
                    &[2, 1, 0, 0x19, 0x58]
                } else {
                    &[3, 0] // No event subscriptions are advertised yet.
                };
                response.extend_from_slice(&[0, 0x19, 0x58, 0x10, 0, 0, values.len() as u8]);
                response.extend_from_slice(values);
            }
            _ => response.extend_from_slice(operands), // Not implemented.
        }
        update.response = Some(response);
        Ok(update)
    }
}

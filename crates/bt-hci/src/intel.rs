//! Read-only Intel firmware qualification. No patch download or vendor reset.
use crate::{EventError, parse_command_complete};

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Query {
    Legacy,
    Tlv,
}
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Hardware {
    Legacy { variant: u8, revision: u8 },
    Tlv(u32),
}
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub struct Firmware {
    pub hardware: Hardware,
    pub operational: bool,
}
#[derive(Debug, Eq, PartialEq)]
pub enum Error {
    Event(EventError),
    Format,
    Hardware,
}

pub fn parse(packet: &[u8], query: Query) -> Result<Firmware, Error> {
    let event = parse_command_complete(packet).map_err(Error::Event)?;
    if event.opcode != 0xfc05 {
        return Err(Error::Event(EventError::Opcode(event.opcode)));
    }
    let (&status, data) = event.parameters.split_first().ok_or(Error::Format)?;
    if status != 0 {
        return Err(Error::Event(EventError::Status(status)));
    }
    match query {
        Query::Legacy => {
            if data.len() != 9 {
                return Err(Error::Format);
            }
            if data[0] != 0x37 || !matches!(data[1], 0x11..=0x14) {
                return Err(Error::Hardware);
            }
            let operational = match data[3] {
                0x23 => true,
                0x06 => false,
                _ => return Err(Error::Format),
            };
            Ok(Firmware {
                hardware: Hardware::Legacy {
                    variant: data[1],
                    revision: data[2],
                },
                operational,
            })
        }
        Query::Tlv => {
            let (mut identity, mut image) = (None, None);
            let mut fields = data;
            while !fields.is_empty() {
                let [kind, len, tail @ ..] = fields else {
                    return Err(Error::Format);
                };
                if tail.len() < usize::from(*len) {
                    return Err(Error::Format);
                }
                let (value, next) = tail.split_at(usize::from(*len));
                fields = next;
                match *kind {
                    0x12 => {
                        if identity.is_some() || value.len() != 4 {
                            return Err(Error::Format);
                        }
                        identity = Some(u32::from_le_bytes(
                            value.try_into().map_err(|_| Error::Format)?,
                        ));
                    }
                    0x1c => {
                        if image.is_some() || value.len() != 1 {
                            return Err(Error::Format);
                        }
                        image = Some(value[0]);
                    }
                    _ => (),
                }
            }
            let id = identity.ok_or(Error::Format)?;
            if (id >> 8) & 0xff != 0x37 || !matches!((id >> 16) & 0x3f, 0x17..=0x19) {
                return Err(Error::Hardware);
            }
            let operational = match image.ok_or(Error::Format)? {
                3 => true,
                1 | 2 => false,
                _ => return Err(Error::Format),
            };
            Ok(Firmware {
                hardware: Hardware::Tlv(id),
                operational,
            })
        }
    }
}

//! Validate the complete standard HCI interface before sending commands.
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Kind {
    Interrupt,
    Bulk,
    Other,
}
#[derive(Clone, Copy, Debug)]
pub struct Endpoint {
    pub kind: Kind,
    pub address: u8,
    pub packet_size: u16,
}
pub fn validate(
    number: u8,
    alternate: u8,
    class: [u8; 3],
    endpoints: &[Endpoint],
) -> Result<(), &'static str> {
    if number != 0 || alternate != 0 || class != [0xe0, 1, 1] {
        return Err(
            "USB takeover requires the primary standard Bluetooth HCI interface (0, E0/01/01).",
        );
    }
    let (mut events, mut input, mut output) = (0, 0, 0);
    let mut seen = [false; 256];
    for endpoint in endpoints {
        if endpoint.address & 0x0f == 0
            || endpoint.address & 0x70 != 0
            || endpoint.packet_size == 0
            || endpoint.packet_size > 1024
            || seen[usize::from(endpoint.address)]
        {
            return Err("Invalid or duplicated Bluetooth endpoint descriptor.");
        }
        seen[usize::from(endpoint.address)] = true;
        match (endpoint.kind, endpoint.address & 0x80 != 0) {
            (Kind::Interrupt, true) if endpoint.packet_size >= 2 => events += 1,
            (Kind::Bulk, true) if endpoint.packet_size >= 4 => input += 1,
            (Kind::Bulk, false) if endpoint.packet_size >= 4 => output += 1,
            _ => return Err("Unexpected endpoint layout on the primary Bluetooth HCI interface."),
        }
    }
    if (events, input, output) != (1, 1, 1) {
        return Err("Bluetooth HCI requires one event IN, ACL IN and ACL OUT endpoint.");
    }
    Ok(())
}

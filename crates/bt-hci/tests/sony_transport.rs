#[path = "../examples/support/sony_transport.rs"]
mod sony_transport;

use bt_hci::{
    rfcomm::{self, Control, CreditMode, Frame as RfFrame, Msc, Pn},
    sony,
};
use bt_l2cap::{Frame, encode_frame};
use sony_transport::{Controls, Request};

struct Peer {
    controls: Controls,
    now: u64,
}
impl Peer {
    fn new() -> Self {
        let mut controls = Controls::new(0).unwrap();
        controls
            .poll(
                0,
                Some(Request {
                    revision: 1,
                    mode: Some(sony::NoiseMode::Off),
                }),
            )
            .unwrap();
        let first = controls.take_outgoing().unwrap();
        assert_eq!(Frame::parse(&first).unwrap().cid, 1);
        Self { controls, now: 0 }
    }
    fn drain(&mut self) -> Vec<Vec<u8>> {
        let mut packets = Vec::new();
        while let Some(packet) = self.controls.take_outgoing() {
            packets.push(packet);
        }
        packets
    }
    fn tick(&mut self) -> Vec<Vec<u8>> {
        self.now += 1;
        self.controls.poll(self.now, None).unwrap();
        self.drain()
    }
    fn input(&mut self, cid: u16, payload: &[u8]) -> Vec<Vec<u8>> {
        self.now += 1;
        self.controls
            .receive(&encode_frame(cid, payload).unwrap(), self.now)
            .unwrap();
        self.controls.poll(self.now, None).unwrap();
        self.drain()
    }
    fn l2cap_open(&mut self, local: u8, remote: u8, id: u8) -> Vec<Vec<u8>> {
        let config = self.input(1, &[3, id, 8, 0, remote, 0, local, 0, 0, 0, 0, 0]);
        assert_eq!(Frame::parse(&config[0]).unwrap().payload[0], 4);
        self.input(
            1,
            &[
                4,
                210,
                4,
                0,
                local,
                0,
                0,
                0,
                5,
                id + 1,
                6,
                0,
                local,
                0,
                0,
                0,
                0,
                0,
            ],
        )
    }
    fn rf(&mut self, frames: &[Vec<u8>]) -> Vec<Vec<u8>> {
        self.input(0x45, &frames.concat())
    }
    fn ready() -> (Self, Vec<Vec<u8>>) {
        let mut peer = Self::new();
        let sdp = peer.l2cap_open(0x44, 0x64, 80);
        assert!(
            sdp.iter()
                .any(|packet| Frame::parse(packet).unwrap().cid == 0x64)
        );
        let attributes = [
            0x35, 19, 0x35, 17, 9, 0, 4, 0x35, 12, 0x35, 3, 0x19, 1, 0, 0x35, 5, 0x19, 0, 3, 8, 7,
        ];
        let mut response = vec![7, 0, 1, 0, 24, 0, 21];
        response.extend(attributes);
        response.push(0);
        peer.input(0x44, &response);
        let mux = peer.l2cap_open(0x45, 0x65, 96);
        assert!(
            mux.iter()
                .any(|packet| Frame::parse(packet).unwrap().cid == 0x65)
        );
        peer.rf(&[rf(Control::Ua, 0, vec![])]);
        let pn = Pn {
            dlci: 14,
            credit_mode: CreditMode::Response,
            priority: 7,
            max_frame_size: 100,
            initial_credits: 7,
        };
        peer.rf(&[rf(
            Control::Uih,
            0,
            pn.message(false).unwrap().encode().unwrap(),
        )]);
        peer.rf(&[rf(Control::Ua, 14, vec![])]);
        let msc = Msc {
            dlci: 14,
            signals: 0x8d,
            break_signal: None,
        };
        peer.rf(&[
            rf(
                Control::Uih,
                0,
                msc.message(false).unwrap().encode().unwrap(),
            ),
            rf(
                Control::Uih,
                0,
                msc.message(true).unwrap().encode().unwrap(),
            ),
        ]);
        let initial = peer.tick();
        (peer, initial)
    }
}
fn rf(control: Control, dlci: u8, payload: Vec<u8>) -> Vec<u8> {
    RfFrame {
        control,
        dlci,
        cr: control == Control::Ua,
        pf: control != Control::Uih,
        credits: None,
        payload,
    }
    .encode(512)
    .unwrap()
}
fn sony_frame(kind: u8, sequence: u8, payload: &[u8]) -> Vec<u8> {
    sony::Frame {
        kind,
        sequence,
        payload: payload.to_vec(),
    }
    .encode()
    .unwrap()
}
fn sony_payloads(packets: &[Vec<u8>]) -> Vec<Vec<u8>> {
    let mut sony = sony::Decoder::default();
    packets
        .iter()
        .filter_map(|packet| {
            let frame = Frame::parse(packet).unwrap();
            (frame.cid == 0x65).then_some(frame.payload)
        })
        .flat_map(|bytes| {
            rfcomm::Decoder::new(512, true)
                .unwrap()
                .push(bytes)
                .unwrap()
        })
        .filter(|frame| frame.dlci == 14)
        .flat_map(|frame| sony.push(&frame.payload).unwrap())
        .filter(|frame| frame.kind == 0x0c)
        .map(|frame| frame.payload)
        .collect()
}

#[test]
fn bounded_request_parsing_and_optional_failure_cleanup() {
    assert!(
        sony_transport::can_send_with_returned_credit(1, 80, 679),
        "One-at-a-time controller credits must not starve controls."
    );
    assert!(!sony_transport::can_send_with_returned_credit(0, 80, 679));
    assert!(!sony_transport::can_send_with_returned_credit(1, 680, 679));
    assert!(sony_transport::can_send_with_returned_credit(2, 680, 679));
    assert!(!sony_transport::can_send_with_returned_credit(2, 80, 0));
    assert!(Request::parse("0000000000000001 read").is_some());
    for value in [
        "0 read",
        "0000000000000000 read",
        "0000000000000001 3",
        "0000000000000001 read extra",
    ] {
        assert!(Request::parse(value).is_none());
    }
    let mut peer = Peer::new();
    peer.controls.disable();
    assert!(
        peer.controls
            .receive(&encode_frame(0x44, &[0]).unwrap(), 1)
            .unwrap()
    );
    peer.controls
        .poll(
            1,
            Some(Request {
                revision: 2,
                mode: None,
            }),
        )
        .unwrap();
}

#[test]
fn blocked_outgoing_discovery_has_a_finite_deadline() {
    let mut controls = Controls::new(0).unwrap();
    let frame = controls.take_outgoing().unwrap();
    controls.put_back(frame);
    assert!(
        controls
            .poll(
                20_000,
                Some(Request {
                    revision: 1,
                    mode: None
                })
            )
            .is_err()
    );
}

fn settle(peer: &mut Peer, mut packets: Vec<Vec<u8>>) -> Vec<Vec<u8>> {
    for _ in 0..8 {
        packets.extend(peer.tick());
    }
    packets
}
fn request_frame(packets: &[Vec<u8>]) -> sony::Frame {
    let mut sony = sony::Decoder::default();
    packets
        .iter()
        .filter_map(|packet| {
            let frame = Frame::parse(packet).unwrap();
            (frame.cid == 0x65).then_some(frame.payload)
        })
        .flat_map(|bytes| {
            rfcomm::Decoder::new(512, true)
                .unwrap()
                .push(bytes)
                .unwrap()
        })
        .filter(|frame| frame.dlci == 14)
        .flat_map(|frame| sony.push(&frame.payload).unwrap())
        .find(|frame| frame.kind == 0x0c)
        .expect("Sony request")
}
fn exchange(peer: &mut Peer, request: &sony::Frame, sequence: u8, reply: &[u8]) -> Vec<Vec<u8>> {
    let bytes = [
        sony_frame(1, 1 - request.sequence, &[]),
        sony_frame(0x0c, sequence, reply),
    ]
    .concat();
    let output = peer.rf(&[rf(Control::Uih, 14, bytes)]);
    settle(peer, output)
}

#[test]
fn legitimate_write_requires_separate_readback_before_next_request() {
    let (mut peer, initial) = Peer::ready();
    let init = request_frame(&initial);
    let packets = exchange(&mut peer, &init, 0, &[1, 0, 0, 0, 0, 0, 0, 0]);
    let probe = request_frame(&packets);
    assert_eq!(probe.payload, [0x66, 0x17]);
    let packets = exchange(&mut peer, &probe, 1, &[0x67, 0x17, 1, 1, 0, 1, 13]);
    let write = request_frame(&packets);
    assert_eq!(write.payload, [0x68, 0x17, 1, 0, 0, 1, 13]);
    let packets = peer.rf(&[rf(Control::Uih, 14, sony_frame(1, 1 - write.sequence, &[]))]);
    let packets = settle(&mut peer, packets);
    let readback = request_frame(&packets);
    assert_eq!(readback.payload, [0x66, 0x17]);
    let packets = exchange(&mut peer, &readback, 0, &[0x67, 0x17, 1, 0, 0, 1, 13]);
    assert!(peer.controls.confirmed_once());
    assert!(sony_payloads(&packets).is_empty());
    // The first write consumed the peer's seven initial transmit credits.
    // A real RFCOMM receiver must replenish them before another command.
    let grant = RfFrame {
        control: Control::Uih,
        dlci: 14,
        cr: false,
        pf: true,
        credits: Some(7),
        payload: vec![],
    }
    .encode(512)
    .unwrap();
    peer.rf(&[grant]);
    peer.now += 1;
    peer.controls
        .poll(
            peer.now,
            Some(Request {
                revision: 2,
                mode: None,
            }),
        )
        .unwrap();
    let packets = peer.drain();
    let packets = settle(&mut peer, packets);
    assert_eq!(request_frame(&packets).payload, [0x66, 0x17]);
}

#[test]
fn coalesced_rfcomm_data_cannot_preanswer_a_sony_request_not_yet_sent() {
    let (mut peer, initial) = Peer::ready();
    assert_eq!(sony_payloads(&initial), vec![vec![0, 0]]);
    // All four RFCOMM data frames arrived before the first Sony probe was sent.
    // Only the initialization exchange can finish in this received batch.
    let incoming = [
        sony_frame(1, 1, &[]),
        sony_frame(0x0c, 0, &[1, 0, 0, 0, 0, 0, 0, 0]),
        sony_frame(1, 0, &[]),
        sony_frame(0x0c, 1, &[0x67, 0x17, 1, 1, 0, 0, 10]),
    ]
    .map(|payload| rf(Control::Uih, 14, payload));
    let mut packets = peer.rf(&incoming);
    for _ in 0..10 {
        packets.extend(peer.tick());
    }
    let commands = sony_payloads(&packets);
    assert!(commands.iter().any(|payload| payload == &[0x66, 0x17]));
    assert!(
        !commands
            .iter()
            .any(|payload| payload.first() == Some(&0x68)),
        "stale probe reply triggered an unrequested write before the probe reached the wire: {commands:?}"
    );
}

#[test]
fn separately_queued_packets_cannot_answer_a_request_created_after_their_arrival() {
    let (mut peer, initial) = Peer::ready();
    assert_eq!(sony_payloads(&initial), vec![vec![0, 0]]);
    for bytes in [
        [
            sony_frame(1, 1, &[]),
            sony_frame(0x0c, 0, &[1, 0, 0, 0, 0, 0, 0, 0]),
        ]
        .concat(),
        [
            sony_frame(1, 0, &[]),
            sony_frame(0x0c, 1, &[0x67, 0x17, 1, 1, 0, 0, 10]),
        ]
        .concat(),
    ] {
        peer.controls
            .receive(
                &encode_frame(0x45, &rf(Control::Uih, 14, bytes)).unwrap(),
                peer.now,
            )
            .unwrap();
    }
    let mut packets = Vec::new();
    for _ in 0..16 {
        packets.extend(peer.tick());
    }
    let commands = sony_payloads(&packets);
    assert!(commands.iter().any(|command| command == &[0x66, 0x17]));
    assert!(
        !commands
            .iter()
            .any(|command| command.first() == Some(&0x68))
    );
}

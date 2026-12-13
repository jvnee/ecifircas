use bt_hci::rfcomm::{Control, CreditMode, Decoder, Frame, Msc, Pn};
use bt_hci::rfcomm_client::{Client, Error, Update};

fn frames(update: &Update) -> Vec<Frame> {
    update
        .outbound
        .iter()
        .flat_map(|bytes| Decoder::new(512, true).unwrap().push(bytes).unwrap())
        .collect()
}
fn peer(control: Control, dlci: u8, payload: Vec<u8>, credits: Option<u8>) -> Vec<u8> {
    Frame {
        dlci,
        cr: matches!(control, Control::Ua | Control::Dm),
        control,
        pf: control != Control::Uih || credits.is_some(),
        credits,
        payload,
    }
    .encode(512)
    .unwrap()
}
fn mcc(client: &mut Client, message: bt_hci::rfcomm::Mcc, now: u64) -> Update {
    client
        .receive(&peer(Control::Uih, 0, message.encode().unwrap(), None), now)
        .unwrap()
}
fn open() -> Client {
    let (mut client, initial) = Client::new(7, 672, 0).unwrap();
    assert_eq!(frames(&initial)[0].control, Control::Sabm);
    let pn = client
        .receive(&peer(Control::Ua, 0, vec![], None), 1)
        .unwrap();
    assert_eq!(frames(&pn)[0].payload[0], 0x83);
    let pn = Pn {
        dlci: 14,
        credit_mode: CreditMode::Response,
        priority: 7,
        max_frame_size: 100,
        initial_credits: 7,
    };
    let dlc = mcc(&mut client, pn.message(false).unwrap(), 2);
    assert_eq!(frames(&dlc)[0].dlci, 14);
    let msc = client
        .receive(&peer(Control::Ua, 14, vec![], None), 3)
        .unwrap();
    assert_eq!(frames(&msc)[0].payload[0], 0xe3);
    let signals = Msc {
        dlci: 14,
        signals: 0x8d,
        break_signal: None,
    };
    assert!(!mcc(&mut client, signals.message(false).unwrap(), 4).opened);
    let opened = mcc(&mut client, signals.message(true).unwrap(), 5);
    assert!(opened.opened);
    assert_eq!(frames(&opened)[0].payload[0], 0xe1);
    client
}

#[test]
fn initiator_handshake_and_segmentation_use_negotiated_n1_and_credits() {
    let mut client = open();
    assert!(client.is_open());
    let output = client.send(&[0x3e; 201], 6).unwrap();
    let packets = frames(&output);
    assert_eq!(
        packets
            .iter()
            .map(|frame| frame.payload.len())
            .collect::<Vec<_>>(),
        [100, 100, 1]
    );
    assert!(packets.iter().all(|frame| frame.cr && frame.dlci == 14));
    assert_eq!(client.send(&[0; 501], 6), Err(Error::NoCredits));
    assert_eq!(frames(&client.send(&[0; 400], 6).unwrap()).len(), 4);
    assert_eq!(client.send(&[1], 6), Err(Error::NoCredits));
    client
        .receive(&peer(Control::Uih, 14, vec![], Some(2)), 6)
        .unwrap();
    assert_eq!(frames(&client.send(&[1], 6).unwrap()).len(), 1);
}

#[test]
fn receive_replenishes_credits_without_spending_transmit_credits() {
    let mut client = open();
    for index in 0..4 {
        let update = client
            .receive(
                &peer(Control::Uih, 14, vec![index], None),
                6 + u64::from(index),
            )
            .unwrap();
        assert_eq!(update.data, vec![vec![index]]);
        if index == 3 {
            assert_eq!(frames(&update)[0].credits, Some(4));
        } else {
            assert!(update.outbound.is_empty());
        }
    }
    assert_eq!(frames(&client.send(&[0; 700], 10).unwrap()).len(), 7);
}

#[test]
fn closed_timeout_direction_and_wrong_dlci_fail_closed() {
    let (mut client, initial) = Client::new(7, 672, 0).unwrap();
    assert!(!initial.outbound.is_empty());
    assert_eq!(client.poll(20000), Err(Error::Timeout));
    assert!(!client.is_open());
    assert_eq!(client.poll(20001), Err(Error::State));
    let mut client = open();
    let update = client
        .receive(&peer(Control::Disc, 14, vec![], None), 6)
        .unwrap();
    assert!(update.closed);
    assert_eq!(frames(&update)[0].control, Control::Ua);
    assert_eq!(client.send(&[0], 6), Err(Error::State));
    let mut client = open();
    let mut wrong = peer(Control::Uih, 12, vec![1], None);
    assert_eq!(client.receive(&wrong, 6), Err(Error::Address));
    let mut client = open();
    wrong = peer(Control::Uih, 14, vec![1], None);
    wrong[0] |= 2;
    // Recompute FCS to isolate direction validation from framing.
    let last = wrong.len() - 1;
    wrong[last] = bt_hci::rfcomm::fcs(&wrong[..2]);
    assert_eq!(client.receive(&wrong, 6), Err(Error::Direction));
}

#[test]
fn unknown_mcc_is_answered_and_local_close_waits_for_acknowledgements() {
    let mut client = open();
    let unknown = bt_hci::rfcomm::Mcc {
        kind: 0x40,
        command: true,
        payload: vec![1],
    };
    assert_eq!(
        frames(&mcc(&mut client, unknown, 6))[0].payload,
        [0x11, 3, 0x43]
    );
    assert_eq!(frames(&client.close(7).unwrap())[0].control, Control::Disc);
    let mux = client
        .receive(&peer(Control::Ua, 14, vec![], None), 8)
        .unwrap();
    assert_eq!(frames(&mux)[0].dlci, 0);
    assert!(
        client
            .receive(&peer(Control::Ua, 0, vec![], None), 9)
            .unwrap()
            .closed
    );
}

#[test]
fn coalesced_input_cannot_spend_credits_before_grant_is_transmitted() {
    let mut client = open();
    let packet = peer(Control::Uih, 14, vec![1], None);
    assert_eq!(client.receive(&packet.repeat(8), 6), Err(Error::NoCredits));
    assert!(!client.is_open());
}

#[test]
fn fragmented_handshake_rejects_oversized_or_wrong_pn_and_stale_ua() {
    let (mut client, initial) = Client::new(7, 672, 0).unwrap();
    assert!(!initial.outbound.is_empty());
    let ua = peer(Control::Ua, 0, vec![], None);
    assert!(client.receive(&ua[..2], 1).unwrap().outbound.is_empty());
    let pn = client.receive(&ua[2..], 2).unwrap();
    assert!(!pn.outbound.is_empty());
    let response = Pn {
        dlci: 14,
        credit_mode: CreditMode::Response,
        priority: 7,
        max_frame_size: 513,
        initial_credits: 7,
    }
    .message(false)
    .unwrap();
    assert_eq!(
        client.receive(&peer(Control::Uih, 0, response.encode().unwrap(), None), 3),
        Err(Error::Negotiation)
    );
    let (mut client, _) = Client::new(7, 672, 0).unwrap();
    // An unsolicited DLC UA bundled with the mux UA cannot pre-acknowledge
    // a later DLC open which has not yet been emitted.
    let output = client
        .receive(&[ua, peer(Control::Ua, 14, vec![], None)].concat(), 1)
        .unwrap();
    assert_eq!(output.outbound.len(), 1);
    assert!(!client.is_open());
    assert_eq!(client.poll(20001), Err(Error::Timeout));
}

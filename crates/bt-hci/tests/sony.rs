use bt_hci::sony::{Client, Decoder, Error, Frame, NoiseMode, NoiseState};

fn response(sequence: u8, payload: &[u8]) -> Vec<u8> {
    Frame {
        kind: 0x0c,
        sequence,
        payload: payload.to_vec(),
    }
    .encode()
    .unwrap()
}
fn ack(sequence: u8) -> Vec<u8> {
    Frame {
        kind: 1,
        sequence,
        payload: vec![],
    }
    .encode()
    .unwrap()
}
fn decoded(bytes: &[u8]) -> Frame {
    Decoder::default().push(bytes).unwrap().remove(0)
}
fn answer(
    client: &mut Client,
    output: &[u8],
    rx: u8,
    payload: &[u8],
    now: u64,
) -> bt_hci::sony::Update {
    let sent = decoded(output);
    let bytes = [ack(1 - sent.sequence), response(rx, payload)].concat();
    client.receive(&bytes, now).unwrap()
}

#[test]
fn framing_split_escape_checksum_and_limits() {
    let frame = Frame {
        kind: 0x0c,
        sequence: 1,
        payload: vec![0x3c, 0x3d, 0x3e],
    };
    let bytes = frame.encode().unwrap();
    assert!(bytes.windows(2).any(|pair| pair == [0x3d, 0x2e]));
    for split in 0..bytes.len() {
        let mut decoder = Decoder::default();
        assert!(decoder.push(&bytes[..split]).unwrap().is_empty());
        assert_eq!(decoder.push(&bytes[split..]).unwrap(), vec![frame.clone()]);
    }
    let mut bad = bytes.clone();
    bad[1] ^= 1;
    assert_eq!(Decoder::default().push(&bad), Err(Error::Checksum));
    assert!(Decoder::default().push(&[0x3e, 0x3d, 0x20, 0x3c]).is_err());
    assert!(
        Frame {
            payload: vec![0; 1025],
            ..frame
        }
        .encode()
        .is_err()
    );
}

#[test]
fn read_initializes_and_correlates_ack_and_reply() {
    let mut client = Client::new();
    let start = client.read(0).unwrap();
    assert_eq!(decoded(&start.outbound[0]).payload, [0, 0]);
    let next = answer(
        &mut client,
        &start.outbound[0],
        0,
        &[1, 0, 0, 0, 0, 0, 0, 0],
        1,
    );
    assert_eq!(decoded(next.outbound.last().unwrap()).payload, [0x66, 0x17]);
    let request = next.outbound.last().unwrap();
    let wrong_ack = client.receive(&ack(decoded(request).sequence), 2).unwrap();
    assert!(wrong_ack.outbound.is_empty());
    let notification = client
        .receive(&response(1, &[0x69, 0x17, 1, 1, 0, 0, 10]), 3)
        .unwrap();
    assert!(notification.confirmed.is_none());
    let result = answer(&mut client, request, 0, &[0x67, 0x17, 1, 1, 0, 0, 10], 4);
    assert_eq!(result.confirmed.unwrap().mode, NoiseMode::Anc);
    assert!(!client.is_busy());
}

#[test]
fn set_preserves_parameters_and_requires_readback() {
    let mut client = Client::new();
    let start = client.set(NoiseMode::Ambient, 0).unwrap();
    let next = answer(
        &mut client,
        &start.outbound[0],
        0,
        &[1, 0, 0, 0, 0, 0, 0, 0],
        1,
    );
    let next = answer(
        &mut client,
        next.outbound.last().unwrap(),
        1,
        &[0x67, 0x17, 1, 1, 0, 1, 13],
        2,
    );
    assert!(next.confirmed.is_none());
    assert_eq!(
        decoded(next.outbound.last().unwrap()).payload,
        [0x68, 0x17, 1, 1, 1, 1, 13]
    );
    let next = client
        .receive(&ack(1 - decoded(next.outbound.last().unwrap()).sequence), 3)
        .unwrap();
    assert_eq!(decoded(next.outbound.last().unwrap()).payload, [0x66, 0x17]);
    let done = answer(
        &mut client,
        next.outbound.last().unwrap(),
        0,
        &[0x67, 0x17, 1, 1, 1, 1, 13],
        4,
    );
    assert_eq!(done.confirmed.unwrap().mode, NoiseMode::Ambient);
}

#[test]
fn probe_fallback_timeout_duplicate_and_stale_reply() {
    let mut client = Client::new();
    let start = client.read(0).unwrap();
    let next = answer(
        &mut client,
        &start.outbound[0],
        0,
        &[1, 0, 0, 0, 0, 0, 0, 0],
        1,
    );
    assert!(client.read(2).is_err());
    let fallback = client.poll(3501).unwrap();
    assert_eq!(decoded(&fallback.outbound[0]).payload, [0x66, 0x15]);
    // Old 0x17 replies cannot satisfy a pending 0x15 request.
    assert!(
        client
            .receive(&response(1, &[0x67, 0x17, 1, 1, 0, 0, 10]), 3502)
            .unwrap()
            .confirmed
            .is_none()
    );
    let done = answer(
        &mut client,
        &fallback.outbound[0],
        0,
        &[0x67, 0x15, 1, 0, 0, 5, 1, 20],
        3503,
    );
    assert_eq!(done.confirmed.unwrap().mode, NoiseMode::Off);
    let duplicate = client
        .receive(&response(0, &[0x67, 0x15, 1, 0, 0, 5, 1, 20]), 3504)
        .unwrap();
    assert!(duplicate.confirmed.is_none());
    assert_eq!(duplicate.outbound.len(), 1);
    assert!(next.confirmed.is_none());
    let next = client.read(4000).unwrap();
    assert_eq!(decoded(&next.outbound[0]).payload, [0x66, 0x17]);
    client.poll(7500).unwrap();
    assert_eq!(client.poll(11000), Err(Error::Timeout));
    assert!(!client.is_busy());
}

#[test]
fn invalid_state_and_unconfirmed_write_fail() {
    assert!(NoiseState::parse(&[0x67, 0x17, 1, 1, 0, 0, 21]).is_err());
    let mut client = Client::new();
    let start = client.set(NoiseMode::Off, 0).unwrap();
    let next = answer(
        &mut client,
        &start.outbound[0],
        0,
        &[1, 0, 0, 0, 0, 0, 0, 0],
        1,
    );
    let next = answer(
        &mut client,
        next.outbound.last().unwrap(),
        1,
        &[0x67, 0x17, 1, 1, 0, 0, 10],
        2,
    );
    let next = client
        .receive(&ack(1 - decoded(next.outbound.last().unwrap()).sequence), 3)
        .unwrap();
    let sent = decoded(next.outbound.last().unwrap());
    let result = client.receive(
        &[
            ack(1 - sent.sequence),
            response(0, &[0x67, 0x17, 1, 1, 0, 0, 10]),
        ]
        .concat(),
        4,
    );
    assert_eq!(result, Err(Error::Unconfirmed));
}

#[test]
fn response_before_ack_and_trailing_frames_do_not_advance_twice() {
    let mut client = Client::new();
    let start = client.read(0).unwrap();
    let reply = client
        .receive(&response(0, &[1, 0, 0, 0, 0, 0, 0, 0]), 1)
        .unwrap();
    assert_eq!(reply.outbound.len(), 1);
    assert_eq!(decoded(&reply.outbound[0]).kind, 1);
    let stale = response(1, &[0x67, 0x17, 1, 1, 0, 0, 10]);
    let next = client.receive(&[ack(1), stale].concat(), 2).unwrap();
    assert_eq!(decoded(next.outbound.last().unwrap()).payload, [0x66, 0x17]);
    assert!(next.confirmed.is_none());
    assert!(client.receive(&ack(0), 3).unwrap().confirmed.is_none());
    let done = client
        .receive(&response(0, &[0x67, 0x17, 1, 1, 0, 0, 10]), 4)
        .unwrap();
    assert!(done.confirmed.is_some());
    assert_eq!(decoded(&start.outbound[0]).sequence, 0);
}

#[test]
fn late_input_cannot_answer_fallback_before_it_is_sent() {
    let mut client = Client::new();
    let start = client.read(0).unwrap();
    let next = answer(
        &mut client,
        &start.outbound[0],
        0,
        &[1, 0, 0, 0, 0, 0, 0, 0],
        1,
    );
    let sent = decoded(next.outbound.last().unwrap());
    let late = client
        .receive(
            &[
                ack(1 - sent.sequence),
                response(1, &[0x67, 0x15, 1, 0, 0, 5, 1, 20]),
            ]
            .concat(),
            3501,
        )
        .unwrap();
    assert!(late.confirmed.is_none());
    assert_eq!(decoded(&late.outbound[0]).payload, [0x66, 0x15]);
    assert!(
        client
            .receive(&ack(1 - sent.sequence), 3502)
            .unwrap()
            .confirmed
            .is_none()
    );
    let done = client
        .receive(&response(0, &[0x67, 0x15, 1, 0, 0, 5, 1, 20]), 3503)
        .unwrap();
    assert!(done.confirmed.is_some());
}

#[test]
fn unknown_frame_type_is_ignored_and_bounds_are_enforced() {
    // Native SonyControl ignores unknown frame types after validating framing.
    let unknown = [0x3e, 0x0e, 0, 0, 0, 0, 0, 0x0e, 0x3c];
    let mut client = Client::new();
    assert!(client.receive(&unknown, 0).unwrap().outbound.is_empty());
    let ack = ack(1);
    assert_eq!(Decoder::default().push(&ack.repeat(33)), Err(Error::Limit));
    let mut partial = Decoder::default();
    partial.push(&[0x3e, 0x0c]).unwrap();
    assert_eq!(partial.finish(), Err(Error::Length));
    let mut body = vec![0x3e];
    body.extend(vec![0; 1032]);
    assert_eq!(Decoder::default().push(&body), Err(Error::Limit));
}

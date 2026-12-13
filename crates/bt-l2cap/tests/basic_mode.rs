use bt_l2cap::{AVDTP_PSM, Channel, Error, Frame, encode_frame};

fn signal(payload: &[u8]) -> Vec<u8> {
    encode_frame(1, payload).unwrap()
}

fn opened_aac_channel() -> Channel {
    let mut channel = Channel::new(AVDTP_PSM, 0x41, 672, 16).unwrap();
    channel.connect().unwrap();
    channel
        .on_signalling(&signal(&[3, 16, 8, 0, 0x61, 0, 0x41, 0, 0, 0, 0, 0]))
        .unwrap();
    channel
        .on_signalling(&signal(&[5, 17, 6, 0, 0x41, 0, 0, 0, 0, 0]))
        .unwrap();
    channel
        .on_signalling(&signal(&[4, 90, 8, 0, 0x41, 0, 0, 0, 1, 2, 0xb8, 1]))
        .unwrap();
    assert_eq!(channel.remote_mtu(), Some(440));
    channel
}

#[test]
fn open_channel_reconfiguration_is_answered_and_waits_for_both_directions() {
    let mut channel = opened_aac_channel();
    let replies = channel
        .on_signalling(&signal(&[4, 91, 8, 0, 0x41, 0, 0, 0, 1, 2, 0x7f, 3]))
        .unwrap();
    assert!(
        !replies.is_empty(),
        "an open-channel configuration request must not be ignored"
    );
    assert!(!channel.is_open(), "data must wait during reconfiguration");
    let payload = Frame::parse(&replies[0]).unwrap().payload;
    assert_eq!(&payload[..10], &[5, 91, 10, 0, 0x61, 0, 0, 0, 0, 0]);
    assert_eq!(payload[14], 4);
    let request_id = payload[15];
    channel
        .on_signalling(&signal(&[5, request_id, 6, 0, 0x41, 0, 0, 0, 0, 0]))
        .unwrap();
    assert_eq!(channel.remote_mtu(), Some(895));
    assert!(channel.send(&[0; 895]).is_ok());
    assert_eq!(channel.send(&[0; 896]), Err(Error::Mtu));
}

#[test]
fn reconfiguration_without_mtu_preserves_the_last_explicit_value() {
    let mut channel = opened_aac_channel();
    let replies = channel
        .on_signalling(&signal(&[4, 91, 4, 0, 0x41, 0, 0, 0]))
        .unwrap();
    assert!(!replies.is_empty());
    let payload = Frame::parse(&replies[0]).unwrap().payload;
    let id = payload[15];
    channel
        .on_signalling(&signal(&[5, id, 6, 0, 0x41, 0, 0, 0, 0, 0]))
        .unwrap();
    assert_eq!(channel.remote_mtu(), Some(440));
}

#[test]
fn rejected_reconfiguration_preserves_the_open_channel_and_old_mtu() {
    let mut channel = opened_aac_channel();
    let replies = channel
        .on_signalling(&signal(&[4, 91, 8, 0, 0x41, 0, 0, 0, 1, 2, 1, 0]))
        .unwrap();
    assert!(!replies.is_empty());
    assert_eq!(channel.remote_mtu(), Some(440));
    let payload = Frame::parse(&replies[0]).unwrap().payload;
    assert_eq!(payload[8..10], [1, 0]);
    assert!(
        channel
            .on_signalling(&signal(&[4, 92, 7, 0, 0x41, 0, 0, 0, 1, 2, 1]))
            .is_err()
    );
    assert_eq!(channel.remote_mtu(), Some(440));
}

#[test]
fn reconfiguration_does_not_raise_the_local_receive_limit_from_a_peer_response() {
    let mut channel = Channel::new(AVDTP_PSM, 0x41, 672, 16).unwrap();
    channel.connect().unwrap();
    channel
        .on_signalling(&signal(&[3, 16, 8, 0, 0x61, 0, 0x41, 0, 0, 0, 0, 0]))
        .unwrap();
    channel
        .on_signalling(&signal(&[5, 17, 10, 0, 0x41, 0, 0, 0, 0, 0, 1, 2, 100, 0]))
        .unwrap();
    channel
        .on_signalling(&signal(&[4, 90, 8, 0, 0x41, 0, 0, 0, 1, 2, 0xb8, 1]))
        .unwrap();
    let replies = channel
        .on_signalling(&signal(&[4, 91, 8, 0, 0x41, 0, 0, 0, 1, 2, 0x7f, 3]))
        .unwrap();
    let payload = Frame::parse(&replies[0]).unwrap().payload;
    assert_eq!(&payload[22..26], &[1, 2, 100, 0]);
    let id = payload[15];
    channel
        .on_signalling(&signal(&[5, id, 10, 0, 0x41, 0, 0, 0, 0, 0, 1, 2, 200, 0]))
        .unwrap();
    assert_eq!(channel.remote_mtu(), Some(895));
    assert!(
        channel
            .receive(&encode_frame(0x41, &[0; 100]).unwrap())
            .is_ok()
    );
    assert_eq!(
        channel.receive(&encode_frame(0x41, &[0; 101]).unwrap()),
        Err(Error::Mtu)
    );
}

#[test]
fn multiplexed_channels_ignore_responses_for_another_cid_even_when_ids_collide() {
    let mut audio = Channel::new(AVDTP_PSM, 0x40, 672, 1).unwrap();
    let mut controls = Channel::new(3, 0x44, 672, 1).unwrap();
    audio.connect().unwrap();
    controls.connect().unwrap();
    let reply = signal(&[3, 1, 8, 0, 0x65, 0, 0x44, 0, 0, 0, 0, 0]);
    assert_eq!(audio.on_signalling(&reply), Ok(vec![]));
    assert_eq!(controls.on_additional_signalling(&reply).unwrap().len(), 1);
    let reply = signal(&[3, 1, 8, 0, 0x61, 0, 0x40, 0, 0, 0, 0, 0]);
    audio.on_signalling(&reply).unwrap();
    let reply = signal(&[5, 2, 6, 0, 0x44, 0, 0, 0, 0, 0]);
    assert_eq!(audio.on_signalling(&reply), Ok(vec![]));
    controls.on_additional_signalling(&reply).unwrap();
    assert!(!audio.is_open());
}

#[test]
fn connection_waits_for_pending_response_and_enforces_both_mtus() {
    let mut channel = Channel::new(AVDTP_PSM, 0x0040, 80, 1).unwrap();
    channel.connect().unwrap();
    assert_eq!(
        channel.on_signalling(&signal(&[3, 1, 8, 0, 0, 0, 0x40, 0, 1, 0, 2, 0])),
        Ok(vec![])
    );
    assert_eq!(channel.send(&[]), Err(Error::State));

    let success = signal(&[3, 1, 8, 0, 0x61, 0, 0x40, 0, 0, 0, 0, 0]);
    let mut combined = success[4..].to_vec();
    combined.push(4);
    assert_eq!(
        channel.on_signalling(&signal(&combined)),
        Err(Error::Length)
    );
    assert_eq!(channel.on_signalling(&success).unwrap().len(), 1);

    // The peer agrees to receive 52 bytes and the local side limits its own input to 70.
    channel
        .on_signalling(&signal(&[5, 2, 10, 0, 0x40, 0, 0, 0, 0, 0, 1, 2, 70, 0]))
        .unwrap();
    assert!(!channel.is_open());
    channel
        .on_signalling(&signal(&[4, 10, 8, 0, 0x40, 0, 0, 0, 1, 2, 52, 0]))
        .unwrap();
    assert_eq!(channel.remote_mtu(), Some(52));
    assert_eq!(channel.send(&[0; 53]), Err(Error::Mtu));
    assert_eq!(
        channel.receive(&encode_frame(0x40, &[0; 71]).unwrap()),
        Err(Error::Mtu)
    );
    let disconnect = channel.disconnect().unwrap();
    assert_eq!(
        Frame::parse(&disconnect).unwrap().payload,
        &[6, 3, 4, 0, 0x61, 0, 0x40, 0]
    );
    channel
        .on_signalling(&signal(&[7, 3, 4, 0, 0x61, 0, 0x40, 0]))
        .unwrap();
    assert!(!channel.is_open());
    assert!(channel.connect().is_ok());
}

#[test]
fn control_and_media_channels_handle_shared_signalling_without_duplicate_replies() {
    let mut control = Channel::new(AVDTP_PSM, 0x40, 672, 1).unwrap();
    let mut media = Channel::new(AVDTP_PSM, 0x41, 672, 8).unwrap();
    for (channel, local, remote, request) in
        [(&mut control, 0x40, 0x61, 1), (&mut media, 0x41, 0x62, 8)]
    {
        channel.connect().unwrap();
        channel
            .on_signalling(&signal(&[
                3,
                request,
                8,
                0,
                remote,
                0,
                local,
                0,
                0,
                0,
                0,
                0,
                4,
                9,
                4,
                0,
                local,
                0,
                0,
                0,
                5,
                request + 1,
                6,
                0,
                local,
                0,
                0,
                0,
                0,
                0,
            ]))
            .unwrap();
        assert!(channel.is_open());
    }
    let shared = signal(&[8, 5, 1, 0, 0xaa, 6, 6, 4, 0, 0x41, 0, 0x62, 0]);
    assert_eq!(
        control.on_signalling(&shared),
        Ok(vec![signal(&[9, 5, 1, 0, 0xaa])])
    );
    assert_eq!(
        media.on_additional_signalling(&shared),
        Ok(vec![signal(&[7, 6, 4, 0, 0x41, 0, 0x62, 0])])
    );
    assert!(control.is_open());
    assert!(!media.is_open());
}

#[test]
fn answers_the_xm5_information_request_after_authentication() {
    let request = signal(&[0x0a, 1, 2, 0, 2, 0]);
    assert!(
        Frame::parse(&request)
            .unwrap()
            .is_initial_signalling_request()
    );
    let mut control = Channel::new(AVDTP_PSM, 0x40, 672, 1).unwrap();
    control.connect().unwrap();
    assert_eq!(
        control.on_signalling(&request).unwrap(),
        [signal(&[0x0b, 1, 8, 0, 2, 0, 0, 0, 0, 0, 0, 0])]
    );
    let reply = signal(&[3, 1, 8, 0, 0x41, 0, 0x40, 0, 0, 0, 0, 0]);
    assert!(
        !Frame::parse(&reply)
            .unwrap()
            .is_initial_signalling_request()
    );
    let combined = signal(&[&request[4..], &reply[4..]].concat());
    assert!(
        !Frame::parse(&combined)
            .unwrap()
            .is_initial_signalling_request()
    );
}

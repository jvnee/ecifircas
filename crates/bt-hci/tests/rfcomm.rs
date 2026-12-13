use bt_hci::rfcomm::{Control, CreditMode, Credits, Decoder, Error, Frame, Mcc, Msc, Pn};

#[test]
fn basic_frames_have_known_fcs_and_uih_covers_only_header() {
    let frame = Frame {
        dlci: 0,
        cr: true,
        control: Control::Sabm,
        pf: true,
        credits: None,
        payload: vec![],
    };
    assert_eq!(frame.encode(127).unwrap(), [3, 0x3f, 1, 0x1c]);
    let frame = Frame {
        control: Control::Uih,
        pf: false,
        payload: vec![1, 2, 3],
        ..frame
    };
    assert_eq!(frame.encode(127).unwrap(), [3, 0xef, 7, 1, 2, 3, 0x70]);
}

#[test]
fn split_and_coalesced_frames_with_two_byte_length_and_credit() {
    let frame = Frame {
        dlci: 14,
        cr: true,
        control: Control::Uih,
        pf: true,
        credits: Some(9),
        payload: vec![0x3e; 128],
    };
    let bytes = frame.encode(129).unwrap();
    assert_eq!(&bytes[..5], &[59, 0xff, 0, 1, 9]);
    for split in 0..bytes.len() {
        let mut decoder = Decoder::new(129, true).unwrap();
        assert!(decoder.push(&bytes[..split]).unwrap().is_empty());
        assert_eq!(decoder.push(&bytes[split..]).unwrap(), vec![frame.clone()]);
    }
    let mut decoder = Decoder::new(129, true).unwrap();
    assert_eq!(
        decoder.push(&bytes.repeat(2)).unwrap(),
        vec![frame.clone(), frame]
    );
}

#[test]
fn malformed_frames_and_credit_budget_are_rejected() {
    let mut decoder = Decoder::new(127, true).unwrap();
    assert_eq!(decoder.push(&[2, 0xef, 1, 0]), Err(Error::Address));
    assert_eq!(decoder.push(&[]), Err(Error::State));
    let mut decoder = Decoder::new(127, true).unwrap();
    assert_eq!(decoder.push(&[3, 0x3f, 1, 0]), Err(Error::Fcs));
    let mut decoder = Decoder::new(127, true).unwrap();
    assert_eq!(decoder.push(&[11, 0xef, 0, 1]), Err(Error::Limit));
    let mut credits = Credits::new(1, 16).unwrap();
    credits.take().unwrap();
    assert_eq!(credits.take(), Err(Error::NoCredits));
    credits.grant(16).unwrap();
    assert_eq!(credits.grant(1), Err(Error::Limit));
    assert_eq!(credits.available(), 16);
}

#[test]
fn pn_msc_and_unknown_mcc_roundtrip() {
    let pn = Pn {
        dlci: 14,
        credit_mode: CreditMode::Request,
        priority: 7,
        max_frame_size: 300,
        initial_credits: 7,
    };
    let command = pn.message(true).unwrap();
    assert_eq!(
        command.encode().unwrap(),
        [0x83, 17, 14, 0xf0, 7, 0, 44, 1, 0, 7]
    );
    assert_eq!(Pn::parse(&command), Ok(pn));
    let msc = Msc {
        dlci: 14,
        signals: 0x8d,
        break_signal: None,
    };
    let command = msc.message(true).unwrap();
    assert_eq!(command.encode().unwrap(), [0xe3, 5, 59, 0x8d]);
    assert_eq!(Msc::parse(&command), Ok(msc));
    let unknown = Mcc {
        kind: 0x40,
        command: true,
        payload: vec![8],
    };
    let bytes = [command.encode().unwrap(), unknown.encode().unwrap()].concat();
    assert_eq!(Mcc::parse_all(&bytes).unwrap(), vec![command, unknown]);
    assert!(Mcc::parse_all(&[0x83, 17, 0]).is_err());
}

#[test]
fn truncated_credit_frames_and_negotiated_limits() {
    let frame = Frame {
        dlci: 2,
        cr: false,
        control: Control::Uih,
        pf: true,
        credits: Some(0),
        payload: vec![],
    };
    let bytes = frame.encode(1).unwrap();
    assert_eq!(bytes.len(), 5);
    let mut decoder = Decoder::new(1, true).unwrap();
    decoder.push(&bytes[..3]).unwrap();
    assert_eq!(decoder.finish(), Err(Error::Length));
    assert!(decoder.push(&bytes[3..4]).unwrap().is_empty());
    assert_eq!(decoder.finish(), Err(Error::Length));
    assert_eq!(decoder.push(&bytes[4..]).unwrap(), vec![frame.clone()]);
    assert_eq!(decoder.finish(), Ok(()));
    assert_eq!(
        Decoder::new(1, false).unwrap().push(&bytes),
        Err(Error::Credit)
    );
    let mut payload = frame;
    payload.payload.push(1);
    assert_eq!(payload.encode(1), Err(Error::Limit));
    let mut decoder = Decoder::new(127, true).unwrap();
    assert_eq!(decoder.push(&[3, 0x3f, 0, 0]), Err(Error::Length));
}

#[test]
fn pn_and_msc_invalid_parameters_and_mcc_limits() {
    let mut pn = Mcc {
        kind: 0x80,
        command: false,
        payload: vec![2, 0xe0, 0, 0, 127, 0, 0, 7],
    };
    assert_eq!(Pn::parse(&pn).unwrap().credit_mode, CreditMode::Response);
    pn.command = true;
    assert_eq!(Pn::parse(&pn), Err(Error::Credit));
    pn.command = false;
    pn.payload[7] = 8;
    assert_eq!(Pn::parse(&pn), Err(Error::Mcc));
    let msc = Msc {
        dlci: 61,
        signals: 0x8c,
        break_signal: Some(0x73),
    };
    assert_eq!(Msc::parse(&msc.message(false).unwrap()), Ok(msc));
    assert!(
        Msc {
            signals: 0x8c,
            break_signal: None,
            ..msc
        }
        .message(true)
        .is_err()
    );
    assert!(
        Msc {
            signals: 0x8d,
            ..msc
        }
        .message(true)
        .is_err()
    );
    assert!(
        Msc {
            break_signal: Some(0x74),
            ..msc
        }
        .message(true)
        .is_err()
    );
    assert!(Mcc::parse_all(&[0x82, 1]).is_err());
    assert!(Mcc::parse_all(&[0x83, 0]).is_err());
    assert_eq!(Mcc::parse_all(&[0x43, 1].repeat(33)), Err(Error::Limit));
}

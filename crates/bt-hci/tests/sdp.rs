use bt_hci::sdp::{Client, Error, Progress, rfcomm_channel};

fn record(channel: u8) -> Vec<u8> {
    vec![
        0x35, 19, 0x35, 17, 0x09, 0, 4, 0x35, 12, 0x35, 3, 0x19, 1, 0, 0x35, 5, 0x19, 0, 3, 0x08,
        channel,
    ]
}
fn response(id: u16, attributes: &[u8], token: &[u8]) -> Vec<u8> {
    let mut body = (attributes.len() as u16).to_be_bytes().to_vec();
    body.extend(attributes);
    body.push(token.len() as u8);
    body.extend(token);
    let mut packet = vec![7];
    packet.extend(id.to_be_bytes());
    packet.extend((body.len() as u16).to_be_bytes());
    packet.extend(body);
    packet
}

#[test]
fn sony_request_and_continued_attribute_response() {
    let mut client = Client::new(0x1234);
    let request = client.request().unwrap();
    assert_eq!(&request[..8], &[6, 0x12, 0x34, 0, 27, 0x35, 17, 0x1c]);
    assert_eq!(
        &request[8..24],
        &[
            0x95, 0x6c, 0x7b, 0x26, 0xd4, 0x9a, 0x4b, 0xa8, 0xb0, 0x3f, 0xb1, 0x7d, 0x39, 0x3c,
            0xb6, 0xe2
        ]
    );
    assert_eq!(client.request(), Err(Error::State));
    let attributes = record(7);
    assert_eq!(
        client
            .on_response(&response(0x1234, &attributes[..9], &[0xaa]))
            .unwrap(),
        Progress::Continue
    );
    assert_eq!(&client.request().unwrap()[29..], &[0, 4, 1, 0xaa]);
    assert_eq!(
        client
            .on_response(&response(0x1235, &attributes[9..], &[]))
            .unwrap(),
        Progress::Complete(Some(7))
    );
    assert_eq!(client.request(), Err(Error::State));
}

#[test]
fn only_protocol_descriptor_attribute_is_used() {
    assert_eq!(rfcomm_channel(&record(30)), Ok(Some(30)));
    let mut misleading = record(8);
    misleading[6] = 5;
    assert_eq!(rfcomm_channel(&misleading), Ok(None));
    assert_eq!(rfcomm_channel(&record(0)), Err(Error::Channel));
    assert_eq!(rfcomm_channel(&[0x35, 0]), Ok(None));
    for end in 0..record(4).len() {
        assert!(rfcomm_channel(&record(4)[..end]).is_err());
    }
    assert!(rfcomm_channel(&[0x35, 2, 0x35, 255]).is_err());
}

#[test]
fn response_failures_are_terminal_and_bounded() {
    let mut client = Client::new(1);
    client.request().unwrap();
    assert_eq!(
        client.on_response(&response(2, &[], &[])),
        Err(Error::Transaction)
    );
    assert_eq!(client.request(), Err(Error::State));
    let mut client = Client::new(1);
    client.request().unwrap();
    assert_eq!(
        client.on_response(&response(1, &[0; 513], &[])),
        Err(Error::Limit)
    );
    let mut client = Client::new(1);
    client.request().unwrap();
    assert_eq!(
        client.on_response(&response(1, &[0x35], &[1])),
        Ok(Progress::Continue)
    );
    client.request().unwrap();
    assert_eq!(
        client.on_response(&response(2, &[0], &[1])),
        Err(Error::Continuation)
    );
}

#[test]
fn expanded_uuids_ambiguity_and_nested_limits() {
    fn seq(body: &[u8]) -> Vec<u8> {
        let mut result = vec![0x35, body.len() as u8];
        result.extend(body);
        result
    }
    let base = [
        0, 0, 0, 3, 0, 0, 0x10, 0, 0x80, 0, 0, 0x80, 0x5f, 0x9b, 0x34, 0xfb,
    ];
    let mut rfcomm = vec![0x1c];
    rfcomm.extend(base);
    rfcomm.extend([8, 12]);
    let protocols = seq(&[seq(&[0x1a, 0, 0, 1, 0]), seq(&rfcomm)].concat());
    let attributes = seq(&seq(&[vec![9, 0, 4], protocols].concat()));
    assert_eq!(rfcomm_channel(&attributes), Ok(Some(12)));
    let left = record(3);
    let right = record(4);
    assert_eq!(
        rfcomm_channel(&seq(&[&left[2..], &right[2..]].concat())),
        Err(Error::Ambiguous)
    );
    let mut nested = vec![0];
    for _ in 0..14 {
        nested = seq(&nested);
    }
    assert_eq!(rfcomm_channel(&nested), Err(Error::Limit));
    assert!(rfcomm_channel(&[0x35, 3, 0x28, 2, 0]).is_err());
}

#[test]
fn continuation_round_cap_and_server_error() {
    let mut client = Client::new(0xffff);
    for round in 0..16 {
        client.request().unwrap();
        let result = client.on_response(&response(
            0xffffu16.wrapping_add(round),
            &[0],
            &[(round + 1) as u8],
        ));
        if round == 15 {
            assert_eq!(result, Err(Error::Limit));
        } else {
            assert_eq!(result, Ok(Progress::Continue));
        }
    }
    let mut client = Client::new(7);
    client.request().unwrap();
    assert_eq!(
        client.on_response(&[1, 0, 7, 0, 2, 0, 3]),
        Err(Error::Server(3))
    );
    let mut client = Client::new(7);
    client.request().unwrap();
    assert_eq!(
        client.on_response(&[7, 0, 7, 0, 3, 0, 0, 17]),
        Err(Error::Continuation)
    );
}

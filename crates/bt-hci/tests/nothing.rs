use bt_hci::nothing::*;
#[test]
fn cmf_requests_are_exact_bounded_and_crc_checked() {
    assert_eq!(crc(b"123456789"), 0x4b37);
    let frame = request(READ_NOISE, 13, &[3]).unwrap();
    assert_eq!(&frame[..9], &[0x55, 0x60, 1, 0x1e, 0xc0, 1, 0, 13, 3]);
    assert_eq!(
        u16::from_le_bytes(frame[9..].try_into().unwrap()),
        crc(&frame[..9])
    );
    assert!(request(0xffff, 1, &[]).is_none());
    assert!(request(READ_MODEL, 1, &[0; 513]).is_none());
    let mut response = vec![0x55, 0x60, 1, 0x1e, 0x40, 3, 0, 13, 1, 7, 0];
    response.extend(crc(&[1, 7, 0]).to_le_bytes());
    assert_eq!(reply(&response).unwrap().payload, vec![1, 7, 0]);
    for length in 0..response.len() {
        assert!(reply(&response[..length]).is_none());
    }
    response[9] = 5;
    assert!(reply(&response).is_none());
}
#[test]
fn unknown_models_and_conflicting_noise_reports_are_rejected() {
    assert!(cmf_pro_2(b"B172"));
    assert!(cmf_pro_2(b"B187\0"));
    assert!(!cmf_pro_2(b"B999"));
    assert_eq!(noise_payload(2), Some([1, 7, 0]));
    assert!(noise_payload(3).is_none());
    assert_eq!(noise_mode(&[1, 7, 0]), Some(2));
    assert!(noise_mode(&[1, 7, 0, 2, 5, 0]).is_none());
    assert!(noise_mode(&[1, 7]).is_none());
}

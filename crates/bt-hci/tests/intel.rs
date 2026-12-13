use bt_hci::{
    Command,
    intel::{self, Query},
};
fn event(parameters: &[u8]) -> Vec<u8> {
    let mut result = vec![0x0e, (parameters.len() + 3) as u8, 1, 5, 0xfc];
    result.extend_from_slice(parameters);
    result
}
#[test]
fn intel_queries_are_read_only_and_legacy_bootloader_is_not_operational() {
    assert_eq!(
        Command::ReadIntelVersion { tlv: false }.packet(),
        [5, 0xfc, 0]
    );
    assert_eq!(
        Command::ReadIntelVersion { tlv: true }.packet(),
        [5, 0xfc, 1, 0xff]
    );
    let mut parameters = [0, 0x37, 0x13, 1, 0x23, 1, 1, 1, 1, 1];
    assert!(
        intel::parse(&event(&parameters), Query::Legacy)
            .unwrap()
            .operational
    );
    parameters[4] = 6;
    assert!(
        !intel::parse(&event(&parameters), Query::Legacy)
            .unwrap()
            .operational
    );
    parameters[4] = 7;
    assert!(intel::parse(&event(&parameters), Query::Legacy).is_err());
    parameters[0] = 1;
    assert!(intel::parse(&event(&parameters), Query::Legacy).is_err());
    assert!(intel::parse(&event(&parameters[..9]), Query::Legacy).is_err());
}
#[test]
fn intel_tlv_requires_identity_image_and_complete_nonduplicated_fields() {
    let parameters = [0, 0x12, 4, 0, 0x37, 0x17, 0, 0x1c, 1, 3, 0x7e, 2, 1, 2];
    let valid = event(&parameters);
    let firmware = intel::parse(&valid, Query::Tlv).unwrap();
    assert!(firmware.operational);
    for state in [1, 2] {
        let mut p = parameters;
        p[9] = state;
        assert!(!intel::parse(&event(&p), Query::Tlv).unwrap().operational);
    }
    for end in 0..10 {
        assert!(intel::parse(&event(&parameters[..end]), Query::Tlv).is_err());
    }
    for extra in [
        &[0x12, 4, 0, 0x37, 0x17, 0][..],
        &[0x1c, 1, 3][..],
        &[0x11][..],
        &[0x13, 4, 1][..],
    ] {
        let mut p = parameters.to_vec();
        p.extend_from_slice(extra);
        assert!(intel::parse(&event(&p), Query::Tlv).is_err());
    }
    let mut different = parameters;
    different[6] = 1;
    assert_ne!(
        intel::parse(&event(&different), Query::Tlv)
            .unwrap()
            .hardware,
        firmware.hardware
    );
    let mut wrong = valid.clone();
    wrong[3] = 6;
    assert!(intel::parse(&wrong, Query::Tlv).is_err());
    for end in 0..valid.len() {
        assert!(intel::parse(&valid[..end], Query::Tlv).is_err());
    }
}

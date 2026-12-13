use bt_hci::avrcp::{Action, Target};

fn command(operation: u8) -> Vec<u8> {
    vec![0x30, 0x11, 0x0e, 0, 0x48, 0x7c, operation, 0]
}

#[test]
fn press_is_acknowledged_once_and_release_does_not_repeat_action() {
    let mut target = Target::default();
    let press = target.receive(&command(0x4b), 0).unwrap();
    assert_eq!(press.action, Some(Action::Next));
    assert_eq!(
        press.response.unwrap(),
        [0x32, 0x11, 0x0e, 9, 0x48, 0x7c, 0x4b, 0]
    );
    assert_eq!(target.receive(&command(0x4b), 1).unwrap().action, None);
    assert_eq!(target.receive(&command(0xcb), 2).unwrap().action, None);
    assert_eq!(
        target.receive(&command(0x4b), 3).unwrap().action,
        Some(Action::Next)
    );
}

#[test]
fn supported_media_actions_are_explicit_and_unknown_keys_never_reach_windows() {
    for (key, action) in [
        (0x44, Action::PlayPause),
        (0x45, Action::Stop),
        (0x46, Action::PlayPause),
        (0x4b, Action::Next),
        (0x4c, Action::Previous),
    ] {
        assert_eq!(
            Target::default().receive(&command(key), 0).unwrap().action,
            Some(action)
        );
    }
    let result = Target::default().receive(&command(0x41), 0).unwrap();
    assert!(result.action.is_none());
    assert_eq!(result.response.unwrap()[3], 8);
}

#[test]
fn malformed_or_fragmented_commands_cannot_trigger_media_actions() {
    let packet = command(0x44);
    for length in 0..packet.len() {
        assert!(Target::default().receive(&packet[..length], 0).is_err());
    }
    for (offset, value) in [(0, 0x34), (3, 0x10), (4, 0xff), (7, 1)] {
        let mut bad = packet.clone();
        bad[offset] = value;
        assert!(Target::default().receive(&bad, 0).is_err());
    }
    let mut trailing = packet;
    trailing.push(0);
    assert!(Target::default().receive(&trailing, 0).is_err());
}

#[test]
fn responses_are_not_commands_and_unknown_profiles_get_ipid() {
    let mut response = command(0x44);
    response[0] |= 2;
    assert!(
        Target::default()
            .receive(&response, 0)
            .unwrap()
            .response
            .is_none()
    );
    let mut unknown = command(0x44);
    unknown[2] = 0xff;
    let result = Target::default().receive(&unknown, 0).unwrap();
    assert_eq!(result.response.unwrap(), [0x33, 0x11, 0xff]);
    assert!(result.action.is_none());
}

#[test]
fn missing_release_recovers_without_repeating_a_held_key() {
    let mut target = Target::default();
    assert!(target.receive(&command(0x46), 0).unwrap().action.is_some());
    assert!(
        target
            .receive(&command(0x46), 1999)
            .unwrap()
            .action
            .is_none()
    );
    assert!(
        target
            .receive(&command(0x46), 2000)
            .unwrap()
            .action
            .is_some()
    );
}

#[test]
fn status_queries_advertise_only_implemented_capabilities() {
    let mut target = Target::default();
    let unit = target
        .receive(
            &[0, 0x11, 0x0e, 1, 0xff, 0x30, 0xff, 0xff, 0xff, 0xff, 0xff],
            0,
        )
        .unwrap();
    assert_eq!(unit.response.unwrap()[3], 12);
    let events = target
        .receive(
            &[0, 0x11, 0x0e, 1, 0x48, 0, 0, 0x19, 0x58, 0x10, 0, 0, 1, 3],
            0,
        )
        .unwrap();
    assert_eq!(&events.response.unwrap()[13..], &[3, 0]);
    let unsupported = target
        .receive(
            &[0, 0x11, 0x0e, 1, 0x48, 0, 0, 0x19, 0x58, 0x30, 0, 0, 0],
            0,
        )
        .unwrap();
    assert_eq!(unsupported.response.unwrap()[3], 8);
}

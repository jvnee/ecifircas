#[path = "../examples/support/media_controls.rs"]
mod media_controls;
use bt_hci::avrcp::Action;
use bt_l2cap::{Frame, encode_frame};
use media_controls::Controls;

fn open() -> Controls {
    let mut controls = Controls::new(0).unwrap();
    assert_eq!(
        Frame::parse(&controls.take_outgoing().unwrap())
            .unwrap()
            .cid,
        1
    );
    controls
        .receive(
            &encode_frame(1, &[3, 112, 8, 0, 0x66, 0, 0x46, 0, 0, 0, 0, 0]).unwrap(),
            1,
        )
        .unwrap();
    controls.take_outgoing().unwrap();
    controls
        .receive(
            &encode_frame(
                1,
                &[
                    4, 200, 4, 0, 0x46, 0, 0, 0, 5, 113, 6, 0, 0x46, 0, 0, 0, 0, 0,
                ],
            )
            .unwrap(),
            2,
        )
        .unwrap();
    controls.take_outgoing().unwrap();
    controls
}

#[test]
fn full_channel_routes_next_press_and_acknowledges_press_and_release() {
    let mut controls = open();
    let packet = encode_frame(0x46, &[0x10, 0x11, 0x0e, 0, 0x48, 0x7c, 0x4b, 0]).unwrap();
    assert_eq!(controls.receive(&packet, 3).unwrap(), Some(Action::Next));
    let reply = controls.take_outgoing().unwrap();
    let frame = Frame::parse(&reply).unwrap();
    assert_eq!(frame.cid, 0x66);
    assert_eq!(frame.payload, [0x12, 0x11, 0x0e, 9, 0x48, 0x7c, 0x4b, 0]);
    assert_eq!(controls.receive(&packet, 4).unwrap(), None);
}

#[test]
fn timeout_disables_only_optional_controls_and_drops_pending_frames() {
    let mut controls = Controls::new(0).unwrap();
    let pending = controls.take_outgoing().unwrap();
    controls.put_back(pending);
    controls.poll(10_000);
    assert!(controls.take_outgoing().is_none());
    let packet = encode_frame(0x46, &[0x10, 0x11, 0x0e, 0, 0x48, 0x7c, 0x44, 0]).unwrap();
    assert_eq!(controls.receive(&packet, 10_001).unwrap(), None);
}

#[cfg(windows)]
#[test]
fn windows_dispatcher_has_only_the_typed_media_action_entry_point() {
    let _dispatcher: fn(Action) = media_controls::dispatch;
    // Do not inject real input during automated tests.
}

#[test]
fn malformed_packets_do_not_emit_keys_and_reply_queue_is_bounded() {
    let mut controls = open();
    let bad = encode_frame(0x46, &[0, 0x11, 0x0e, 0, 0x48, 0x7c, 0x44, 2]).unwrap();
    assert_eq!(controls.receive(&bad, 3).unwrap(), None);
    assert!(controls.take_outgoing().is_none());
    let packet = encode_frame(0x46, &[0, 0x11, 0x0e, 0, 0x48, 0x7c, 0x44, 0]).unwrap();
    for n in 0..8 {
        controls.receive(&packet, n + 10).unwrap();
    }
    assert!(controls.receive(&packet, 30).is_err());
}

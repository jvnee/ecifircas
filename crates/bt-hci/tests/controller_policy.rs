use bt_hci::{
    LocalVersion, UsbIdentity,
    controller_family::Family,
    usb_profile::{self, Endpoint, Kind},
};
#[test]
fn controller_catalog_is_unique_and_every_entry_has_a_family() {
    let mut seen = std::collections::HashSet::new();
    let mut count = 0;
    for line in include_str!("../controllers.csv").lines().skip(1) {
        let fields: Vec<_> = line.split(',').collect();
        assert_eq!(fields.len(), 3);
        let id = UsbIdentity {
            vendor: u16::from_str_radix(fields[0], 16).unwrap(),
            product: u16::from_str_radix(fields[1], 16).unwrap(),
        };
        assert!(seen.insert((id.vendor, id.product)));
        assert!(id.family().is_some());
        count += 1;
    }
    assert_eq!(count, 37);
    assert_eq!(
        UsbIdentity {
            vendor: 0x13d3,
            product: 0x3575
        }
        .family(),
        None
    );
}

#[test]
fn additional_onboard_and_dongle_ids_keep_existing_firmware_guards() {
    assert_eq!(
        UsbIdentity {
            vendor: 0x8087,
            product: 0x0aaa
        }
        .intel_query(),
        Some(bt_hci::intel::Query::Legacy)
    );
    for product in [0xa729, 0xa760] {
        let family = UsbIdentity {
            vendor: 0x0bda,
            product,
        }
        .family()
        .unwrap();
        assert_eq!(family, Family::Rtl8761bu);
        assert!(!family.retained_patch_candidate(&LocalVersion {
            hci_version: 10,
            hci_revision: 0,
            lmp_version: 10,
            manufacturer: 0x5d,
            lmp_subversion: 0x8761
        }));
    }
    for (vendor, product) in [(0x0e8d, 0x7925), (0x0b05, 0x17cb)] {
        assert_eq!(UsbIdentity { vendor, product }.family(), None);
    }
}
#[test]
fn every_realtek_cohort_rejects_rom_and_wrong_manufacturer() {
    for family in [
        Family::Rtl8821c,
        Family::Rtl8761bu,
        Family::Rtl8852a,
        Family::Rtl8852b,
        Family::Rtl8852c,
    ] {
        let min = family.realtek_minimum_version().unwrap();
        let mut version = LocalVersion {
            hci_version: min,
            hci_revision: 1,
            lmp_version: min,
            manufacturer: 0x5d,
            lmp_subversion: 0x1234,
        };
        assert!(family.retained_patch_candidate(&version));
        for rom in [0, 0xffff, 0x8821, 0x8761, 0x8852, 0x8822, 0x8851, 0x8922] {
            version.lmp_subversion = rom;
            assert!(!family.retained_patch_candidate(&version));
        }
        version.lmp_subversion = 0x1234;
        version.manufacturer = 2;
        assert!(!family.retained_patch_candidate(&version));
        version.manufacturer = 0x5d;
        version.hci_version = min - 1;
        assert!(!family.retained_patch_candidate(&version));
    }
}
#[test]
fn hci_interface_requires_primary_class_and_all_unique_audio_endpoints() {
    let endpoints = [
        Endpoint {
            kind: Kind::Interrupt,
            address: 0x81,
            packet_size: 16,
        },
        Endpoint {
            kind: Kind::Bulk,
            address: 0x82,
            packet_size: 64,
        },
        Endpoint {
            kind: Kind::Bulk,
            address: 2,
            packet_size: 64,
        },
    ];
    assert!(usb_profile::validate(0, 0, [0xe0, 1, 1], &endpoints).is_ok());
    for len in 0..3 {
        assert!(usb_profile::validate(0, 0, [0xe0, 1, 1], &endpoints[..len]).is_err());
    }
    for (number, alt, class) in [
        (1, 0, [0xe0, 1, 1]),
        (0, 1, [0xe0, 1, 1]),
        (0, 0, [0xff, 1, 1]),
        (0, 0, [0xe0, 1, 4]),
    ] {
        assert!(usb_profile::validate(number, alt, class, &endpoints).is_err());
    }
    let mut duplicate = endpoints;
    duplicate[2].address = 0x82;
    assert!(usb_profile::validate(0, 0, [0xe0, 1, 1], &duplicate).is_err());
    for size in [0, 1, 3, 1025] {
        let mut bad = endpoints;
        bad[1].packet_size = size;
        assert!(usb_profile::validate(0, 0, [0xe0, 1, 1], &bad).is_err());
    }
}

#[test]
fn checks_hci_version_before_streaming_on_additional_controllers() {
    let mut info = LocalVersion {
        hci_version: 9,
        hci_revision: 1,
        lmp_version: 9,
        manufacturer: 15,
        lmp_subversion: 1,
    };
    for (family, manufacturer) in [
        (Family::Broadcom, 15),
        (Family::MediaTek, 70),
        (Family::Atheros, 69),
        (Family::Qualcomm, 29),
        (Family::Rtl8761c, 93),
        (Family::Actions, 1),
    ] {
        info.manufacturer = manufacturer;
        assert!(family.accepts_standard_hci(&info));
        info.manufacturer = 0xffff;
        assert!(!family.accepts_standard_hci(&info));
    }
}

//! Controller cohorts qualified independently of Windows marketing/device names.
use crate::{LocalVersion, UsbIdentity};
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Family {
    Barrot,
    Csr,
    IntelLegacy,
    IntelTlv,
    Rtl8821c,
    Rtl8761bu,
    Rtl8852a,
    Rtl8852b,
    Rtl8852c,
    Rtl8761c,
    Actions,
    Broadcom,
    Qualcomm,
    Atheros,
    MediaTek,
}
impl Family {
    pub fn accepts_standard_hci(self, version: &LocalVersion) -> bool {
        let manufacturer_ok = match self {
            Self::Rtl8761c => version.manufacturer == 0x005d,
            Self::Broadcom => version.manufacturer == 0x000f,
            Self::Qualcomm | Self::Atheros => matches!(version.manufacturer, 0x001d | 0x0045),
            Self::MediaTek => version.manufacturer == 0x0046,
            Self::Actions => !matches!(version.manufacturer, 0xffff),
            _ => return true,
        };
        manufacturer_ok
            && (6..=15).contains(&version.hci_version)
            && (6..=15).contains(&version.lmp_version)
            && !matches!(version.lmp_subversion, 0 | 0xffff)
    }

    pub fn realtek_minimum_version(self) -> Option<u8> {
        match self {
            Self::Rtl8821c => Some(8),
            Self::Rtl8761bu => Some(10),
            Self::Rtl8852a | Self::Rtl8852b => Some(11),
            Self::Rtl8852c => Some(12),
            _ => None,
        }
    }
    /// This rejects known ROM and malformed versions. It does not replace a
    /// real hardware acceptance test or claim firmware-upload capability.
    pub fn retained_patch_candidate(self, version: &LocalVersion) -> bool {
        let Some(minimum) = self.realtek_minimum_version() else {
            return false;
        };
        version.manufacturer == 0x5d
            && (minimum..=14).contains(&version.hci_version)
            && (minimum..=14).contains(&version.lmp_version)
            && !matches!(
                version.lmp_subversion,
                0 | 0xffff | 0x1200 | 0x8723 | 0x8821 | 0x8761 | 0x8822 | 0x8852 | 0x8851 | 0x8922
            )
    }
}
impl UsbIdentity {
    pub fn family(self) -> Option<Family> {
        include_str!("../controllers.csv")
            .lines()
            .skip(1)
            .find_map(|line| {
                let mut fields = line.split(',');
                let vendor = u16::from_str_radix(fields.next()?, 16).ok()?;
                let product = u16::from_str_radix(fields.next()?, 16).ok()?;
                if self.vendor != vendor || self.product != product {
                    return None;
                }
                match fields.next()? {
                    "barrot" => Some(Family::Barrot),
                    "csr" => Some(Family::Csr),
                    "intel-legacy" => Some(Family::IntelLegacy),
                    "intel-tlv" => Some(Family::IntelTlv),
                    "rtl8821c" => Some(Family::Rtl8821c),
                    "rtl8761bu" => Some(Family::Rtl8761bu),
                    "rtl8852a" => Some(Family::Rtl8852a),
                    "rtl8852b" => Some(Family::Rtl8852b),
                    "rtl8852c" => Some(Family::Rtl8852c),
                    "rtl8761c" => Some(Family::Rtl8761c),
                    "actions" => Some(Family::Actions),
                    "broadcom" => Some(Family::Broadcom),
                    "qualcomm" => Some(Family::Qualcomm),
                    "atheros" => Some(Family::Atheros),
                    "mediatek" => Some(Family::MediaTek),
                    _ => None,
                }
            })
    }
}

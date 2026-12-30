# Headphones and Bluetooth adapters

Compatibility depends on the headphones, controller, Windows driver and playback mode. A motherboard name alone does not identify its Bluetooth chip; board revisions can use different modules.


## Native playback

Native playback uses the radio's existing Windows Bluetooth driver. There is no USB-chip allowlist for this path. Setup binds the selected Classic Bluetooth Audio Sink profile and leaves the radio on its Windows driver.

Native playback offers LDAC, SBC, SBC XQ, AAC, aptX, aptX HD and LHDC V5. The headphones must advertise the selected codec. Windows support for an adapter does not prove that this preview works with every profile-driver combination.

| Hardware or feature | Evidence |
| --- | --- |
| Sony WH-1000XM5 + UGREEN Barrot `33FA:0010` | LDAC listening, volume/mute, gestures, battery, Sony noise controls, service restart, adapter recovery and sleep/wake tested on one PC. |
| XM5 SBC and SBC XQ | Listening tested; SBC 53 has had intermittent jitters during earlier runs. Keep the safe preset if playback breaks up. |
| XM5 AAC | Packet-limited playback around 154 kbps passed a listening check. Higher targets are not hardware-verified. |
| aptX, aptX HD and LHDC V5 | Offline encoder/transport checks. A compatible physical receiver still needs testing. |
| Other headphones and Windows-supported Intel, Realtek, MediaTek, Qualcomm or Broadcom radios | Generic device selection and negotiation. Physical tests are needed for each combination. |
| LE Audio-only devices and simultaneous native headsets | Not supported by this Classic A2DP preview. |

Native playback uses test-signed drivers. This preview is not Microsoft production-signed; follow the [native setup guide](SETUP.md).

## USB playback

USB playback takes over one Bluetooth adapter and restores its Windows driver when stopped. It does not require our native driver or Windows Test Mode. Other devices using that adapter disconnect during takeover.

Setup checks 37 USB hardware IDs. Look for the ID of the Bluetooth adapter in Device Manager. The RFCOMM entry is a Windows component.

| Bluetooth controller | USB IDs |
| --- | --- |
| Barrot | `33FA:0001`, `0010`, `0012`, `0013`, `0014` |
| CSR | `0A12:0001` |
| Intel | `8087:0025`, `0026`, `0029`, `0AAA`, `0032`, `0033`, `0036` |
| Realtek RTL8821C | `0BDA:C821`, `13D3:3529`, `3533`, `3558` |
| Realtek RTL8761B and C | `0BDA:8771`, `A729`, `A760`, `0B05:190E`, `2357:0604`, `7392:F611` |
| Realtek RTL8852 | `0BDA:2852`, `C852`, `4853`, `B85B`, `B853`, `887B`, `13D3:3586`, `3587` |
| Actions | `10D7:B012` |
| Broadcom | `0A5C:21E8` |
| MediaTek | `0E8D:0608`, `0616` |
| Qualcomm and Qualcomm Atheros | `0CF3:E300`, `3004` |

We've tested USB playback on the UGREEN Barrot `33FA:0010`. Other entries are experimental.
The installer only offers a radio if it has a supported ID and the standard Windows Bluetooth USB driver.
Leave shared Wi-Fi and Bluetooth devices such as Marvell `1286:204C` with Windows. Use native playback for these and for composite interfaces marked `MI_00`.

Some controllers lose their firmware when Windows hands them over. ecifircas doesn't upload firmware. If the adapter fails to start, select **Restore Windows Bluetooth** and try native playback.

Takeover requires the Windows Bluetooth setup class, an original driver that can be restored, and a primary `E0/01/01` HCI interface with valid interrupt-IN, bulk-IN and bulk-OUT endpoints. Wi-Fi functions, RFCOMM software devices and arbitrary composite interfaces are not eligible.

The Realtek `13D3:3558` reported for a B550M DS3H AC R2 uses the RTL8821C checks. We have not tested that board. Check the actual radio hardware ID on each PC.

## Reporting a problem

Start with the safe SBC preset or a previously tested LDAC setting. Test playback, Windows volume/mute, stop/restore, adapter reconnect and sleep/wake before raising quality or enabling an override. Accepted configuration and packet counters do not prove audible playback.

Use the app's compatibility report. It includes detected Bluetooth VID/PID pairs even when a controller is not enabled for USB; it excludes serial numbers and Bluetooth addresses. Add the headphone model and what you heard, then review the text before sharing.

See [USB setup](USB_SETUP.md) for the first connection and [codec status](../README.md#codecs) for encoder limitations.

# Codecs

The table describes **preview 5**. Experimental codecs need matching receiver
capabilities and physical testing; an included encoder alone does not establish
headphone compatibility. Use 48 kHz for USB LDAC while its higher-rate
transitions remain unresolved.

| Codec | Native | USB app | Format and testing |
| --- | --- | --- | --- |
| **LDAC** | Listening tested | Listening tested; new format controls pending acceptance | Local native and USB: 44.1 / 48 / 88.2 / 96 kHz; manual or adaptive quality. 330 / 660 / 990 kbps at 48/96 kHz, 303 / 606 / 909 at 44.1/88.2 kHz. Sony AOSP and serenecore are included in both apps. The new USB package still needs its listening check. |
| SBC | Listening tested; higher bitpools under test | Tested on two devices; experimental | 48 kHz. Native bitpool 51 (about 345 kbps) played steadily on the XM5. Bitpool 53 had intermittent jitters; revised packet batching is undergoing listening checks. The USB app also exposes blocks, subbands and allocation. Both have live bitpool controls. |
| SBC XQ | Experimental; listening tested after negotiation fix | Implemented, experimental | 48 kHz dual channel. Bitpool 38 (about 492 kbps) played steadily on the XM5 after the negotiated-range correction. Earlier builds lagged; the latest packet policy still needs a repeat listening check. |
| AAC-LC | Experimental; 154 kbps listening pass | Experimental; about 157 kbps listening pass | FDK-AAC, 48 kHz stereo. Targets up to 256 kbps when complete frames fit the receiver's packet limit. Complete-frame playback passed steady, clear XM5 checks. 256 kbps is not confirmed on this receiver. |
| aptX | Implemented; receiver test pending | Implemented, experimental | 384 kbps, 48 kHz stereo, 16-bit encoder input. Independently decoded; no aptX-capable receiver tested. |
| aptX HD | Implemented; receiver test pending | Implemented, experimental | 576 kbps, 48 kHz stereo, 24-bit encoder input. Independently decoded; physical receiver test pending. |
| LHDC V5 | Implemented; lab-tested | Implemented; lab-tested | Local implementation: 400 kbps target, 44.1/48/96/192 kHz stereo, 16/24-bit encoder input. Eight rate/depth combinations pass offline encode/decode checks. Explicit selection only; no compatible physical receiver tested. V3/V4 and lossless extensions are not supported. |
| Opus (Android) | Not implemented | Implemented, lab-tested | 256 kbps CBR, 48 kHz stereo, 20 ms packets. |
| Opus (PipeWire) | Not implemented | Implemented, lab-tested | Separate vendor format; same stereo encoder configuration. |

The native build keeps Windows Bluetooth and pairing. The separate
[USB app](USB_FALLBACK.md) takes over the selected radio through WinUSB.
An encoder being present does not mean every headset supports its Bluetooth
format. Only matching advertised capabilities are selected.

Listening results are scoped to the tested hardware. The XM5 supports LDAC,
SBC and AAC; it cannot be used to test aptX or aptX HD. See
[feature status](FEATURE_STATUS.md) for the remaining acceptance work.

LDAC is lossy at every preset. Selecting 24- or 32-bit PCM input does not make it
lossless. Settings in the local build can select the Sony AOSP encoder or
serenecore, ecifircas's independent encoder. The Sony wrapper matches upstream output in the
tested offline cases. Sony AOSP also passed XM5 playback at all four sample rates, app-closed service restart, adapter replug and sleep/wake. Earlier listening results use serenecore. aptX and aptX HD use [libfreeaptx](../vendor/aptx); Opus uses
[Xiph.Org libopus](../vendor/opus). See [codec sources and licenses](CODEC_LICENSES.md).

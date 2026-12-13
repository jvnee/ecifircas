# ecifircas 0.1.0 preview 6

Windows 11 x64. This preview includes the current desktop interface, the
ecifircas audio-output name and updated native playback recovery.

## Downloads

- **ecifircas-Setup-0.1.0-preview.6.exe** installs the native desktop app,
  background playback service and test-signed audio drivers. It requires Windows
  Test Mode and Secure Boot off. The installer is unsigned; the drivers are not
  Microsoft signed.
- **ecifircas-USB-0.1.0-preview.6.zip** contains the USB app, codec files and an
  optional native installer for mode switching. Open `usb/ecifircas.exe` after
  extracting the whole ZIP, and keep its folders together. Taking over a
  supported radio needs administrator approval and disconnects its other
  Bluetooth devices. Stopping playback restores the Windows driver.
- **SHA256SUMS.txt** lists checksums for the release downloads.

There is no ARM64 package. Read the
[native setup](https://github.com/jvnee/ecifircas/blob/v0.1.0-preview.6/docs/SETUP.md),
[USB setup](https://github.com/jvnee/ecifircas/blob/v0.1.0-preview.6/docs/USB_SETUP.md)
and [upgrade guide](https://github.com/jvnee/ecifircas/blob/v0.1.0-preview.6/docs/UPGRADING.md)
before installing. The new Windows output is **Headphones (ecifircas Audio)**.

## Changes

- Renamed the apps, packages, service and Windows audio output to ecifircas.
- Updated the desktop, equalizer, tray panel, appearance settings and support tools.
- Corrected native producer and sender clock recovery so scheduling delays do
  not repeatedly move their sample clocks forward and accumulate queued audio.
  Actual starvation, overflow and stream changes retain their recovery paths.
- Reduced repeated completion-event allocation, device discovery and UI work.
  Five matched playback runs measured about 18% less service CPU on one PC.
  The USB preparation worker ran 2.47 times faster (2,009 to 812 ms), excluding
  driver handoff and headphone connection. Desktop idle CPU fell 57% in a
  separate comparison. These are workload-specific results on one PC.
- Added HFP Guard for the selected headphone's Windows call profiles. Use a
  separate microphone while it is enabled; Restore call audio reverses it.
- Included Sony AOSP and serenecore LDAC choices, experimental codec backends,
  per-device listening settings and reports users can review before sharing.

The tag and automatic source archive match this release's source. Third-party
libraries retain their licenses and bundled source notices.

## Checks and limits

The latest native service passed two consecutive 45-second observations with a
Sony WH-1000XM5 and UGREEN Barrot adapter: 91 matching playback windows, no new
underruns, clock resets or capture losses, and a clear, steady listening check.
This covers one PC, headset and session. It does not establish universal
compatibility or long-term stability. All 232 Rust tests passed in both default
and release modes, along with doc tests and Clippy.

Earlier USB listening checks covered LDAC at 48 kHz with both encoders, AAC
around 154–157 kbps, SBC bitpool 51 and 53, and XQ bitpool 27 and 38. The new USB
package still needs its own fresh hardware acceptance. High bitpool values can
produce silence or jitter on other receivers.

Use 48 kHz for USB LDAC. Higher-rate transitions have produced silence. AAC at
256 kbps remains unconfirmed on the XM5. USB noise controls and headset playback
gestures remain unconfirmed. aptX, LHDC V5 and Opus need matching hardware; their
offline checks do not establish receiver compatibility. A catalog entry for a
radio enables a guarded attempt and does not mean that radio was tested.

[Codec notes](https://github.com/jvnee/ecifircas/blob/v0.1.0-preview.6/docs/CODECS.md)
and [measurements](https://github.com/jvnee/ecifircas/blob/v0.1.0-preview.6/docs/PERFORMANCE.md)
describe the tested cases and remaining limits.

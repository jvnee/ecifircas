<img src="docs/assets/hero-white.svg" width="100%" alt="The ecifircas wordmark centered on white with a softly animated audio waveform.">

<p align="center">
  <a href="https://github.com/jvnee/ecifircas/releases/tag/v0.1.0-preview.7"><img src="docs/assets/download.svg" width="265" height="59" alt="Download for Windows"></a>
  <a href="docs/SETUP.md"><img src="docs/assets/guide.svg" width="265" height="59" alt="Read the setup guide"></a>
</p>

<p align="center">
  <a href="#the-desktop-app">The app</a> ·
  <a href="#two-ways-to-listen">Setup</a> ·
  <a href="#codecs">Codecs</a> ·
  <a href="docs/COMPATIBILITY.md">Compatibility</a>
</p>

Choose the Bluetooth codec, adjust the sound and see the bitrate as you listen.
ecifircas works with your Windows Bluetooth driver or takes over a dedicated USB adapter.

**Windows 11 x64 · Preview 7**
Both downloads include native and USB playback. Choose **Check Windows** to see Test Mode, Secure Boot and certificate status before installing anything.

| Download | Getting started |
| --- | --- |
| [Windows installer](https://github.com/jvnee/ecifircas/releases/download/v0.1.0-preview.7/ecifircas-Setup-0.1.0-preview.7.exe) | Run setup and choose a playback mode. The desktop apps appear in Start. |
| [Portable ZIP](https://github.com/jvnee/ecifircas/releases/download/v0.1.0-preview.7/ecifircas-Portable-0.1.0-preview.7.zip) | Extract the whole folder and open **Start.exe**. Keep the native and USB folders together. |

Native playback uses test-signed drivers. It requires Test Mode and Secure Boot off, which reduces Windows driver protection. USB playback leaves those settings alone and takes exclusive control of a supported adapter. Both modes need administrator approval for driver changes, even with the portable download. [Setup guide](docs/SETUP.md) · [Release notes](release/NOTES.md)

**Which mode should I choose?** Native keeps your mouse, keyboard and other Bluetooth devices connected. It requires Test Mode and Secure Boot off. USB leaves those settings alone but reserves one compatible adapter for audio.

<p align="center"><img src="docs/assets/setup.png" width="620" alt="Setup offers native playback, USB playback, Windows checks and repair."></p>

## Measured improvements

Native playback used **18% less service CPU** in five matched comparisons.
The USB preparation worker was **2.47 times faster** (2,009 to 812 ms), and
visible desktop idle CPU fell **57%** in a separate comparison. These results
cover specific workloads on one PC. Adapter handoff and headphone connection
are excluded from the worker timing. [Before-and-after measurements](docs/PERFORMANCE.md).

## The desktop app

Choose dark, light or your Windows theme. Playback stays on one page, with
live codec bitrate measured over one second, sample rate and the controls you use while listening.
Settings holds the equalizer, connection setup and support tools.

These screens show the current interface with example readings. Noise controls
have been tested with the Sony WH-1000XM5. Availability depends on the headphone
and playback mode.

<img src="docs/assets/desktop-playback-light.png" width="100%" alt="The ecifircas desktop in white, showing quality, noise control and audio format settings. A demonstration view with example readings.">

<details>
<summary>Compare the dark and light themes</summary>
<br>

<img src="docs/assets/desktop-themes.png" width="100%" alt="The ecifircas playback controls in dark and white themes.">

[Dark theme](docs/assets/desktop-playback-dark.png) · [Light theme](docs/assets/desktop-playback-light.png)

</details>

### Equalizer

The parametric equalizer supports up to twenty filters,
headroom control, bypass, and preset exchange with Equalizer APO. The graph
previews your curve. Apply sends it to playback. Native EQ keeps working with
the window closed. [Equalizer details](docs/EQUALIZER.md).

<img src="docs/assets/equalizer.svg" width="100%" alt="Parametric EQ with up to twenty filters. The animated curve illustrates the editor.">

<details>
<summary>See the equalizer editor</summary>
<br>

<img src="docs/assets/desktop-equalizer-light.png" width="100%" alt="The equalizer editor in white, rendered with a flat demonstration preset.">

[Dark editor](docs/assets/desktop-equalizer-dark.png) · [Light editor](docs/assets/desktop-equalizer-light.png)

</details>

### Playback controls

- Adaptive LDAC that backs off under a struggling link and raises quality after recovery.
- Quality, audio format and buffering preferences saved for each headphone.
- A compact tray panel for quick changes, without reopening the full window.
- Battery readings where the device exposes them, plus supported headphone controls.
- Playback reports you can review before sharing when a device is silent or cuts out.
- [HFP Guard](docs/HFP_GUARD.md) to disable the selected headphone's Windows call profiles. Use another microphone while it is enabled. Restore call audio reverses the change.

See [playback settings](docs/PLAYBACK.md) for tested behavior and remaining limits.

<img src="docs/assets/adaptive.svg" width="100%" alt="An illustrated LDAC quality sequence: High, Balanced, Low, then gradual recovery. This is an animation of the policy, not live telemetry.">

<details>
<summary>HFP Guard and listening settings</summary>
<br>

<img src="docs/assets/desktop-audio-light.png" width="100%" alt="ecifircas listening settings in white, including HFP Guard and the microphone tradeoff. A demonstration view.">

The guard changes only the selected headphone's Windows call profiles. It does
not promise a particular codec or sample rate. [How it works](docs/HFP_GUARD.md).

</details>

## Two ways to listen

<img src="docs/assets/playback-paths.svg" width="100%" alt="Native keeps Windows Bluetooth in charge. USB captures Windows output and controls one supported adapter.">

| | Native playback | USB playback |
| --- | --- | --- |
| With the window closed | The Windows service continues playback | The USB player continues in the tray |
| Setup | Test-signed native drivers; Test Mode and Secure Boot off | Supported USB radio; no ecifircas native driver or Test Mode needed |
| Start here | [Native setup](docs/SETUP.md) | [USB setup](docs/USB_SETUP.md) |

For native playback, pair your headphones in Windows, install the native preview,
and choose its output in Windows Sound. Once configured, turn on your headphones
and play music. You do not need to open the app for each session. Windows volume
and mute work with that output.

USB playback disconnects other devices using the selected adapter. Stopping USB
playback restores its Windows driver. Use the playback-mode control in Connection
settings to switch paths. Restore Windows Bluetooth in an older USB app before
changing to this version.

Upgrading from an earlier installation? Follow the [upgrade guide](docs/UPGRADING.md)
before installing the renamed drivers. The new Windows output is **Headphones (ecifircas Audio)**.

<details>
<summary>Native setup and audio flow</summary>
<br>

<img src="docs/assets/setup-steps.svg" width="100%" alt="Native setup: pair in Windows, install native playback and choose its Windows audio output.">

<img src="docs/assets/connection.svg" width="100%" alt="An animated illustration of native audio moving from Windows through ecifircas and Windows Bluetooth to headphones. Not live status.">

</details>

## Codecs

| Codec | Bitrate (kbps) | Sample rate (kHz) | PCM input | Playback |
| :--- | :--- | :--- | :--- | :--- |
| LDAC | 330 / 660 / 990 | 48 / 96 | 16 / 24 / 32-bit | Native + USB |
| LDAC | 303 / 606 / 909 | 44.1 / 88.2 | 16 / 24 / 32-bit | Native + USB |
| SBC | 345 at bitpool 51 | 48 | 16-bit | Native + USB |
| SBC XQ | 492 at bitpool 38 | 48 | 16-bit | Native + USB |
| AAC-LC | Up to 256 | 48 | 16-bit | Native + USB |
| aptX | 384 | 48 | 16-bit | Native + USB |
| aptX HD | 576 | 48 | 24-bit | Native + USB |
| LHDC V5 | 400 | 44.1 / 48 / 96 / 192 | 16 / 24-bit | Native + USB |
| Opus (Android and PipeWire) | 256 | 48 | 32-bit float | USB |

Your headphones must support the codec. **Start with 48 kHz for USB LDAC.**
Switching between 88.2 and 96 kHz can leave some headphones silent.
AAC depends on packet size. The XM5 played at about 154 to 157 kbps.
PCM input describes the samples before compression. LDAC is lossy at every setting.

[Choosing a codec](docs/CODECS.md) · [Codec sources and licenses](docs/CODEC_LICENSES.md)

## Will it work with my headphones?

The most-tested combination is the Sony WH-1000XM5 with a UGREEN Barrot
`33FA:0010` adapter. Native listening checks covered Windows volume/mute,
headphone gestures, battery, Sony noise controls and recovery after service
restart, adapter removal and sleep/wake.

Native playback uses the installed Windows radio driver, including on laptops.
USB setup checks 37 hardware IDs. It shows the adapter name and ID before you make a change.
Only the UGREEN Barrot above has been tested here. Use native playback if your radio needs the Windows driver.

Read the [compatibility notes](docs/COMPATIBILITY.md) before choosing a download.
If playback fails, try a safe preset and use the app's report. Add your headphone
model, radio hardware ID and what you heard, then review it before sharing a
[compatibility report](https://github.com/jvnee/ecifircas/issues/new?template=compatibility.yml).

For cutouts or silence, start with the [short troubleshooting guide](docs/TROUBLESHOOTING.md).

USB noise controls and headset playback gestures remain unconfirmed. Use the
headphone's own noise-control button or companion app when those controls are
unavailable. Native Sony noise controls were tested with the WH-1000XM5.

<details>
<summary>Build and contribute</summary>
<br>

```powershell
cargo fmt --all -- --check
cargo build --locked --workspace --all-targets
cargo clippy --locked --workspace --all-targets -- -D warnings
cargo test --locked --workspace --all-targets
```

The desktop apps are in `app`, the native service is in `crates/native-profile`,
and the drivers are in `driver/windows`. See [build status](docs/STATUS.md),
[feature status](docs/FEATURE_STATUS.md) and the [driver interface](docs/DRIVER_IOCTL.md).

Issues and pull requests are welcome. Report security concerns privately using
[SECURITY.md](SECURITY.md). You can use and modify the project under the [MIT license](LICENSE). Keep the copyright and license notice with copies. Bundled components have [separate licenses](docs/CODEC_LICENSES.md).

</details>

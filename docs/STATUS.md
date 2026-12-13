# Build status

The current release is `v0.1.0-preview.5` for Windows 11 x64. It includes the
updated desktop and native clock-recovery correction. Experimental codecs and
new hardware combinations still need receiver checks.

## Native playback

ecifircas adds a Windows audio output and a Bluetooth audio profile. Its service
encodes LDAC in the background while Windows keeps the adapter and pairing.
The desktop app handles setup, settings and diagnostics.

The published native path uses the 990 kbps preset. It has been tested at
48 kHz stereo with a WH-1000XM5 and UGREEN Barrot `33FA:0010` adapter on one PC.
LDAC remains lossy at this preset.

| Acceptance history | Result |
| --- | --- |
| Continuous playback | Steady after capture buffering and scheduling fixes |
| Windows volume and mute | Passed |
| Headset play/pause and track controls | Passed with the tested player |
| Service restart with headphones connected | Playback returned cleanly |
| Adapter removal during playback | Playback returned automatically and stayed steady |
| Adapter removal while playback was paused | Playback returned automatically after resuming |
| Windows sleep/resume | Playback returned automatically and stayed steady |
| Battery display | Windows reported 90%; the value appeared inside the icon |
| Updated diagnostics service | Steady playback confirmed after its restart |
| Latest clock-recovery runtime | Two 45-second checks; 91 matching windows, no new loss/reset counters; clear, steady listening |

These results cover the local acceptance build. A fresh installation on another
PC and testing with other headphones and adapters remain open. Profile rebinding
also needs a separate acceptance check. Earlier builds passed power-on reconnect
and playback after reboot; those results do not replace testing the latest build.

## Desktop controls

The native app shows the configured headphones, Windows battery report and
measured codec throughput. Throughput comes from completed one-second windows;
stale readings clear instead of remaining on screen. Battery updates depend on
what the device reports to Windows. A missing value appears as unavailable.

Diagnostics shows buffer interruptions, sender lateness and send duration.
Windows manages radio signal and AFH; the native profile exposes neither metric.
The tray app can close without stopping playback.

The updated local build adds a shared device panel and tray controls for quality,
pause/resume and reconnect. Automatic LDAC responds to delivery pressure; manual
tiers stay locked within the media-channel limit. Preferences are stored per
device. Latency presets change capture and sender reserves through an orderly
reconnect. [Playback settings](PLAYBACK.md) explains the controls.

Policy, persistence failure, device isolation, strict control messages, pipe
shutdown and encoder tier transitions pass automated tests. The updated service
also passed ordinary-user control access and live 660/990 kbps selection with
steady listening. Latency changes briefly reconnect audio, as designed. Longer
listening with the smaller reserves, adaptive downshifts under pressure and
saved preferences across a service restart still need acceptance. Compatibility
reports are reviewed locally before sharing.

Audio format controls passed capture conversion at 44.1, 48, 88.2 and 96 kHz.
The local XM5 listening test passed at 44.1 and 96 kHz. PCM-depth controls and
the mono voice-bandwidth comparison have automated coverage; their listening
acceptance remains open. The comparison keeps LDAC transport and does not claim
to reproduce a hands-free codec.

## Source checks

All 232 Rust tests passed in default and release modes. Doc tests and Clippy
with warnings denied passed. The original test/check files were preserved.
Windows checks cover recovery, runtime integrity, device identity, battery
matching, stale measurements, UI state and tray cleanup. GitHub runs the checks
on each push.

Local captures, pairing data and detailed development notes are kept outside the
repository. See [setup](SETUP.md), [compatibility](COMPATIBILITY.md) and
[security](../SECURITY.md) for installation requirements and reporting guidance.

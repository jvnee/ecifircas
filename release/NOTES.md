# ecifircas 0.1.0 preview 7

**Windows 11 x64** · Both downloads include native and USB playback.

[Download setup](https://github.com/jvnee/ecifircas/releases/download/v0.1.0-preview.7/ecifircas-Setup-0.1.0-preview.7.exe) for Start menu access, or [download the portable ZIP](https://github.com/jvnee/ecifircas/releases/download/v0.1.0-preview.7/ecifircas-Portable-0.1.0-preview.7.zip), extract it and open **Start.exe**.

![Choose a playback mode](https://raw.githubusercontent.com/jvnee/ecifircas/v0.1.0-preview.7/docs/assets/setup.png)

## What changed

- **Check Windows** shows active Test Mode, Secure Boot and both certificate stores. You can inspect the certificate or install missing entries.
- **Native playback** guides you through headphone selection, driver setup and Windows Sound. Setup preserves recognized service backups that previously blocked reinstalling.
- **USB playback** lists detected adapters, hardware IDs and compatibility. Choose an adapter before opening the player. Restore Windows Bluetooth when you finish.
- **Repair or remove** checks the playback service and audio output, helps resume native playback and provides separate removal options.

- **USB diagnostics** shows connection steps, signal and channel use where available. Save a snapshot to share without raw logs. Setup checks 37 USB IDs. New entries are experimental.
- **Languages** now covers common desktop controls in 22 languages and key setup choices in 10. Some instructions and security prompts remain in English.

## Before installing

The installer is unsigned. Compare your file with SHA256SUMS.txt. Native drivers are test-signed and require Test Mode with Secure Boot off. Test Mode reduces driver protection across Windows. Boot changes require explicit approval and a restart. Setup never changes Secure Boot. USB mode needs a supported controller and temporarily disconnects other devices on that adapter.

This is a preview. Native repair and playback were confirmed on one XM5 and Barrot setup. New boot changes, clean installation on a second PC and the complete USB handoff still need hardware testing. The portable edition still requires administrator approval for driver changes.

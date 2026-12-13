# Set up ecifircas

This preview adds a Windows audio output for headphones that support LDAC.
Once installed, a background service reconnects when you turn the headphones on.
You can close the installer and the ecifircas app.

## What you need

- Windows 11 on an x64 PC, with administrator access.
- LDAC headphones paired through Windows Bluetooth.
- A working Windows Bluetooth driver. The tested adapter is the UGREEN
  Bluetooth 5.4 with Barrot USB ID `33FA:0010`.
- Windows Test Mode. The drivers carry a local test signature, not a Microsoft
  production signature.

Other brands and Windows-compatible adapters are experimental. The installer lets you select a paired Classic Bluetooth audio device and shows its Windows radio. Only the XM5/UGREEN combination has been physically tested.
The preview 5 build includes automatic and manual LDAC quality, audio
format controls, EQ and HFP Guard. See the download notes for which package has
completed acceptance checks. LDAC is lossy, including at 990 kbps.

If an earlier native version is installed, follow the [upgrade guide](UPGRADING.md)
before installing the renamed package. The new output is **Headphones (ecifircas Audio)**.

## 1. Prepare Windows

Skip this section if Test Mode is already enabled.

Test Mode relaxes Windows driver-signature enforcement. Secure Boot normally
prevents enabling it. Use this preview only on a PC where you accept that change.
Do not disable antivirus or memory integrity to install ecifircas. If your PC
blocks the preview, keep your existing audio driver.

If device encryption or BitLocker is enabled, save your recovery key before
changing firmware settings. A Secure Boot change can trigger recovery.

1. In your PC's firmware settings, turn Secure Boot off. The steps depend on the
   PC manufacturer. Boot back into Windows.
2. Open Terminal or Command Prompt as administrator and run:

   ```cmd
   bcdedit /set testsigning on
   ```

3. Restart Windows. A Test Mode watermark usually appears on the desktop.

ecifircas does not change these boot settings for you. Microsoft's
[test-signing documentation](https://learn.microsoft.com/windows-hardware/drivers/install/the-testsigning-boot-configuration-option)
explains how Windows handles this setting.

## 2. Install

1. Pair your headphones in Windows Bluetooth settings and leave them turned on.
2. Download the native setup EXE from
   [Releases](https://github.com/jvnee/ecifircas/releases/tag/v0.1.0-preview.5).
3. Open the EXE and select your headphones. Read the test-certificate notice,
   check the consent box, and choose **Install native playback**. Approve the
   Windows administrator prompt.
4. When setup finishes, open **Windows sound** and select
   **the installed headphone output** as your output.
5. Play music. If Windows requested a restart, restart before testing playback.

Setup verifies the bundled files, adds the two local test certificates, installs
the selected headset audio profile and ecifircas output, and registers the background service.
Your Bluetooth radio keeps its Windows driver. Other Bluetooth devices stay on
the Windows stack. The EXE is unsigned, so Windows may show an unknown-publisher
warning. Check the release's SHA-256 checksum before deciding whether to run it.

The installer has been built and its package checked. A clean installation on a
second PC has not been tested. The underlying driver and service passed native
playback, Windows volume/mute, headset power-cycle, and reboot tests on one PC.

## 3. Listen

Keep **the installed headphone output** selected in Windows Sound. Turn your headphones on
normally. Windows connects the headset and the background service starts LDAC.
The app can stay closed. Windows volume and mute control the output.

After a restart, sign in, start your music, and turn the headphones on. There is
no need to open ecifircas or approve an administrator prompt for each session.

To use speakers or wired headphones, select that output in Windows Sound.

## Remove it

Open the same EXE and choose **Remove playback**. Approve the administrator
prompt and restart Windows. Setup stops and removes the background service,
restores the Microsoft headset audio profile, and removes the ecifircas audio device.

The local test certificates and staged driver packages remain installed after
removal. They may still be in use until restart. This preview does not
automatically delete them or change Secure Boot.

Once ecifircas is removed, run this in an administrator terminal to turn Test Mode
off, then restart:

```cmd
bcdedit /set testsigning off
```

Re-enable Secure Boot in firmware if you disabled it for this test.

## If music does not play

The app's **Diagnostics** button shows native service status and recent Windows
Application-log events. Bluetooth addresses and user-folder paths are redacted
from its copyable report; review the text before posting it. The native profile
does not expose raw HCI capture, RSSI or AFH controls. Windows manages the radio.

When playback is installed, closing or minimizing the app keeps it in the system
tray. Use its menu to reopen it or choose **Exit app**. Exiting does not stop the
Windows playback service. Update checks run on launch and daily while the tray
app runs; **Updates** opens the official download page for a newer build. Driver
updates are not installed silently.

- Check that Windows is using **the installed headphone output** and is not muted.
- Keep the headset close to the adapter. Try Automatic or Balanced quality if
  your build exposes those controls and High breaks up.
- Turn the headphones off for ten seconds, then on again.
- If setup fails, check the log location shown by the setup window. Read the message
  before retrying. If Windows requests a restart, restart first.
- If Windows cannot pair your headphones, restore/remove ecifircas before changing the
  pairing. Avoid switching between old WinUSB builds and this native preview.

Report your Windows build, adapter hardware ID, headset model, and the error
message in a [GitHub issue](https://github.com/jvnee/ecifircas/issues). Remove
Bluetooth addresses, account names, and other personal details from logs first.

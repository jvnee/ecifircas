# Set up ecifircas

Native playback adds a Windows audio output for Classic Bluetooth headphones.
Once installed, a background service reconnects when you turn the headphones on.
You can close the installer and the ecifircas app.

## What you need

- Windows 11 on an x64 PC, with administrator access.
- Bluetooth stereo headphones paired through Windows Bluetooth.
- A working Windows Bluetooth driver. The tested adapter is the UGREEN
  Bluetooth 5.4 with Barrot USB ID `33FA:0010`.
- Windows Test Mode. The drivers carry a local test signature, not a Microsoft
  production signature.

Other brands and Windows-compatible adapters are experimental. The installer lets you select a paired Classic Bluetooth audio device and shows its Windows radio. Only the XM5/UGREEN combination has been physically tested.
For other headphones, start with SBC or choose a [codec](../README.md#codecs) they support.

If an earlier native version is installed, follow the [upgrade guide](UPGRADING.md)
before installing the renamed package. The new output is **Headphones (ecifircas Audio)**.

## 1. Check Windows

Open the [installer](https://github.com/jvnee/ecifircas/releases/tag/v0.1.0-preview.7) or extract the portable ZIP and open **Start.exe**. Select **Check Windows**. This page checks the active boot configuration and looks for this build’s exact certificate in Trusted Root and Trusted Publishers.

If Test Mode is off, read [Microsoft’s guidance](https://learn.microsoft.com/windows-hardware/drivers/install/the-testsigning-boot-configuration-option) first. Test Mode relaxes driver signature enforcement across the PC. If you use BitLocker or device encryption, save your recovery key before making boot changes.

With Secure Boot off, **Enable Test Mode** shows the command. Review it and choose **Run as administrator** if you accept the change. Restart Windows yourself, reopen setup and confirm **Active**. Setup never changes firmware. If you want to keep Secure Boot on, choose [USB playback](USB_SETUP.md).

## 2. Install

1. Pair your headphones in Windows and keep them nearby.
2. Choose **Native playback**, select the headphones and click **Review setup**.
3. Review the certificate, accept the experimental drivers and choose **Install playback**. Approve the Windows prompt.
4. Select **Headphones (ecifircas Audio)** in Windows Sound and play music.

Setup adds missing certificate entries during installation. You can also choose **Check Windows → Install missing certificate** separately. When both stores show **Verified**, choose **View certificate** to inspect the signer. If the service or output is missing, use **Repair or remove**. Reinstalling a certificate alone cannot restore a missing service.

The installer is unsigned. Verify the download against SHA256SUMS.txt before running it. The drivers are test-signed. A clean installation on a second PC still needs testing.

## 3. Listen

Keep **the installed headphone output** selected in Windows Sound. Turn your headphones on
normally. Windows connects the headset and the background service starts LDAC.
The app can stay closed. Windows volume and mute control the output.

After a restart, sign in, start your music, and turn the headphones on. There is
no need to open ecifircas or approve an administrator prompt for each session.

To use speakers or wired headphones, select that output in Windows Sound.

## Remove it

1. Choose **Repair or remove → Remove native playback**. Keep your adapter connected while Windows restores its original audio driver.
2. Restart Windows. Return to **Repair or remove → Finish cleanup** if offered. Setup only removes certificate entries it recorded adding. Windows may retain staged driver packages.
3. If other drivers do not need Test Mode, choose **Check Windows → Turn off Test Mode**. Restart again and restore your previous Secure Boot setting if you changed it.
4. To remove the desktop apps, open **Repair or remove → Uninstall desktop apps**. For portable use, delete the extracted folder after removing playback. Preferences and recovery records stay on the PC.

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

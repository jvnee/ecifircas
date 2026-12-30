# USB playback

Open the installer, or extract the portable ZIP and run **Start.exe**. USB mode temporarily takes over one adapter. If your keyboard or mouse uses Bluetooth, have a wired alternative ready.

1. Choose **USB playback**. Check the detected adapter name and USB hardware ID. Select a listed adapter. If you connect a different dongle, choose **Refresh adapters**. Unlisted devices stay with Windows.
2. Choose **Continue**, then open USB playback. If native playback is active, **Switch to USB** asks Windows to release it first.
3. Confirm the adapter and headphones in **Connection**. A USB window that was already open keeps its existing selection. Use **Connect and play** for a saved USB pairing. For a new pairing, put the headphones in pairing mode and use **Pair and play**. Pairing can replace the Windows pairing.
4. Approve the Windows prompt and start music. When finished, select **Restore Windows Bluetooth** before unplugging the adapter.

USB playback does not require the native test-signed drivers, Windows Test Mode, or disabling Secure Boot. It does need a supported Bluetooth controller and administrator approval to change that controller's driver. Some controllers need firmware initialization that this preview does not yet provide.

The selected adapter belongs to ecifircas while USB playback runs. Other Bluetooth devices using that adapter will disconnect. Closing the window keeps playback in the tray. **Stop playback**, **Restore Windows Bluetooth**, or **Exit and stop USB playback** returns the adapter to Windows.

## Audio playing through speakers too

USB captures the selected Windows output, so a physical output can also play
locally. For headphone-only listening, select a virtual output in Windows Sound
before connecting USB playback. If capture is already running, use Reconnect
after changing the output.

The app includes **Use ecifircas virtual output** and **Restore previous
output** under **Shortcuts & routing**. The ecifircas output is present only if its
native audio endpoint was installed earlier. Other virtual outputs can be chosen
in Windows Sound; USB mode does not itself require native test drivers.
These buttons preserve the previous Windows output choices. They do not mute
speakers or change application-specific output selections.

## Switching modes

In **Settings → Connection → Playback mode**, choose **Use USB** or **Use native**.

Switching from native pauses its service and restores the headphone's Microsoft audio profile. The installed native drivers and audio endpoint remain available for switching back. Windows may require a restart for a driver change; the app stops the handoff if that happens.

Switching back stops USB playback, disables its sign-in playback task if enabled, and verifies adapter recovery before resuming the native service. If native playback has never been installed, the native setup window opens instead. Native mode still requires the test-signing setup described in [the setup guide](https://github.com/jvnee/ecifircas/blob/main/docs/SETUP.md).

USB pairing can replace the headphone's saved Windows key. If Windows cannot reconnect afterward, remove that headphone's old Windows pairing and pair it again. A changed headset entry may need native setup again. Switching modes cannot guarantee that both separate pairing keys remain valid.

If a switch fails, keep both apps installed. Follow the recovery message and use **Restore Windows Bluetooth** before trying native again. Share the app's compatibility report if your controller is not supported.

## Choosing a codec

Start with the safe SBC preset for an unfamiliar headset. The codec list reflects what this app can encode; the receiver must also advertise that format. If the chosen format is rejected, use a supported codec rather than forcing a higher setting.

For LDAC, choose serenecore or Sony AOSP in the playback controls. Both are included in the complete USB bundle. Begin at 48 kHz and Balanced quality before trying higher rates. A higher sample rate cannot restore detail missing from the source.

CMF Buds Pro 2 and the Realtek `13D3:3558` onboard radio still need a physical test together. Their presence in the device list is not a playback pass. USB ANC/Ambient controls for these earbuds are not connected in this build; use the earbuds or Nothing X.

If music is silent or breaks up, return to the safe preset and copy a compatibility report from Settings. Add the headphone model, the selected quality and what you heard. Review the report before sharing it. Keep the entire bundle when sending it to someone else; sending only `ecifircas.exe` leaves out the playback engine and encoders.

See [playback troubleshooting](TROUBLESHOOTING.md) for a short listening check and
the information to include in a report.

## Adapter check and recovery

Connection settings show whether the selected controller is tested, experimental or not enabled for USB. A catalog entry allows a guarded setup attempt; it does not guarantee every firmware or headphone combination works. Unsupported controllers stay on their Windows driver.

Use **Restore Windows Bluetooth** on the main playback page to stop USB audio and return the adapter to Windows. The same button retries an unfinished restoration.

The bitrate display measures codec payload sent over a one-second window and refreshes while playback is active. It is not the source-file bitrate or a prediction of radio quality.

## HFP Guard

Settings → Audio & encoding includes HFP Guard for the headphone selected in
Windows. USB takeover already prevents Windows call audio from using that
adapter. Restore Windows Bluetooth before changing call profiles. Protection
disables the headphone microphone, so choose another microphone in your chat
app. Restore call audio reverses the profiles changed by ecifircas.

See the [guard details](https://github.com/jvnee/ecifircas/blob/main/docs/HFP_GUARD.md)
and [upgrade instructions](https://github.com/jvnee/ecifircas/blob/main/docs/UPGRADING.md)
before replacing an older native installation.

## Check the connection

Open **Diagnostics** during USB playback. Refresh after a dropout to see the connection steps, recent bitrate and signal readings. The signal number is relative to the controller’s preferred range. A negative value means the signal is below that range.

If the adapter reports its frequency hopping map, choose your 2.4 GHz Wi-Fi channel to estimate how many Bluetooth channels overlap a 20 MHz Wi-Fi channel. This cannot tell you whether Wi-Fi caused a dropout. The controller still chooses which channels to use.

**Save snapshot** writes the displayed measurements to a text file. Review it before sharing. The local log may include device details, so the save button is unavailable in that view.

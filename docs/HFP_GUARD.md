# HFP Guard

Open Settings, then Audio & encoding, and select **Protect stereo** under
**HFP Guard**. Approve the Windows prompt. Protection applies only to the
headphone selected in the app.

Windows normally switches Classic Bluetooth headphones from stereo A2DP to
mono HFP when an application opens their microphone or requests communications
audio. HFP uses a narrow speech bandwidth, typically 8 or 16 kHz.

The guard disables that headphone's enabled Hands-Free and legacy Headset
services. It leaves the adapter, stereo audio and media controls enabled.
Use your computer's microphone or a separate USB microphone in games and calls.
The guard does not improve the headphone microphone or force a particular codec,
bitrate or sample rate.

**Restore call audio** enables only the call profiles that ecifircas changed.
A recovery record is written before each change and retained if Windows rejects
or fails to confirm it. Protection persists with the app closed. Reconnect the
headphones if Windows keeps an already-open call stream alive after a change.
Restore call audio before removing the app if you want to use that microphone.

During USB playback, Windows cannot open HFP on the adapter controlled by
ecifircas. Restore Windows Bluetooth before changing Windows call profiles.
Connections through another adapter, another computer or a multipoint phone
are outside this setting's control. LE Audio is a different transport.

Profile isolation and interrupted-change recovery pass automated checks. Live
game, microphone and restoration tests are still needed on physical devices.

References: [Windows Classic Bluetooth audio](https://learn.microsoft.com/en-us/windows-hardware/drivers/bluetooth/bluetooth-classic-audio),
[per-device service configuration](https://learn.microsoft.com/en-us/windows/win32/api/bluetoothapis/nf-bluetoothapis-bluetoothsetservicestate).

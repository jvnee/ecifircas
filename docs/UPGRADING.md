# Move to ecifircas

The app, audio output, service, codec DLLs and driver packages now use the
ecifircas name. The Windows output in the new native package is
**Headphones (ecifircas Audio)**.

If preview 6 native playback is working, leave the service in place. Use the new setup to check Windows and open playback. Exit the older tray window first. To replace native drivers, remove playback with the original installer and restart before reinstalling.

For older installations under a different name:

1. Stop USB playback and use Restore Windows Bluetooth in the previous app.
   Disable its Windows sign-in playback task if you enabled one.
2. If native playback was installed, open its original installer and choose
   Remove playback. Restart Windows when requested. Keep the original installer
   until Windows Bluetooth and ordinary audio work again.
3. Extract the complete ecifircas bundle. For native playback, run the new setup
   and select the ecifircas output in Windows Sound. For USB playback, open
   `usb/ecifircas.exe` and follow the connection instructions.

The new installer refuses to install over the previous native service. Its
driver and certificate recovery records belong to that installation; replacing
their names in place would make removal unsafe. The old installation is not
removed automatically. Pairing is not changed by extracting the new build.

Existing local binaries and Windows device names do not change when the source
repository is renamed. The new driver name appears after installing the new
native package. This remains a test-signed preview, not a Microsoft-signed
production driver.

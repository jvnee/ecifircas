# USB codec and build notes

For setup, pairing and recovery, see [USB playback](USB_SETUP.md). These notes cover codec options and building the USB app from source.

## SBC controls

Capture polling is independent of packet duration. The USB engine requests a
100 ms WASAPI buffer and drains it every 2 ms between encode deadlines; it scopes
Windows' finer timer resolution to active playback. These defaults apply to all
codecs and receivers. Users do not need to tune capture timing for each speaker.

Choose **SBC** or **SBC XQ** and open **Format options** for block size
(4/8/12/16), subbands (4/8), and Loudness/SNR allocation. These are negotiated with the receiver;
reconnect after changing them. Unsupported formats are rejected instead of
being silently substituted.

The bitpool slider updates the active encoder during playback. Its range is
limited by the negotiated receiver range, the encoder, and the media packet size.
**Override device maximum** allows media frames above the advertised maximum;
enable it and reconnect before selecting higher values. Signalling retains the
receiver's accepted range so enabling the option does not itself require the
receiver to accept a higher advertised limit. The speaker may still reject or
drop higher-bitpool audio. Valid SBC frame and output-buffer limits remain enforced.
With eight subbands, the implementation supports up to 250 for stereo/joint
stereo, or 128 for dual channel. Four subbands lower those limits. The negotiated
packet size can reduce them further. These are bitpool numbers, not kbps.

SBC XQ starts at bitpool 38 in dual channel. Custom values change the actual
bitrate. The app reports the active channel mode and a three-second send average.

## LHDC V5 builds

Use `app/build.ps1 -IncludeLhdc` with Zig available to include the experimental
LHDC encoder and its license/source bundle. Choose **LHDC V5 · experimental**
in the codec picker. Auto selection continues to prefer the established codecs.

The initial format is 400 kbps, 48 kHz stereo, with 16/24-bit input selected from
the receiver's advertised V5 capabilities. V3/V4, higher sample rates, adaptive
LHDC and lossless extensions are not implemented. Negotiation, packet limits,
DLL loading and independent decoding have lab coverage. No physical LHDC
receiver has been tested; the XM5 does not support this codec.

## Opus builds

Build with `app/build.ps1 -IncludeOpus` and Zig available. The build downloads
libopus 1.6.1 from Xiph.Org and verifies its published SHA-256 before compilation.
Choose **Opus (Android)** or **Opus (PipeWire)** in the grouped codec picker. They
are distinct Bluetooth formats and require a receiver advertising that exact
format. Both use 48 kHz stereo, 20 ms frames and 256 kbps CBR. Opus is not part of
the native Windows service.

Protocol tests cover negotiation, unsupported capabilities, MTU rejection and
RTP clock rollover. `tools/check-opus.c` loads the built DLL and checks 50 packets
through the upstream decoder, stereo isolation, and invalid input handling.
No Opus-capable headphones have had a physical test yet.

## Run the checks

Use PowerShell 7 from the repository root. The two PowerShell probes work without Rust. The remaining checks need Rust 1.85 or later, plus `rustfmt` and `clippy`.

```powershell
./tools/probe-winsock.ps1
./tools/measure-loopback.ps1 -TestTone
cargo fmt --all -- --check
cargo build --locked --workspace --all-targets
cargo clippy --locked --workspace --all-targets -- -D warnings
cargo test --locked --workspace --all-targets
```

Build and run the Windows release diagnostic from the same directory.

```powershell
cargo build --locked --release -p bt-hci --example probe-winusb
& .\target\release\examples\probe-winusb.exe --status
```

`--status` reads the radios Windows owns without switching drivers. To probe a controller that already uses WinUSB, pass its USB interface path. Use `--inquiry` for a Classic scan, `--name <12-digit Bluetooth address>` to check a name, or `--link <12-digit Bluetooth address>` to test opening and closing the Classic data link. `--avdtp <12-digit Bluetooth address>` checks audio capabilities and uses a saved ecifircas bond when one exists.

`--pair <12-digit Bluetooth address>` creates an ecifircas bond and reads audio capabilities. Run it from a terminal so you can confirm the pairing. Use `--yes` for a scripted test you have already approved. ecifircas encrypts link keys with Windows DPAPI and keeps them separate from Windows pairings.

Append `--clip <file.ldac>` to `--pair` or `--avdtp` to try a short reference tone over a secured link. The probe accepts up to 10 seconds of raw stereo LDAC frames at one sample rate. See the [reference clip instructions](LDAC_BITSTREAM.md#reference-playback-clips) for generating a quiet test file.

For an experimental Windows audio stream, append `--loopback 660` or `--loopback 990` to `--avdtp` after creating an ecifircas bond. Windows loopback uses the default multimedia output and needs a 48 kHz stereo mix. Run the executable with just `--audio-format` to check the mix without recording audio or taking over the Bluetooth adapter. Stop a live stream with Ctrl+C or use `--seconds 30` for a timed test. Both bitrates played Windows music through the UGREEN Barrot and XM5 in separate 30-second tests.

The loopback probe plays a quiet 440 Hz tone with `-TestTone` and reports audio levels. For the Barrot controller probe and remaining physical tests, see the [build status](STATUS.md). See [decisions](DECISIONS.md), [specification notes](SPEC_NOTES.md), and the [LDAC bitstream notebook](LDAC_BITSTREAM.md) for engineering context.

To use the workspace-local Rust toolchain on this machine, set these variables in your PowerShell session before running the Cargo commands:

```powershell
$env:RUSTUP_HOME = Join-Path $PWD '.toolchain/rustup'
$env:CARGO_HOME = Join-Path $PWD '.toolchain/cargo'
$env:Path = "$(Join-Path $env:CARGO_HOME 'bin');$env:Path"
```

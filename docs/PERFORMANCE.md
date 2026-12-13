# Performance

The improvements below were measured on one Windows 11 PC. Each number applies
 to the stated workload; there is no single speed multiplier for the whole app.

| Workload | Before | After | Improvement |
| --- | --- | --- | --- |
| Native playback CPU, median share of one core | 6.19% | 5.06% | 18% less CPU |
| USB adapter preparation worker | 2,009 ms | 812 ms | 2.47 times faster |
| Twenty native setup refreshes | 291.2 ms | 171.3 ms | 1.70 times faster |
| Visible desktop idle CPU over six seconds | 547 ms | 234 ms | 57% less CPU |
| Construct 200 settings panels | 1,750.0 ms | 625.7 ms | 2.80 times faster |

USB preparation timing excludes driver handoff, restoration verification and
the headphone connection. The settings-panel result measures repeated component
construction, not application startup. Startup measurements overlapped; these
runs do not establish a launch-speed improvement.

## Native playback

Five matched, alternating pairs measured 25 seconds of service CPU per
observation, using Sony AOSP LDAC High, 48 kHz, 24-bit processing and Stable
buffering with continuous Windows music. Median CPU fell from 6.1874% to 5.0616%
of one core. The ranges were 5.7486–6.3743% before and 3.9987–5.2477% after.

The ten matched observations contained 258 matching stream windows with no new
underruns, clock resets or capture losses. One interrupted baseline observation
failed its continuous-playback guard and was excluded from CPU statistics;
its failure was retained in the local records. Music was continuous, but the
PCM was not identical between observations. Results depend on the PC and source.

The release also corrects producer and sender clock recovery after scheduling
delays. Real starvation, overflow and stream changes still trigger recovery.
The packaged service passed a subsequent 90-second XM5 check: 91 matching
playback windows, no new underruns, clock resets or capture losses, and clear,
steady listening. That check confirms one session, not universal stability or
an additional CPU improvement.

## Encoder and audio processing

Seven rounds of 5,000 encoded hops per rate compared the retained serenecore
encoder against its frozen earlier implementation:

| Sample rate | Before, microseconds per frame | After | Faster |
| --- | --- | --- | --- |
| 44.1 kHz | 36.59 | 11.51 | 3.18 times |
| 48 kHz | 30.00 | 10.65 | 2.82 times |
| 88.2 kHz | 47.44 | 16.50 | 2.87 times |
| 96 kHz | 46.63 | 16.56 | 2.82 times |

The differential check produced 12,288 bit-identical frames. These are encoder
compute timings, excluding capture, Bluetooth transport and receiver latency.
They do not establish that every receiver supports every rate.

PCM quantization passed 6,147,690 exact-bit comparisons covering processing
depths, rounding boundaries, clipping and non-finite inputs. Synthetic 24-bit
f64 quantization took 28.58 ms instead of 83.70 ms for 4,194,304 samples.
No separate live-service CPU gain is claimed for that change.

## Desktop work

Settings construction now shares immutable shortcut choices instead of eagerly
creating 148 item controls. Native setup refresh reuses its bound-headset query
within each call. Closed disclosures stop measuring hidden children, and EQ
selection changes reuse an unchanged response curve.

The desktop idle result came from five alternating process pairs. Component
measurements exclude animation settling and physical display latency. Some
work is deferred until a panel opens: an earlier desktop comparison measured
first EQ opening at 78 ms instead of 50 ms. Reduced idle work does not make
every interaction faster.

## Verification

All 232 Rust tests passed in both default and release modes, together with doc
tests and warnings-denied Clippy. Packaging checks verify runtime hashes,
embedded payloads and public-file privacy. The new USB package still needs
fresh hardware acceptance; earlier listening results are listed in
[codec notes](CODECS.md).

The repository includes [desktop workload measurement](../tools/measure-app-workload.ps1)
and an encoder timing example:

```powershell
cargo run --release -p ldac-core --example encoder-performance
```

Measure with the same hardware, format and workload when comparing builds.
These timings do not measure acoustic latency or promise the same gains on
another computer.

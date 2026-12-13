# Feature status

Preview 6 includes the updated desktop and codec controls. The notes below
separate completed checks from unresolved hardware acceptance. The latest native
clock-recovery runtime passed a 90-second XM5 check with no new loss/reset
counters; this does not replace the other checks listed here.

## Native Windows playback

The local build adds automatic LDAC quality, manual quality selection, saved
device preferences, latency presets and playback controls in a compact tray panel.
Audio-format controls select capture rate and pre-encoding PCM depth. A separate
voice-bandwidth comparison filters to mono while keeping the LDAC transport.
Automatic quality responds to delivery delays and buffer interruptions. Windows
does not expose signal strength through this profile. See [playback settings](PLAYBACK.md).

The desktop app reads the Windows battery report and completed one-second
throughput measurements. Compatibility reports can be reviewed, copied or saved;
sharing is optional. The controls communicate with the installed service without
an administrator prompt. Setup and removal still require administrator access.

On the WH-1000XM5/UGREEN Barrot combination, live quality changes matched
330/660/990 kbps. Format checks covered 44.1/48/88.2/96 kHz, and a full-minute
990 kbps listening repeat was steady with clean buffer counters. Automatic
quality dropped to 330 kbps under a weak link and playback recovered when the
listener returned. Quality then rose to 660 kbps with clean measured windows.
Stable, Balanced and Responsive latency presets passed longer listening checks
on this combination, with no reported clicks after the initial setting-change gap.

The current local build passed Windows volume/mute, headset pause/next/previous,
battery display, service restart, active and paused adapter removal, and
sleep/resume checks. Recovery worked with the desktop app closed and the headset
left powered on. These results cover this hardware combination; other headphones
and radios need physical testing.

The next local build adds an optional Sony AOSP LDAC backend, guided stability
trials, automatic Windows output switching and global shortcuts. These additions
pass offline tests. The Sony adapter matches upstream bytes in the tested
sample-rate/quality cases, including live tier changes. Sony AOSP passed XM5 listening at all four sample rates and app-closed service restart, adapter replug and sleep/wake. Output switching and global shortcuts still need separate acceptance before the release is updated.
Output switching and shortcuts are opt-in and require the tray helper; the
playback service continues to work with the desktop app exited.

The local app also has confirmed Sony WH-1000XM5 ANC and Ambient switching over
a separate Bluetooth control channel. The buttons use the state reported by the
headphones. Voice comparison, audio-path details and support tools are under
Settings; the main page keeps the playback controls.

## Other codecs and tools

The local native build adds experimental SBC, dual-channel SBC XQ, AAC-LC,
aptX and aptX HD. Native aptX negotiation, packet boundaries and capability
rejection have automated coverage. The shared encoder's classic and HD output
decoded independently with correct sample counts, tone levels and frequencies.
No aptX-capable Bluetooth receiver has been physically tested.
SBC has live bitpool controls. Native SBC music at bitpool 27 and 53 passed on
the XM5 after correcting the negotiated override range. AAC now uses FDK-AAC
with average and peak limits that keep each access unit within one media packet.
The earlier Windows encoder was steady at 96 kbps but failed at higher rates;
forcing fragmentation at 96 kbps also failed. A peak-limited FDK prototype at
128 kbps passed a listening check. The new packet-budget fixtures independently
decode with exact sample counts at four packet limits, using tone and complex
audio. The packet-budget 154 kbps target passed steady, clear music playback on the XM5 at a 440-byte media MTU. Higher targets still need receiver acceptance.
Clean delivery counters alone do not establish a listening pass.

Native SBC XQ at bitpool 27 became steady after startup jitters. At bitpool 38,
the listener heard jitters and a major lag despite clean send counters. The
higher-rate XQ setting has not passed receiver acceptance.
The USB source now requests the explicit SBC override range during negotiation.
On the XM5/UGREEN combination, ordinary USB SBC at bitpool 51 and 53 passed
listening checks. Raising the bitpool above the agreed maximum now reopens
audio to negotiate the new range before sending larger frames. USB SBC XQ at
bitpool 27 (about 360 kbps) and 38 (about 492 kbps) also played steadily and
clearly in the latest checks. These USB results do not replace the separate
native XQ result above.
See [playback settings](PLAYBACK.md) for limits and format behavior.

The local native and USB paths now include an experimental LHDC V5 implementation
at a 400 kbps target, 44.1/48/96/192 kHz stereo, with 16/24-bit encoder input. It is selected explicitly
and requires matching receiver capabilities. Negotiation, packet-boundary and
independent decoding checks pass for both input depths. The round trip checked
sample counts, tones and channel separation, accounting for the decoder's own
documented gain. No physical LHDC receiver has been tested. V3/V4 and lossless
extensions are excluded.
The local USB candidate also includes explicit AAC-LC selection and Sony noise
controls. AAC uses the same peak-limited encoder as native playback. Its bitrate
depends on the receiver's media MTU: a 440-byte packet budget produces about
154 kbps; sufficiently large packets can carry 256 kbps. Four production USB
encoder/packetizer fixtures decoded with exact sample counts. On the
WH-1000XM5/UGREEN Barrot combination, USB AAC played steadily and clearly over
a longer listening run at a 440-byte media MTU. The measured LATM payload was
about 157 kbps; sampled producer counters reported no missing or discarded PCM.
The 256 kbps case still needs acceptance on a receiver with a larger media MTU.

Further XM5 USB comparisons confirmed a 440-byte media limit with both the
normal AAC configuration and the receiver-advertised VBR flag enabled. FDK's
own LATM version 1 output played steadily at a measured 154 kbps as complete
frames. Splitting that stream into smaller RTP packets produced silence or
hissing, as did splitting the existing LATM format at the same encoder rate.
Normal complete-frame playback was restored after each comparison. Offline
256 kbps LATM output decoded with exact sample counts, correct signal levels
and stereo separation, but that is not a 256 kbps hardware acceptance result.
Fragmentation is not used as a playback fallback.
The later 90 kHz fragment-clock comparison was stopped after the listener
reported the headphones powering off. Windows Bluetooth was restored. Live
AAC fragmentation entry points were then removed from the playback engine;
only offline fixtures retain that experiment. A headset firmware fault is
unconfirmed, and no further live fragmentation test is accepted for release.

The next local candidate fixes a separate L2CAP reconfiguration gap: an open
channel now answers a new configuration request and completes both directions
before sending more media. Previously such requests were ignored. The AAC
producer also updates its packet budget after a receiver-confirmed MTU change,
rather than retaining the startup limit. Real-encoder fixtures at 440, 895,
1024 and 440 bytes preserved RTP continuity, decoded sample counts, tone levels
and stereo separation. Large-budget stages reached the 256 kbps encoder tier
without fragmentation. These fixes do not prove that the XM5 will advertise
a larger media limit; the next hardware check must establish that first.

Sony USB controls discover the headphone's RFCOMM service on the existing
authenticated link. ANC, Ambient and Off changes require a matching request and
confirmed readback. Optional control failures leave audio running. Scripted
tests cover discovery, framing, flow control, stale replies and write/readback;
live USB ANC remains unresolved. Discovery works before audio starts, but the
XM5 closes the RFCOMM channel during control initialization. The buttons remain
unavailable until the headphone's state can be confirmed. CMF controls remain
separate and are not enabled by this Sony implementation.

The local USB candidate adds an optional AVRCP channel for headset pause/play,
stop, next and previous commands. Packet and channel tests cover acknowledgments,
duplicate presses, malformed input, bounded queues and optional-channel timeouts.
Only fixed Windows media keys can be dispatched. Hardware gesture acceptance is
pending; the earlier native gesture results do not establish USB support.
Windows volume passed the USB listening check. Headset double-tap pause/play is
separate from Windows speaker mute, which still needs its USB check.

USB EQ passed a temporary -6 dB preamp reduction and clean restoration of the
previous curve. The listener confirmed both level changes; measured PCM levels
also matched the requested attenuation. No pairing change was needed.

USB LDAC keeps packet duration constant across live quality changes, and a full
encoded queue retains its pending audio instead of dropping it. Reconnect
requests reopen the audio stream while retaining the adapter. These corrections
pass offline checks. USB live 330/660/990 kbps changes passed listening checks at
48 kHz with both serenecore and Sony AOSP. Sony AOSP also played steadily at
44.1 kHz near 909 kbps. USB 88.2/96 kHz produced silence on the XM5 during the
latest test despite successful packet delivery. That failure is unresolved;
use 48 kHz for the current USB candidate. Native format results above do not
establish USB high-rate compatibility.

The separate USB app implements the other codecs listed in the README.
aptX Adaptive/LL, aptX LL, FastStream, LC3, LE Audio and Auracast are not implemented.
Update checks open the official download page; they do not install drivers
silently. Windows manages AFH. The native diagnostic viewer exposes profile
events, without raw HCI capture or radio controls.

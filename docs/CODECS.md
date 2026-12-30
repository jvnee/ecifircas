# Choosing a codec

The [codec table](../README.md#codecs) lists bitrates, sample rates and encoder input formats. Your headphones decide which formats you can use.

- **LDAC** works with serenecore and Sony AOSP. Start with Automatic at 48 kHz. Try High if the connection stays steady. If switching between 88.2 and 96 kHz leaves USB playback silent, return to 48 kHz.
- **SBC** is a good starting point for most headphones. Leave Override off. A higher bitpool uses more bandwidth and can cause silence or stuttering.
- **SBC XQ** sends two independent channels. It uses more bandwidth than joint stereo at the same bitpool. Switch back to SBC if you hear distortion.
- **AAC** adjusts to the size of the packets your headphones accept. The XM5 played complete frames at about 154 to 157 kbps. The encoder reached 256 kbps in offline tests.
- **aptX, aptX HD, LHDC V5 and USB Opus** passed offline checks. We still need playback tests with compatible headphones. Android and PipeWire use different Opus formats.

A higher input bit depth won't restore information missing from a recording. LDAC remains lossy at every setting.

[Playback tests](FEATURE_STATUS.md) · [Codec sources and licenses](CODEC_LICENSES.md)

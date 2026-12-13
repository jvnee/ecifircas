/* Offline encoder-adapter round trip through a separate portable decoder. */
#include <stdio.h>
#include <stdlib.h>
#include <stdint.h>
#include <math.h>
#include "lhdc_dec.h"
#include "../vendor/lhdc-v5/ecifircas_lhdc.c"
/* Host diagnostic controls default to the decoder's normal production path. */
int g_nzc_formula=0;
int g_pkframe=0;
int main(void) {
    int fidelity_failed=0;
    const unsigned rates[]={44100,48000,96000,192000};
    for(unsigned r=0;r<4;r++) { unsigned rate=rates[r],samples=rate>=96000?rate/200:240,max_bytes=rate==44100?274:252;
    for(unsigned bits=16;bits<=24;bits+=8) {
        if(ecifircas_lhdc_create(bits,299) || ecifircas_lhdc_create(32,300))return 1;
        EcifircasLhdc *enc=ecifircas_lhdc_create_format(rate,bits,300);if(!enc)return 2;
        void *workspace=calloc(1,lhdc_dec_get_workspace_size(rate,5));
        lhdc_dec_config_t config={(lhdc_dec_sample_rate_t)rate,(lhdc_dec_bitdepth_t)bits,LHDC_DEC_FRAME_5MS,2,max_bytes,0};
        lhdc_decoder_t *dec=lhdc_dec_init(workspace,&config);if(!dec)return 3;
        double real[2][2]={{0}},imag[2][2]={{0}};unsigned measured=0,total=0;
        int depth_failed=0;
        unsigned char encoded[300];int32_t pcm[1920];
        for(unsigned frame=0;frame<400;frame++) {
            double left[960],right[960];
            for(unsigned n=0;n<samples;n++) {unsigned t=frame*samples+n;left[n]=.3*sin(6.283185307179586*440*t/rate);right[n]=.2*sin(6.283185307179586*997*t/rate);}
            unsigned frames=0;int size=ecifircas_lhdc_encode(enc,left,right,samples,encoded,sizeof(encoded),&frames);
            if(size<=2 || size>(int)max_bytes || frames!=1)return 4;
            unsigned per_channel=(encoded[0]|((unsigned)encoded[1]<<8))&1023;
            if(2+2*per_channel!=(unsigned)size)return 5;
            size_t consumed=0;uint32_t generated=0;lhdc_dec_frame_info_t info={0};
            if(lhdc_dec_decode_frame(dec,encoded,size,pcm,samples,&consumed,&generated,&info)!=LHDC_DEC_OK || consumed!=(unsigned)size || generated!=samples)return 6;
            total+=generated;
            if(frame>=80 && frame<360) {
                for(unsigned n=0;n<samples;n++) {
                    for(unsigned ch=0;ch<2;ch++) {
                        double value=bits==16 ? ((int16_t *)pcm)[n*2+ch]/32768.0 : pcm[n*2+ch]/2147483648.0;
                        for(unsigned f=0;f<2;f++) {double phase=6.283185307179586*(f ? 997 : 440)*measured/rate;real[ch][f]+=value*cos(phase);imag[ch][f]+=value*sin(phase);}
                    }
                    measured++;
                }
            }
        }
        if(total!=samples*400)return 7;
        for(unsigned ch=0;ch<2;ch++) {
            double own=2*hypot(real[ch][ch],imag[ch][ch])/measured,other=2*hypot(real[ch][1-ch],imag[ch][1-ch])/measured;
            printf("LHDC V5 %u Hz %u-bit channel %u: amplitude %.5f, opposite tone %.5f\n",rate,bits,ch,own,other);
            /* This pinned decoder applies -5.60 dB at 16-bit and -0.21 dB at
             * 48 kHz/24-bit in lhdc_dec_level_cal. Account for that documented
             * output gain; do not change the production encoder's PCM gain. */
            double expected=(ch ? .2 : .3)*pow(10.0,(bits==16 ? -5.60 : rate==44100 ? -1.32 : rate==96000 ? -1.29 : rate==192000 ? .79 : -.21)/20.0);
            if(own<expected*.90 || own>expected*1.10 || other>own*.05)depth_failed=1;
        }
        fidelity_failed|=depth_failed;
        printf("LHDC V5 %u Hz %u-bit: 400 frames, %u stereo samples, framing decoded; decoder-calibrated level checks %s\n",rate,bits,total,depth_failed ? "FAILED" : "passed");
        lhdc_dec_deinit(dec);free(workspace);ecifircas_lhdc_destroy(enc);
    }
    }
    return fidelity_failed ? 8 : 0;
}

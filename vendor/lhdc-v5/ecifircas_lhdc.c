/* ecifircas LHDC V5 adapter. SPDX-License-Identifier: Apache-2.0 */
#include <stdlib.h>
#include <math.h>
#include "lhdcv5_enc.h"
#define API __declspec(dllexport)
typedef struct { lhdcv5_enc_t *encoder; unsigned bits, capacity, samples; } EcifircasLhdc;
API unsigned ecifircas_lhdc_abi(void) { return 2; }
API void ecifircas_lhdc_destroy(EcifircasLhdc *ctx) {
    if(ctx){if(ctx->encoder)lhdcv5_enc_free(ctx->encoder);free(ctx);}
}
API EcifircasLhdc *ecifircas_lhdc_create_format(unsigned rate,unsigned bits,unsigned capacity) {
    if(rate!=44100 && rate!=48000 && rate!=96000 && rate!=192000)return NULL;
    if((bits!=16 && bits!=24) || capacity<300 || capacity>881)return NULL;
    EcifircasLhdc *ctx=calloc(1,sizeof(*ctx));if(!ctx)return NULL;
    ctx->bits=bits;ctx->capacity=capacity;ctx->encoder=lhdcv5_enc_new(LHDC_VERSION_1);
    unsigned block=0;
    ctx->samples=rate>=96000 ? rate/200 : 240;
    if(!ctx->encoder || lhdcv5_enc_init_encoder(ctx->encoder,rate,bits,LHDC_QUALITY_LOW,capacity,LHDC_ENC_INTERVAL_20MS) ||
       lhdcv5_enc_get_block_size(ctx->encoder,&block) || block!=ctx->samples) {
        ecifircas_lhdc_destroy(ctx);return NULL;
    }
    return ctx;
}
API EcifircasLhdc *ecifircas_lhdc_create(unsigned bits,unsigned capacity) { return ecifircas_lhdc_create_format(48000,bits,capacity); }
API int ecifircas_lhdc_encode(EcifircasLhdc *ctx,const double *left,const double *right,unsigned samples,
        unsigned char *output,unsigned capacity,unsigned *frames) {
    if(!ctx || !left || !right || !output || !frames || samples!=ctx->samples || samples>960 || capacity<ctx->capacity)return -1;
    unsigned char pcm[5760];unsigned width=ctx->bits/8;
    for(unsigned i=0;i<samples;i++) {
        double values[2]={left[i],right[i]};
        for(unsigned ch=0;ch<2;ch++) {
            double value=values[ch];if(!isfinite(value) || value < -1 || value > 1)return -1;
            double scale=ctx->bits==24 ? 8388608.0 : 32768.0;
            long long rounded=llround(value*scale);
            if(rounded>=(long long)scale)rounded=(long long)scale-1;
            unsigned sample=(unsigned)(int)rounded;
            for(unsigned byte=0;byte<width;byte++)pcm[(i*2+ch)*width+byte]=(unsigned char)(sample>>(byte*8));
        }
    }
    unsigned wrote=0;*frames=0;
    if(lhdcv5_enc_encode(ctx->encoder,pcm,samples*2*width,output,capacity,&wrote,frames) ||
       wrote>ctx->capacity || *frames>63 || (wrote==0)!=(*frames==0))return -1;
    return (int)wrote;
}

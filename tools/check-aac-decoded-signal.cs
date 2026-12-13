using System;
using System.IO;
public static class AacDecodedProbe {
    static double Amplitude(byte[] pcm,int channel,double hz) {
        double real=0,imaginary=0;
        const int start=24000,count=48000;
        if(pcm.Length<(start+count)*4)throw new InvalidDataException("Decoded PCM is too short");
        for(int i=0;i<count;i++){
            int offset=(start+i)*4+channel*2;
            double sample=(short)(pcm[offset]|pcm[offset+1]<<8)/32768.0;
            double phase=2*Math.PI*hz*i/48000;
            real+=sample*Math.Cos(phase);imaginary+=sample*Math.Sin(phase);
        }
        return 2*Math.Sqrt(real*real+imaginary*imaginary)/count;
    }
    public static void Check(string file) {
        byte[] pcm=File.ReadAllBytes(file);
        double left=Amplitude(pcm,0,440),right=Amplitude(pcm,1,997);
        double leakLeft=Amplitude(pcm,0,997),leakRight=Amplitude(pcm,1,440);
        if(left<0.09 || left>0.15 || right<0.09 || right>0.15 || leakLeft>0.005 || leakRight>0.005)
            throw new InvalidDataException("AAC decoded signal level, frequency or channel separation failed");
        Console.WriteLine("Decoded tone levels and stereo separation passed.");
    }
}

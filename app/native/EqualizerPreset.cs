using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

internal sealed class EqBand {
    internal bool Enabled=true;
    internal string Kind="PK";
    internal double Frequency=1000,Gain,Q=1;
    internal EqBand Copy(){return (EqBand)MemberwiseClone();}
}
internal sealed class EqPreset {
    internal double Preamp;
    internal readonly List<EqBand> Bands=new List<EqBand>();
    internal EqPreset Copy(){var value=new EqPreset{Preamp=Preamp};foreach(var band in Bands)value.Bands.Add(band.Copy());return value;}
    internal static EqPreset Flat(){var value=new EqPreset();foreach(double frequency in new[]{31.5,63,125,250,500,1000,2000,4000,8000,16000})value.Bands.Add(new EqBand{Frequency=frequency});return value;}
    internal void Validate(){
        if(!Finite(Preamp) || Preamp< -30 || Preamp>0 || Bands.Count>20)throw new FormatException("Use a preamp from -30 to 0 dB and at most 20 filters.");
        foreach(var band in Bands)if(Array.IndexOf(new[]{"PK","LSC","HSC","HPQ","LPQ"},band.Kind)<0 || !Finite(band.Frequency) || band.Frequency<20 || band.Frequency>20000 || !Finite(band.Gain) || Math.Abs(band.Gain)>18 || !Finite(band.Q) || band.Q<.1 || band.Q>20)throw new FormatException("Filters need 20-20000 Hz, -18 to +18 dB, and Q 0.1-20.");
    }
    static bool Finite(double value){return !double.IsNaN(value) && !double.IsInfinity(value);}
    static string F(double value){return value.ToString("0.###",CultureInfo.InvariantCulture);}
    static double ReadNumber(string text){double value;if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out value) || !Finite(value))throw new FormatException("Preset numbers must be finite and within the supported range.");return value;}
    internal string Export(){Validate();var output=new StringBuilder("# ecifircas parametric EQ\r\n# Import this file in Equalizer APO. Exporting does not activate processing.\r\nPreamp: "+F(Preamp)+" dB\r\n");int index=0;foreach(var band in Bands){output.Append("Filter "+(++index)+": "+(band.Enabled ? "ON" : "OFF")+" "+band.Kind+" Fc "+F(band.Frequency)+" Hz");if(band.Kind=="PK" || band.Kind=="LSC" || band.Kind=="HSC")output.Append(" Gain "+F(band.Gain)+" dB");output.AppendLine(" Q "+F(band.Q));}return output.ToString();}
    internal static EqPreset Import(string text){
        if(text==null || text.Length>65536)throw new FormatException("Use a preset smaller than 64 KB.");
        var value=new EqPreset();bool preamp=false;
        foreach(string raw in text.Split('\n')){
            string line=raw.Trim();if(line.Length==0 || line.StartsWith("#"))continue;
            var p=Regex.Match(line,@"\APreamp:\s*(-?\d+(?:\.\d+)?)\s+dB\z",RegexOptions.IgnoreCase);
            if(p.Success){if(preamp)throw new FormatException("Use only one preamp line.");preamp=true;value.Preamp=ReadNumber(p.Groups[1].Value);continue;}
            var m=Regex.Match(line,@"\AFilter(?:\s+\d+)?:\s*(ON|OFF)\s+(PK|LSC|HSC|HPQ|LPQ)\s+Fc\s+(\d+(?:\.\d+)?)\s+Hz(?:\s+Gain\s+([+-]?\d+(?:\.\d+)?)\s+dB)?\s+Q\s+(\d+(?:\.\d+)?)\z",RegexOptions.IgnoreCase);
            if(!m.Success)throw new FormatException("Unsupported line. This editor imports Preamp and PK/LSC/HSC/HPQ/LPQ filters with Q. Include, scripts and device commands are not loaded.");
            string kind=m.Groups[2].Value.ToUpperInvariant();bool gainKind=kind=="PK" || kind=="LSC" || kind=="HSC";
            if(gainKind!=m.Groups[4].Success)throw new FormatException("Peak and shelf filters require Gain. Pass filters do not use Gain.");
            value.Bands.Add(new EqBand{Enabled=m.Groups[1].Value.ToUpperInvariant()=="ON",Kind=kind,Frequency=ReadNumber(m.Groups[3].Value),Gain=gainKind ? ReadNumber(m.Groups[4].Value) : 0,Q=ReadNumber(m.Groups[5].Value)});
            if(value.Bands.Count>20)throw new FormatException("Use at most 20 filters.");
        }
        value.Validate();return value;
    }
    // RBJ biquads. Shelves use center-frequency Q, matching APO's LSC/HSC form.
    internal double Response(double frequency,double rate){
        double result=Preamp;foreach(var band in Bands){if(!band.Enabled)continue;if(band.Frequency>=rate/2)return double.NaN;var c=Coefficients(band,rate);double w=2*Math.PI*frequency/rate,cos=Math.Cos(w),sin=Math.Sin(w),cos2=Math.Cos(2*w),sin2=Math.Sin(2*w);double nr=c[0]+c[1]*cos+c[2]*cos2,ni= -c[1]*sin-c[2]*sin2,dr=1+c[3]*cos+c[4]*cos2,di= -c[3]*sin-c[4]*sin2;result+=10*Math.Log10(Math.Max(1e-30,(nr*nr+ni*ni)/(dr*dr+di*di)));}return result;
    }
    internal double[] Curve(int points,double rate){
        if(points<2 || points>4097)throw new ArgumentOutOfRangeException("points");
        var filters=new List<double[]>();foreach(var band in Bands)if(band.Enabled){if(band.Frequency>=rate/2)throw new FormatException("Filter exceeds the preview Nyquist frequency.");filters.Add(Coefficients(band,rate));}
        var result=new double[points];for(int i=0;i<points;i++){double w=2*Math.PI*(20*Math.Pow(1000,i/(double)(points-1)))/rate,c1=Math.Cos(w),s1=Math.Sin(w),c2=Math.Cos(2*w),s2=Math.Sin(2*w),db=Preamp;foreach(var c in filters){double nr=c[0]+c[1]*c1+c[2]*c2,ni= -c[1]*s1-c[2]*s2,dr=1+c[3]*c1+c[4]*c2,di= -c[3]*s1-c[4]*s2;db+=10*Math.Log10(Math.Max(1e-30,(nr*nr+ni*ni)/(dr*dr+di*di)));}result[i]=db;}return result;
    }
    internal double SuggestedPreampAllRates(){double safe=0;foreach(double rate in new double[]{44100,48000,88200,96000,192000})safe=Math.Min(safe,SuggestedPreamp(rate));return safe;}
    internal double SuggestedPreamp(double rate){double peak=0;foreach(double response in Curve(2049,rate)){double value=response-Preamp;if(!Finite(value))throw new FormatException("A filter is above the graph's Nyquist limit.");peak=Math.Max(peak,value);}if(peak+1>30)throw new FormatException("This curve needs more than 30 dB of attenuation. Lower overlapping boosts first.");return -Math.Ceiling((peak+1)*10)/10;}
    static double[] Coefficients(EqBand band,double rate){
        double w=2*Math.PI*band.Frequency/rate,c=Math.Cos(w),s=Math.Sin(w),a=Math.Pow(10,band.Gain/40),alpha=s/(2*band.Q),root=2*Math.Sqrt(a)*alpha;
        double b0,b1,b2,a0,a1,a2;
        if(band.Kind=="PK"){b0=1+alpha*a;b1= -2*c;b2=1-alpha*a;a0=1+alpha/a;a1= -2*c;a2=1-alpha/a;}
        else if(band.Kind=="HPQ"){b0=(1+c)/2;b1= -(1+c);b2=b0;a0=1+alpha;a1= -2*c;a2=1-alpha;}
        else if(band.Kind=="LPQ"){b0=(1-c)/2;b1=1-c;b2=b0;a0=1+alpha;a1= -2*c;a2=1-alpha;}
        else if(band.Kind=="LSC"){b0=a*((a+1)-(a-1)*c+root);b1=2*a*((a-1)-(a+1)*c);b2=a*((a+1)-(a-1)*c-root);a0=(a+1)+(a-1)*c+root;a1= -2*((a-1)+(a+1)*c);a2=(a+1)+(a-1)*c-root;}
        else {b0=a*((a+1)+(a-1)*c+root);b1= -2*a*((a-1)+(a+1)*c);b2=a*((a+1)+(a-1)*c-root);a0=(a+1)-(a-1)*c+root;a1=2*((a-1)-(a+1)*c);a2=(a+1)-(a-1)*c-root;}
        return new[]{b0/a0,b1/a0,b2/a0,a1/a0,a2/a0};
    }
}

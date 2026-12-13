using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// A fixed-size, versioned record. Device identifiers are used only to derive
// the local filename; reports and persisted contents do not contain addresses.
internal sealed class UsbDeviceSettings {
    internal PlaybackPreferences Playback;
    internal EqPreset Equalizer;
    internal bool EqualizerEnabled;
    internal static string PathFor(string identity){
        if(string.IsNullOrEmpty(identity))return null;
        using(var sha=SHA256.Create()){
            string name=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(identity.ToUpperInvariant()))).Replace("-","").ToLowerInvariant();
            return Path.Combine(Ecifircas.Data,"devices",name+".settings");
        }
    }
    internal byte[] Encode(){
        Validate(Playback);Equalizer.Validate();var result=new byte[688];
        Encoding.ASCII.GetBytes("SUSB").CopyTo(result,0);result[4]=1;
        result[5]=Playback.Codec;result[6]=Playback.Mode;result[7]=Playback.Latency;result[8]=Playback.Rate;result[9]=Playback.Depth;result[10]=Playback.Comparison;result[11]=Playback.Bitpool;result[12]=(byte)(Playback.SbcOverride?1:0);
        EqualizerControlClient.Encode(1,Equalizer,EqualizerEnabled).CopyTo(result,16);return result;
    }
    internal static UsbDeviceSettings Decode(byte[] data){
        if(data==null || data.Length!=688 || Encoding.ASCII.GetString(data,0,4)!="SUSB" || data[4]!=1 || data[12]>1 || data[13]!=0 || data[14]!=0 || data[15]!=0)throw new FormatException("Unsupported USB device settings.");
        var playback=new PlaybackPreferences{Codec=data[5],Mode=data[6],Latency=data[7],Rate=data[8],Depth=data[9],Comparison=data[10],Bitpool=data[11],SbcOverride=data[12]!=0,Enabled=false};Validate(playback);
        var eq=new byte[672];Array.Copy(data,16,eq,0,672);
        if(Encoding.ASCII.GetString(eq,0,4)!="SEQ1" || eq[5]!=1)throw new FormatException("Invalid saved USB equalizer.");
        Encoding.ASCII.GetBytes("SER1").CopyTo(eq,0);eq[5]=0;var reply=EqualizerControlClient.Decode(eq,1);
        if(!reply.Available || reply.Preset==null)throw new FormatException("Invalid saved USB equalizer.");
        return new UsbDeviceSettings{Playback=playback,Equalizer=reply.Preset,EqualizerEnabled=reply.Enabled};
    }
    static void Validate(PlaybackPreferences p){if(p==null || p.Codec>9 || p.Mode>3 || p.Latency>2 || p.Rate>5 || (p.Rate==5 && p.Codec!=7) || (p.Codec==7 && p.Rate==3) || p.Depth>3 || p.Comparison>2 || p.Bitpool==1 || p.Bitpool>250)throw new FormatException("Invalid USB playback settings.");}
    internal void Save(string identity){
        string path=PathFor(identity);if(path==null)return;Directory.CreateDirectory(Path.GetDirectoryName(path));
        string next=path+"."+Guid.NewGuid().ToString("N")+".next";
        try{File.WriteAllBytes(next,Encode());if(File.Exists(path))File.Replace(next,path,null);else File.Move(next,path);}
        finally{if(File.Exists(next))File.Delete(next);}
    }
    internal static UsbDeviceSettings Load(string identity){
        string path=PathFor(identity);if(path==null || !File.Exists(path))return null;
        using(var file=File.OpenRead(path)){if(file.Length!=688)throw new FormatException("Invalid USB settings length.");var data=new byte[688];int at=0;while(at<data.Length){int count=file.Read(data,at,data.Length-at);if(count==0)throw new FormatException("Incomplete USB settings.");at+=count;}return Decode(data);}
    }
}

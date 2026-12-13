using System;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

// Uses the desktop's authenticated, device-scoped controls. No driver setup.
internal static class NativeAcceptance {
    static int Main(string[] args) {
        try {
            var device=EcifircasDeviceSetup.BoundHeadset();
            if(device==null)throw new InvalidOperationException("No native playback device is configured.");
            ulong key=PlaybackControlClient.DeviceKey(device.Instance);
            var current=PlaybackControlClient.Exchange(0,key,new PlaybackPreferences()).GetAwaiter().GetResult();
            if(!current.Available)throw new InvalidOperationException(current.Error);
            if(args.Length==0 || args[0]=="status") {
                if(args.Length>1)throw new ArgumentException("status takes no options.");
                Print(current);return 0;
            }
            if(args[0]=="set") {
                if(args.Length<2)throw new ArgumentException("Supply at least one setting.");
                var value=current.Preferences.Copy();var used=new HashSet<string>();
                for(int i=1;i<args.Length;i++) {
                    var pair=args[i].Split('=');byte n;
                    if(pair.Length!=2 || !used.Add(pair[0]) || !byte.TryParse(pair[1],NumberStyles.None,CultureInfo.InvariantCulture,out n))throw new ArgumentException("Invalid or duplicate setting.");
                    switch(pair[0]) {
                        case "codec": if(n>current.MaximumCodec)throw new ArgumentException("Codec is unavailable in this service.");value.Codec=n;break;
                        case "rate":value.Rate=n;break;
                        case "depth":value.Depth=n;break;
                        case "quality":value.Mode=n;break;
                        case "latency":value.Latency=n;break;
                        case "bitpool":value.Bitpool=n;break;
                        case "override":if(n>1)throw new ArgumentException("Use 0 or 1.");value.SbcOverride=n==1;break;
                        case "enabled":if(n>1)throw new ArgumentException("Use 0 or 1.");value.Enabled=n==1;break;
                        default:throw new ArgumentException("Unknown setting.");
                    }
                }
                var reply=PlaybackControlClient.Exchange(1,key,value).GetAwaiter().GetResult();
                if(!reply.Available)throw new InvalidOperationException(reply.Error);
                Print(reply);return 0;
            }
            if(args[0]=="eq") {
                if(args.Length!=2)throw new ArgumentException("Use eq read, eq bypass or eq preamp=-6.");
                var eq=EqualizerControlClient.Exchange(key,null,false).GetAwaiter().GetResult();
                if(!eq.Available)throw new InvalidOperationException(eq.Error);
                if(args[1]=="bypass")eq=EqualizerControlClient.Exchange(key,eq.Preset,false).GetAwaiter().GetResult();
                else if(args[1].StartsWith("preamp=",StringComparison.Ordinal)) {
                    double db;if(!double.TryParse(args[1].Substring(7),NumberStyles.Float,CultureInfo.InvariantCulture,out db)||double.IsNaN(db)||double.IsInfinity(db)||db>0||db< -30)throw new ArgumentException("Preamp must be -30 to 0 dB.");
                    var flat=new EqPreset{Preamp=db};eq=EqualizerControlClient.Exchange(key,flat,true).GetAwaiter().GetResult();
                } else if(args[1]!="read")throw new ArgumentException("Unknown EQ action.");
                if(!eq.Available)throw new InvalidOperationException(eq.Error);
                Console.WriteLine(new JavaScriptSerializer().Serialize(new {enabled=eq.Enabled,preamp=eq.Preset.Preamp,filters=eq.Preset.Bands.Count}));return 0;
            }
            throw new ArgumentException("Use status, set or eq.");
        }catch(Exception error){Console.Error.WriteLine(error.Message);return 1;}
    }
    static void Print(PlaybackControlReply reply) {
        var s=PlaybackStatus.Read();var p=reply.Preferences;
        Console.WriteLine(new JavaScriptSerializer().Serialize(new {codec=p.Codec,rate=p.Rate,depth=p.Depth,quality=p.Mode,latency=p.Latency,bitpool=p.Bitpool,sbcOverride=p.SbcOverride,enabled=p.Enabled,phase=reply.Phase,measuredAt=s.MeasuredAt.ToString("O"),currentMeasurement=s.Current(DateTime.UtcNow),encoder=s.Encoder,measuredCodec=s.Codec,kbps=s.Kbps,sampleRate=s.SampleRate,underruns=s.Underruns,clockResets=s.ClockResets}));
    }
}

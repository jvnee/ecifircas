using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

internal static class ReleaseVersion { internal const string Value="local-performance-check"; }
static class MeasureDesktopPerformance {
    static void Assert(bool value,string message){if(!value)throw new Exception(message);}
    static double Median(Action action,int iterations){
        var samples=new double[5];
        for(int run=0;run<samples.Length;run++){
            var watch=Stopwatch.StartNew();for(int i=0;i<iterations;i++)action();watch.Stop();samples[run]=watch.Elapsed.TotalMilliseconds;
        }
        Array.Sort(samples);return samples[samples.Length/2];
    }
    [STAThread]static int Main(string[] args){
        try{
            int reads=0;long now=0;bool fail=false;
            var cache=new ObservationCache<int>(()=>{reads++;if(fail)throw new InvalidOperationException();return reads;},10,()=>now);
            Assert(cache.Read()==1 && cache.Read()==1 && reads==1,"Unchanged discovery was repeated.");
            now=10;Assert(cache.Read()==2,"Expired discovery was not refreshed.");cache.Invalidate();Assert(cache.Read()==3,"Device-change invalidation was ignored.");
            cache.Invalidate();fail=true;try{cache.Read();}catch(InvalidOperationException){}fail=false;Assert(cache.Read()==5,"Failed discovery was cached.");
            var app=new Application();Window window;using(var file=File.OpenRead(args[0]))window=(Window)XamlReader.Load(file);
            DesktopTheme.Attach(window);DesktopTheme.Apply("Dark",false,false);DesktopMotion.Reduced=true;
            var panel=new PlaybackPanel(p=>Task.FromResult(0),()=>Task.FromResult(0),false,true);
            var reply=new PlaybackControlReply{Available=true,MaximumCodec=9,Key=42,EffectiveQuality=1,Phase=2,Preferences=new PlaybackPreferences{Enabled=true,Codec=0,Rate=2,Depth=1}};
            for(int i=0;i<100;i++){panel.InvalidateView();panel.Update(reply,false,null,48000);}
            const int iterations=2000;
            double before=Median(()=>{panel.InvalidateView();panel.Update(reply,false,null,48000);},iterations);
            double after=Median(()=>panel.Update(reply,false,null,48000),iterations);
            // Any relevant state change must still reach controls immediately.
            var rate=(ComboBox)typeof(PlaybackPanel).GetField("rateChoice",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(panel);
            reply.Preferences.Rate=4;panel.Update(reply,false,null,96000);Assert(rate.SelectedIndex==4,"A format change was suppressed.");
            reply.Preferences.Codec=7;panel.Update(reply,false,null,192000);Assert(((int[])rate.Tag).Contains(5),"Codec-specific formats were not refreshed.");
            panel.Update(reply,true,"Saving",192000);Assert(!rate.IsEnabled,"Busy controls were not disabled.");
            reply.Key=43;reply.Preferences.Rate=2;panel.Update(reply,false,null,48000);Assert(rate.SelectedIndex==2 && rate.IsEnabled,"Device changes did not refresh controls.");
            Console.WriteLine("Unchanged playback-controls refresh, median of five runs, {0} calls each:",iterations);
            Console.WriteLine("Before: {0:F3} ms; after: {1:F3} ms; speedup: {2:F1}x",before,after,before/after);
            Console.WriteLine("This measures repeated unchanged UI refresh work, not total app speed or Bluetooth connection time.");
            // Real read-only discovery on the host. No connections, pairing or driver changes.
            Func<object> discover=()=>EcifircasDeviceSetup.BoundHeadset();
            var observed=new ObservationCache<object>(discover,TimeSpan.FromSeconds(5));
            double discoveryBefore=Median(()=>discover(),3);observed.Read();double discoveryAfter=Median(()=>observed.Read(),3);
            Console.WriteLine("Read-only device discovery, 3 calls: {0:F3} ms uncached; {1:F6} ms cached; {2:F1}x for cache hits.",discoveryBefore,discoveryAfter,discoveryBefore/discoveryAfter);
            Console.WriteLine("Discovery refreshes at least every five seconds and immediately after device-change notifications or manual Refresh.");
            File.WriteAllText(args[1],"operation,before_ms,after_ms,speedup,iterations\r\n"+string.Format(System.Globalization.CultureInfo.InvariantCulture,"unchanged_playback_controls,{0:F6},{1:F6},{2:F3},{3}\r\ncached_device_discovery,{4:F6},{5:F6},{6:F3},3\r\n",before,after,before/after,iterations,discoveryBefore,discoveryAfter,discoveryBefore/discoveryAfter));
            window.Close();DesktopMotion.Stop();app.Shutdown();return 0;
        }catch(Exception error){Console.Error.WriteLine(error);return 1;}
    }
}

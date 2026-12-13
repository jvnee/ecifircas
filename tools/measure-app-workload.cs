using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

internal static class ReleaseVersion { internal const string Value="performance check"; }
static class MeasureAppWorkload {
    [STAThread]static int Main(string[] args){
        var watch=Stopwatch.StartNew();var process=Process.GetCurrentProcess();
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        DesktopShell.Demo=true;EcifircasSetup.BuildWindow();var window=EcifircasSetup.window;
        double windowReady=watch.Elapsed.TotalMilliseconds;
        using(var companion=new DesktopCompanion(window,()=>true,null,true)){
            double companionReady=watch.Elapsed.TotalMilliseconds;
            new DesktopShell(window);window.Title="ecifircas · interface performance check";
            double shellReady=watch.Elapsed.TotalMilliseconds;
            bool started=false;
            window.ContentRendered+=async(s,e)=>{
                if(started)return;started=true;
                try{
                    var values=new Dictionary<string,object>();values["startup_to_first_content_ms"]=watch.Elapsed.TotalMilliseconds;
                    values["startup_window_ms"]=windowReady;
                    values["startup_companion_ms"]=companionReady-windowReady;
                    values["startup_shell_ms"]=shellReady-companionReady;
                    values["startup_first_layout_ms"]=watch.Elapsed.TotalMilliseconds-shellReady;
                    await Task.Delay(1000);var cpu=process.TotalProcessorTime;watch.Restart();
                    await Task.Delay(6000);double idleMs=watch.Elapsed.TotalMilliseconds;
                    values["idle_elapsed_ms"]=idleMs;values["idle_cpu_ms"]=(process.TotalProcessorTime-cpu).TotalMilliseconds;
                    process.Refresh();values["private_memory_bytes"]=process.PrivateMemorySize64;
                    var timings=new List<double>();DesktopShell.Navigate(window,true);
                    for(int repeat=0;repeat<3;repeat++)foreach(string name in new[]{"Equalizer","Devices","Stability","Appearance","Automation","Support","Audio"}){
                        watch.Restart();((RadioButton)window.FindName("Category"+name)).IsChecked=true;
                        await window.Dispatcher.InvokeAsync(()=>window.UpdateLayout(),DispatcherPriority.Render);
                        double elapsed=watch.Elapsed.TotalMilliseconds;timings.Add(elapsed);
                        if(repeat==0 && name=="Equalizer")values["first_equalizer_open_ms"]=elapsed;
                        await Task.Delay(35);
                    }
                    timings.Sort();values["settings_navigation_median_ms"]=timings[timings.Count/2];values["settings_navigation_max_ms"]=timings[timings.Count-1];
                    values["scope"]="Device-free actual desktop workload: first content, 6 seconds idle and 21 settings navigations. Audio transport and Bluetooth connection time are excluded.";
                    File.WriteAllText(args[0],new JavaScriptSerializer().Serialize(values));
                    app.Shutdown(0);
                }catch(Exception error){Console.Error.WriteLine(error);app.Shutdown(1);}
            };
            window.Show();return app.Run();
        }
    }
}

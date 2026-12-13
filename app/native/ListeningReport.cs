using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

// A bounded, allowlisted measurement summary. Never accepts raw log text or device IDs.
internal sealed class ListeningReport {
    sealed class Sample {internal DateTime At;internal double Rate;internal int? Underruns,Resets,Hz;internal double? Late,Send;internal string Codec;}
    readonly List<Sample> samples=new List<Sample>();
    DateTime started,last;ulong device;int missing;bool deviceChanged;
    internal bool Active {get;private set;}
    internal void Start(DateTime now,ulong key){samples.Clear();started=now;last=DateTime.MinValue;device=key;missing=0;deviceChanged=false;Active=true;}
    internal void Stop(){Active=false;}
    internal void Observe(PlaybackStatus status,PlaybackControlReply controls,DateTime now){
        if(!Active)return;if(now-started>=TimeSpan.FromSeconds(60)){Stop();return;}
        if(controls==null || !controls.Available || controls.Key!=device){deviceChanged=true;Stop();return;}
        if(status==null || !status.Current(now) || controls.Phase!=2 || !controls.Preferences.Enabled){missing++;return;}
        if(status.MeasuredAt==last || samples.Count>=24)return;last=status.MeasuredAt;
        if(!status.Kbps.HasValue || double.IsNaN(status.Kbps.Value) || double.IsInfinity(status.Kbps.Value) || status.Kbps.Value<0 || status.Kbps.Value>2000)return;
        samples.Add(new Sample{At=status.MeasuredAt,Rate=status.Kbps.Value,Underruns=status.Underruns,Resets=status.ClockResets,Hz=status.SampleRate,Late=status.LatenessMs,Send=status.SendMs,Codec=AllowedCodec(status.Codec)});
    }
    static string AllowedCodec(string codec){return Array.IndexOf(new[]{"LDAC","SBC","SBC XQ","AAC","aptX","aptX HD","LHDC V5"},codec)>=0 ? codec : "Unknown";}
    static string Number(double? value){return value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value) && value>=0 && value<=60000 ? value.Value.ToString("0.###",CultureInfo.InvariantCulture) : "unavailable";}
    internal string Build(string listening){
        var report=new StringBuilder("ecifircas playback report\r\n");report.AppendLine("App: "+ReleaseVersion.Value);
        report.AppendLine("Listening: "+(Array.IndexOf(new[]{"Not assessed","Steady","Clicks or cutouts","Silent or distorted"},listening)>=0 ? listening : "Not assessed"));
        report.AppendLine("Distinct measured windows: "+samples.Count);report.AppendLine("Polls without active measurements: "+missing);report.AppendLine("Device changed during capture: "+(deviceChanged ? "Yes" : "No"));
        report.AppendLine("Time relative to capture start | codec | kbps | Hz | underruns | resets | peak late ms | peak send ms");
        foreach(var s in samples)report.AppendLine(Math.Max(0,(s.At-started).TotalSeconds).ToString("0.0",CultureInfo.InvariantCulture)+" | "+s.Codec+" | "+Number(s.Rate)+" | "+(s.Hz.HasValue && s.Hz>=8000 && s.Hz<=192000 ? s.Hz.Value.ToString(CultureInfo.InvariantCulture) : "unavailable")+" | "+(s.Underruns>=0 ? s.Underruns.ToString() : "unavailable")+" | "+(s.Resets>=0 ? s.Resets.ToString() : "unavailable")+" | "+Number(s.Late)+" | "+Number(s.Send));
        report.AppendLine("\r\nThese are service measurement windows, not proof that the receiver played every sample.");
        report.AppendLine("No raw logs, paths, Bluetooth addresses, pairing keys, account names or media titles are included. Nothing is uploaded.");
        return report.ToString();
    }
    internal static void Show(Window owner,Func<PlaybackStatus> status,Func<PlaybackControlReply> controls){
        var capture=new ListeningReport();var dialog=new Window{Title="Playback report",Owner=owner,ShowInTaskbar=false,Width=680,Height=660,MinWidth=560,MinHeight=560,WindowStartupLocation=WindowStartupLocation.CenterOwner,Resources=owner.Resources,Background=DesktopTheme.B("Window"),Foreground=DesktopTheme.B("Text"),FontFamily=owner.FontFamily};
        var root=new DockPanel{Margin=new Thickness(24)};var heading=new StackPanel();DockPanel.SetDock(heading,Dock.Top);root.Children.Add(heading);
        heading.Children.Add(new TextBlock{Text="Record a playback problem",FontSize=23});heading.Children.Add(new TextBlock{Text="Keep your music playing for up to 60 seconds. Mark what you heard, review the report, then save and send it yourself. Settings and pairing stay unchanged.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,16),Foreground=DesktopTheme.B("Muted")});
        var actions=new WrapPanel();var start=new Button{Content="Record 60 seconds"};var stop=new Button{Content="Stop",IsEnabled=false};actions.Children.Add(start);actions.Children.Add(stop);heading.Children.Add(actions);
        var progress=new TextBlock{Margin=new Thickness(0,12,0,12)};heading.Children.Add(progress);
        var result=new ComboBox{ItemsSource=new[]{"Not assessed","Steady","Clicks or cutouts","Silent or distorted"},SelectedIndex=0,Margin=new Thickness(0,0,0,14)};System.Windows.Automation.AutomationProperties.SetName(result,"How playback sounded");heading.Children.Add(result);
        var save=new Button{Content="Save report",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,14,0,0)};DockPanel.SetDock(save,Dock.Bottom);root.Children.Add(save);
        var preview=new TextBox{IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=DesktopTheme.B("Surface"),Foreground=DesktopTheme.B("Text"),Padding=new Thickness(14),FontSize=12};root.Children.Add(preview);
        Action paint=()=>{preview.Text=capture.Build((string)result.SelectedItem);start.IsEnabled=!capture.Active;stop.IsEnabled=capture.Active;progress.Text=capture.Active ? "Recording service measurements. Keep music playing." : "Ready to review. No data has been uploaded.";};
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};timer.Tick+=(s,e)=>{capture.Observe(status(),controls(),DateTime.UtcNow);if(!capture.Active)timer.Stop();paint();};
        start.Click+=(s,e)=>{var current=controls();if(!current.Available){progress.Text="Connect playback first, then retry.";return;}capture.Start(DateTime.UtcNow,current.Key);timer.Start();paint();};
        stop.Click+=(s,e)=>{capture.Stop();timer.Stop();paint();};result.SelectionChanged+=(s,e)=>paint();
        save.Click+=(s,e)=>{var picker=new SaveFileDialog{FileName="ecifircas-playback-report.txt",Filter="Text report|*.txt",OverwritePrompt=true};if(picker.ShowDialog(dialog)==true)try{File.WriteAllText(picker.FileName,capture.Build((string)result.SelectedItem),new UTF8Encoding(false));save.Content="Saved";}catch(IOException){progress.Text="Could not save. Try another folder.";}catch(UnauthorizedAccessException){progress.Text="Choose a writable folder.";}};
        dialog.Closed+=(s,e)=>{timer.Stop();capture.Stop();};dialog.Content=root;paint();dialog.ShowDialog();
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using System.Windows.Media;
using System.Windows.Markup;

internal sealed class PlaybackHealth {
    internal string Key,Codec,Message;
    internal bool Streaming,Fresh;
    internal int? Underruns,Resets;
    internal double? Kbps;
    internal DateTime MeasuredAt;
}

internal sealed class TroubleshootingPanel : IDisposable {
    internal readonly StackPanel View=new StackPanel();
    readonly Window owner;
    readonly Func<PlaybackHealth> health;
    readonly Func<PlaybackPreferences> preferences;
    readonly Func<PlaybackPreferences,Task<bool>> apply;
    readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(1)};
    readonly TextBlock state=Text("Waiting for playback status."),message=Text("");
    readonly TextBox report=new TextBox{IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Height=250,MinWidth=0,FontSize=12,Padding=new Thickness(16),Margin=new Thickness(0,14,0,16)};
    readonly TextBlock windows=SettingsSurface.Title("0",24),glitches=SettingsSurface.Title("0",24),captureStatus=Text("Ready when your music is playing.");
    readonly StackPanel playbackPage=new StackPanel(),reportPage=new StackPanel(),setupsPage=new StackPanel();
    readonly List<string> events=new List<string>();
    readonly Button startRecording,stopRecording,restoreReliable,undoChange,applyImported;
    readonly Dictionary<string,PlaybackPreferences> reliable=new Dictionary<string,PlaybackPreferences>();
    DateTime lastMeasurement,recordUntil;
    string device,lastState;
    PlaybackPreferences lastProfile;
    PlaybackPreferences imported;
    PlaybackPreferences backup;
    PlaybackPreferences rollbackExpected;
    string backupDevice;
    bool busy,disposed,reportDirty=true;
    int recorded,marks;
    internal bool Recording {get{return !disposed && recordUntil!=DateTime.MinValue;}}

    internal TroubleshootingPanel(Window owner,Func<PlaybackHealth> health,Func<PlaybackPreferences> preferences,Func<PlaybackPreferences,Task<bool>> apply){
        this.owner=owner;this.health=health;this.preferences=preferences;this.apply=apply;
        var tabs=SettingsSurface.Pages(new[]{"Playback check","Report","Saved setups"},new FrameworkElement[]{playbackPage,reportPage,setupsPage});View.Children.Add(tabs);
        state.Margin=new Thickness(0,0,0,12);playbackPage.Children.Add(state);
        var stats=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Margin=new Thickness(0,12,0,18)};
        stats.Children.Add(Metric(windows,"Measured windows"));stats.Children.Add(Metric(glitches,"Glitches you marked"));
        var capture=new StackPanel();capture.Children.Add(SettingsSurface.Eyebrow("LISTENING CHECK"));capture.Children.Add(SettingsSurface.Title("Catch the moment it happens",20));capture.Children.Add(Text("Play your music. Record a minute, and mark a glitch if you hear one."));capture.Children.Add(stats);capture.Children.Add(captureStatus);
        var actions=new WrapPanel();
        startRecording=Add(actions,"Record 60 seconds",()=>{var current=health();if(current==null || !current.Streaming || !current.Fresh){message.Text="Start continuous playback and wait for fresh measurements first.";return;}recorded=marks=0;recordUntil=DateTime.UtcNow.AddSeconds(60);events.Clear();lastMeasurement=DateTime.MinValue;device=current.Key;Note("Playback check started.");timer.Start();});
        Add(actions,"Mark a glitch",()=>{var current=health();if(current==null){message.Text="Playback status is unavailable.";return;}marks++;Note("Listener marked a glitch. "+Summary(current));message.Text="Glitch marked at "+DateTime.Now.ToString("HH:mm:ss")+". It will be included in the report.";});
        stopRecording=Add(actions,"Stop recording",()=>{recordUntil=DateTime.MinValue;Note("Playback check stopped.");RefreshTimer();});
        SettingsSurface.Primary(startRecording);capture.Children.Add(actions);playbackPage.Children.Add(SettingsSurface.Surface(capture,true));
        var recovery=new StackPanel();recovery.Children.Add(Text("Start with your output selection and the current connection. Reconnect audio without re-pairing, or use the guided adjustment below to try one steadier setting."));
        var recoverActions=new WrapPanel();
        AddAsync(recoverActions,"Reconnect audio",async()=>{var retry=owner.Resources["PlaybackRetry"] as Func<Task>;if(retry==null){message.Text="Reconnect is unavailable in this preview.";return;}await retry();Note("Audio reconnect requested by listener.");});
        Add(recoverActions,"Windows sound",()=>((Button)owner.FindName("Sound")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        Add(recoverActions,"Connection settings",()=>{var category=(RadioButton)owner.FindName("CategoryDevices");category.IsChecked=true;});
        Add(recoverActions,"Guided adjustment",()=>{var target=(Border)owner.FindName("TuningHost");for(DependencyObject parent=target;parent!=null;parent=LogicalTreeHelper.GetParent(parent)){var disclosure=parent as Expander;if(disclosure!=null)disclosure.IsExpanded=true;}target.BringIntoView();});
        recovery.Children.Add(recoverActions);playbackPage.Children.Add(SettingsSurface.Disclosure("Connection and recovery","Try the output and connection before changing quality",recovery));
        var dependable=new StackPanel();dependable.Children.Add(Text("Confirm a setup after listening. It is remembered for this device while the app is running. Restoration saves a rollback point first."));
        var known=new WrapPanel();
        Add(known,"Mark current setup reliable",()=>{var current=health();if(current==null || !current.Streaming || !current.Fresh || String.IsNullOrEmpty(current.Key)){message.Text="Wait for a fresh streaming measurement before confirming a setup.";return;}if(reliable.Count>=16 && !reliable.ContainsKey(current.Key)){message.Text="This session already contains 16 device setups.";return;}reliable[current.Key]=preferences().Copy();Note("Listener confirmed current playback settings as reliable.");message.Text="Reliable setup saved for this device in this app session.";});
        restoreReliable=AddAsync(known,"Restore reliable setup",async()=>{var current=health();PlaybackPreferences saved;if(current==null || current.Key==null || !reliable.TryGetValue(current.Key,out saved)){message.Text="Confirm a reliable setup for this device first.";return;}await Apply(saved,current.Key);});
        undoChange=AddAsync(known,"Undo troubleshooting change",async()=>{var current=health();if(backup==null || current==null || current.Key!=backupDevice){message.Text="There is no troubleshooting change to undo for this device.";return;}if(!Same(preferences(),rollbackExpected)){message.Text="Playback settings changed elsewhere. Your current settings have been retained.";return;}var restore=backup.Copy();await Apply(restore,backupDevice);if(Same(preferences(),restore))backup=null;});
        dependable.Children.Add(known);setupsPage.Children.Add(Card("A setup you trust",dependable));
        var sharing=new StackPanel();sharing.Children.Add(SettingsSurface.Eyebrow("REVIEW BEFORE SHARING"));sharing.Children.Add(SettingsSurface.Title("Your playback report",20));sharing.Children.Add(Text("Timing, codec settings and the glitches you marked. No device addresses, media titles or raw logs."));
        report.Template=ReportTemplate;System.Windows.Automation.AutomationProperties.SetName(report,"Playback report preview");
        sharing.Children.Add(report);var export=new WrapPanel();
        Add(export,"Copy report",()=>{try{Clipboard.SetText(Build());message.Text="Report copied.";}catch(System.Runtime.InteropServices.ExternalException){message.Text="The clipboard is busy. Try again.";}});
        var saveReport=Add(export,"Save report",()=>Save("ecifircas-playback-check.txt",Build()));SettingsSurface.Primary(saveReport);
        sharing.Children.Add(export);sharing.Children.Add(Text("Saved on your PC. Nothing is uploaded automatically."));reportPage.Children.Add(SettingsSurface.Surface(sharing,true));
        var transfer=new StackPanel();transfer.Children.Add(Text("Preview a settings file before applying it. Your previous settings are kept for rollback."));
        export=new WrapPanel();
        Add(export,"Export playback settings",()=>Save("ecifircas-playback-settings.txt",Profile(preferences())));
        Add(export,"Export previous settings",()=>{if(backup==null){message.Text="There is no troubleshooting backup in this session.";return;}Save("ecifircas-previous-settings.txt",Profile(backup));});
        Add(export,"Import settings preview",()=>{
            var picker=new OpenFileDialog{Filter="Playback settings|*.txt",CheckFileExists=true};if(picker.ShowDialog(owner)!=true)return;
            try{
                string text;using(var input=new StreamReader(picker.FileName)){var buffer=new char[4097];int count=input.ReadBlock(buffer,0,buffer.Length);if(count>4096)throw new FormatException("Use a playback settings file smaller than 4 KB.");text=new string(buffer,0,count);}
                imported=ParseProfile(text);message.Text="Imported preview, ready to review:\n"+Describe(imported)+"\nChoose Apply imported settings when you are ready.";Paint();
            }catch(Exception error){if(!(error is IOException || error is UnauthorizedAccessException || error is FormatException))throw;imported=null;message.Text=error is FormatException ? error.Message : "Could not read this settings file.";}
        });
        applyImported=AddAsync(export,"Apply imported settings",async()=>{var current=health();if(imported==null || current==null || String.IsNullOrEmpty(current.Key)){message.Text="Import and review a settings file, then connect playback.";return;}await Apply(imported,current.Key);});
        transfer.Children.Add(export);setupsPage.Children.Add(SettingsSurface.Disclosure("Import and export","Transfer playback settings, separately from reports",transfer));
        message.Margin=new Thickness(2,10,2,10);View.Children.Add(message);
        timer.Tick+=(s,e)=>Observe(DateTime.UtcNow);
        View.IsVisibleChanged+=(s,e)=>{RefreshTimer();if(View.IsVisible)Observe(DateTime.UtcNow);};
        Paint();
    }
    async Task Apply(PlaybackPreferences requested,string key){
        if(busy)return;
        var prepare=owner.Resources["PreparePlaybackPreferences"] as Func<PlaybackPreferences,PlaybackPreferences>;
        if(prepare!=null){requested=prepare(requested);if(requested==null){message.Text="This profile uses a setting unavailable in the current playback mode.";return;}}
        var supported=owner.Resources["PlaybackCodecSupported"] as Func<byte,bool>;
        if(supported!=null && !supported(requested.Codec)){message.Text="The profile's codec is unavailable in this playback mode or encoder bundle.";return;}
        var current=health();if(current==null || String.IsNullOrEmpty(key) || current.Key!=key){message.Text="Select the same device before restoring its settings.";return;}
        var before=preferences().Copy();
        requested=requested.Copy();requested.Enabled=before.Enabled;
        if(!Same(before,requested)){backup=before;backupDevice=key;rollbackExpected=requested.Copy();}
        busy=true;Paint();
        try{
            bool accepted=await apply(requested.Copy());current=health();
            if(accepted && current!=null && current.Key==key && !Same(before,preferences()))rollbackExpected=preferences().Copy();
            if(accepted && current!=null && current.Key==key){Note("Troubleshooting settings applied. "+Describe(requested).Replace("\r\n","; "));message.Text="Settings confirmed. Listen before deciding whether to keep them.";}
            else message.Text="The settings were not confirmed. Inspect playback before trying again.";
        }catch(Exception error){if(!(error is IOException || error is InvalidOperationException || error is UnauthorizedAccessException))throw;message.Text="Could not confirm the settings change.";}
        finally{busy=false;Paint();}
    }
    void Observe(DateTime now){
        if(disposed)return;var current=health();
        if(current==null){state.Text="Playback status is unavailable.";return;}
        if(device!=current.Key){if(recordUntil!=DateTime.MinValue){Note("Recording stopped because the connection changed.");recordUntil=DateTime.MinValue;}device=current.Key;lastMeasurement=DateTime.MinValue;lastState=null;lastProfile=null;}
        string phase=current.Streaming ? "Streaming" : "Waiting for playback";
        if(phase!=lastState){lastState=phase;Note(phase+".");}
        if(current.Streaming){var profile=preferences();if(!Same(profile,lastProfile)){lastProfile=profile.Copy();Note("Observed playback settings: "+Describe(profile).Replace("\r\n","; "));}}
        state.Text=Summary(current)+(String.IsNullOrEmpty(current.Message) ? "" : "\n"+current.Message);
        if(current.Streaming && current.Fresh && current.MeasuredAt!=lastMeasurement){
            lastMeasurement=current.MeasuredAt;
            if(recordUntil!=DateTime.MinValue){recorded++;Note(Summary(current));}
            else if(current.Underruns>0 || current.Resets>0)Note(Summary(current));
        }
        if(recordUntil!=DateTime.MinValue && now>=recordUntil){recordUntil=DateTime.MinValue;Note("60-second playback check completed.");message.Text="Recording complete. Review the report and note whether playback sounded steady.";}
        Paint();RefreshTimer();
    }
    static string Summary(PlaybackHealth value){
        string codec=Array.IndexOf(new[]{"LDAC","SBC","SBC XQ","AAC","aptX","aptX HD","Opus","LHDC V5"},value.Codec)>=0 ? value.Codec : "Unknown codec";
        if(!value.Streaming)return "Waiting for playback. Use the connection and recovery controls below.";
        if(!value.Fresh)return codec+" connected. Waiting for fresh throughput measurements.";
        string rate=value.Kbps.HasValue && value.Kbps>=0 && value.Kbps<=2000 ? value.Kbps.Value.ToString("0",CultureInfo.InvariantCulture)+" kbps" : "Bitrate unavailable";
        return codec+" · "+rate+" · underruns "+Count(value.Underruns)+" · clock resets "+Count(value.Resets)+".";
    }
    static string Count(int? count){return count.HasValue && count>=0 ? count.Value.ToString(CultureInfo.InvariantCulture) : "unavailable";}
    internal static bool Same(PlaybackPreferences a,PlaybackPreferences b){return a!=null && b!=null && a.Codec==b.Codec && a.Mode==b.Mode && a.Latency==b.Latency && a.Rate==b.Rate && a.Depth==b.Depth && a.Comparison==b.Comparison && a.Bitpool==b.Bitpool && a.SbcOverride==b.SbcOverride && a.Enabled==b.Enabled;}
    static string Describe(PlaybackPreferences value){
        return "Codec: "+new[]{"serenecore LDAC","SBC","SBC XQ","AAC","aptX","aptX HD","Sony AOSP LDAC","LHDC V5","Opus","Opus PipeWire"}[Math.Min(9,(int)value.Codec)]+"\r\nQuality: "+new[]{"Automatic","High","Balanced","Low"}[Math.Min(3,(int)value.Mode)]+"\r\nBuffering: "+new[]{"Stable","Balanced","Responsive"}[Math.Min(2,(int)value.Latency)]+"\r\nSample rate: "+new[]{"Automatic","44.1 kHz","48 kHz","88.2 kHz","96 kHz","192 kHz"}[Math.Min(5,(int)value.Rate)]+"\r\nPCM depth: "+new[]{"Automatic","16-bit","24-bit","32-bit"}[Math.Min(3,(int)value.Depth)]+"\r\nSBC bitpool: "+(value.Bitpool==0 ? "Automatic" : value.Bitpool.ToString(CultureInfo.InvariantCulture))+"\r\nBitpool override: "+(value.SbcOverride ? "On" : "Off");
    }
    internal static string Profile(PlaybackPreferences value){return "ecifircas playback settings v1\r\nCodec="+value.Codec+"\r\nQuality="+value.Mode+"\r\nLatency="+value.Latency+"\r\nRate="+value.Rate+"\r\nDepth="+value.Depth+"\r\nBitpool="+value.Bitpool+"\r\nComparison="+value.Comparison+"\r\nOverride="+value.SbcOverride+"\r\n";}
    internal static PlaybackPreferences ParseProfile(string text){
        if(text==null || text.Length>4096)throw new FormatException("Invalid playback settings file.");
        string[] lines=text.Replace("\r","").TrimEnd('\n').Split('\n');
        if(lines.Length!=9 || lines[0]!="ecifircas playback settings v1")throw new FormatException("Use an ecifircas playback settings v1 file.");
        string[] names={"Codec","Quality","Latency","Rate","Depth","Bitpool","Comparison"};var values=new byte[7];
        for(int i=0;i<names.Length;i++){string prefix=names[i]+"=";if(!lines[i+1].StartsWith(prefix,StringComparison.Ordinal) || !byte.TryParse(lines[i+1].Substring(prefix.Length),NumberStyles.None,CultureInfo.InvariantCulture,out values[i]))throw new FormatException("Invalid playback settings field: "+names[i]+".");}
        bool over;if(!lines[8].StartsWith("Override=",StringComparison.Ordinal) || !bool.TryParse(lines[8].Substring(9),out over))throw new FormatException("Invalid bitpool override field.");
        var result=new PlaybackPreferences{Codec=values[0],Mode=values[1],Latency=values[2],Rate=values[3],Depth=values[4],Bitpool=values[5],Comparison=values[6],SbcOverride=over};
        if(result.Codec>9 || result.Mode>3 || result.Latency>2 || result.Rate>5 || result.Depth>3 || result.Bitpool==1 || result.Bitpool>250 || result.Comparison>2 || (result.Rate==5 && result.Codec!=7) || (result.Codec==7 && result.Rate==3))throw new FormatException("Playback settings are outside the supported ranges.");
        return result;
    }
    void Note(string text){if(events.Count>=120)events.RemoveAt(0);events.Add(DateTime.UtcNow.ToString("HH:mm:ss",CultureInfo.InvariantCulture)+" UTC  "+text);reportDirty=true;Paint();}
    string Build(){var output=new StringBuilder("ecifircas playback check\r\nFresh measured windows: "+recorded+"\r\nListener glitch markers: "+marks+"\r\n");foreach(string entry in events)output.AppendLine(entry);output.AppendLine("\r\nMeasurements describe the sending pipeline. Listening confirmation is still needed.");return output.ToString();}
    void Paint(){
        if(reportDirty){report.Text=Build();reportDirty=false;}windows.Text=recorded.ToString(CultureInfo.InvariantCulture);glitches.Text=marks.ToString(CultureInfo.InvariantCulture);captureStatus.Text=Recording ? "Recording · "+Math.Max(0,(int)(recordUntil-DateTime.UtcNow).TotalSeconds)+" seconds remaining" : recorded>0 ? "Check complete. Open Report to review what was captured." : "Ready when your music is playing.";
        var current=health();bool connected=current!=null && !String.IsNullOrEmpty(current.Key);
        if(startRecording!=null)startRecording.IsEnabled=!busy && connected && current.Streaming && current.Fresh && !Recording;
        if(stopRecording!=null)stopRecording.IsEnabled=Recording;
        if(restoreReliable!=null)restoreReliable.IsEnabled=!busy && connected && reliable.ContainsKey(current.Key);
        if(undoChange!=null)undoChange.IsEnabled=!busy && connected && backup!=null && current.Key==backupDevice && Same(preferences(),rollbackExpected);
        if(applyImported!=null)applyImported.IsEnabled=!busy && connected && imported!=null;
    }
    void RefreshTimer(){if(!disposed && (View.IsVisible || recordUntil!=DateTime.MinValue))timer.Start();else timer.Stop();}
    void Save(string name,string text){var picker=new SaveFileDialog{FileName=name,Filter="Text file|*.txt",OverwritePrompt=true};if(picker.ShowDialog(owner)!=true)return;try{File.WriteAllText(picker.FileName,text,new UTF8Encoding(false));message.Text="Saved locally.";}catch(IOException){message.Text="Could not save. Choose another folder.";}catch(UnauthorizedAccessException){message.Text="Choose a writable folder.";}}
    static Border Metric(TextBlock number,string caption){var body=new StackPanel();body.Children.Add(number);body.Children.Add(Text(caption));return new Border{Child=body,Background=DesktopTheme.B("Raised"),CornerRadius=new CornerRadius(12),Padding=new Thickness(14,12,14,2),Margin=new Thickness(0,0,8,0)};}
    static readonly ControlTemplate ReportTemplate=(ControlTemplate)XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='TextBox'><Border Background='{DynamicResource Window}' BorderBrush='{DynamicResource Border}' BorderThickness='1' CornerRadius='12' Padding='{TemplateBinding Padding}'><ScrollViewer Name='PART_ContentHost' HorizontalScrollBarVisibility='Disabled' VerticalScrollBarVisibility='Auto'/></Border></ControlTemplate>");
    static TextBlock Text(string text){return new TextBlock{Text=text,Foreground=DesktopTheme.B("Muted"),FontSize=12,TextWrapping=TextWrapping.Wrap,LineHeight=19,Margin=new Thickness(0,8,0,12)};}
    static Border Card(string name,UIElement child){var body=new StackPanel();body.Children.Add(new TextBlock{Text=name,FontSize=15,FontWeight=FontWeights.Medium});body.Children.Add(child);return new Border{Child=body,Background=DesktopTheme.B("Surface"),CornerRadius=new CornerRadius(14),Padding=new Thickness(18),Margin=new Thickness(0,0,0,16)};}
    static Button Add(Panel panel,string label,Action action){var button=new Button{Content=label,Margin=new Thickness(0,0,8,8),Padding=new Thickness(11,8,11,8)};button.Click+=(s,e)=>action();panel.Children.Add(button);return button;}
    Button AddAsync(Panel panel,string label,Func<Task> action){var button=new Button{Content=label,Margin=new Thickness(0,0,8,8),Padding=new Thickness(11,8,11,8)};button.Click+=async(s,e)=>{button.IsEnabled=false;try{await action();}finally{button.IsEnabled=true;Paint();}};panel.Children.Add(button);return button;}
    public void Dispose(){disposed=true;recordUntil=DateTime.MinValue;timer.Stop();}
}

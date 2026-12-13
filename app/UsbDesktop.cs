using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

// The native and USB desktops share their actual view and animation code.
// Only the playback adapter below differs between transports.
internal sealed class UsbDesktop : IDisposable {
    static UsbDesktop current;
    readonly Window window;
    readonly Dashboard engine;
    readonly PlaybackPanel panel;
    readonly Forms.NotifyIcon tray;
    readonly DispatcherTimer timer;
    Window flyout;
    bool exiting,saving,loadingDevice,modeBusy,restoringWindows;
    string notice;
    PlaybackPreferences undo;
    EqPreset equalizer=EqPreset.Flat();bool equalizerEnabled;
    string selectedIdentity,eqSession;
    string noiseSession,noiseMessage;
    SonyControl.State noiseState;
    bool noiseBusy,noiseUnavailable;
    long noiseRevision;
    DateTime nextNoiseRead;
    internal UsbDesktop(Window window,Dashboard engine){
        this.window=window;this.engine=engine;current=this;engine.KeepInTray=KeepInTray;
        window.Resources["NoiseSnapshot"]=new Func<NoiseSnapshot>(NoiseSnapshot);
        window.Resources["NoiseExchange"]=new Func<int?,Task<NoiseSnapshot>>(async mode=>{long before=noiseRevision;string session=engine.SessionDirectory;await Noise(mode);var result=NoiseSnapshot();if(before==noiseRevision || engine.SessionDirectory!=session || (mode.HasValue && result.Mode!=mode.Value)){result.Available=false;result.Error=noiseMessage ?? "Headphone controls were not confirmed on this USB connection.";}return result;});
        window.Resources["PlaybackPreferences"]=new Func<PlaybackPreferences>(Preferences);
        window.Resources["PlaybackCodecSupported"]=new Func<byte,bool>(CodecAvailable);
        window.Resources["PreparePlaybackPreferences"]=new Func<PlaybackPreferences,PlaybackPreferences>(value=>{if(value.Comparison!=0)return null;var next=value.Copy();if(next.Rate==0)next.Rate=2;if(next.Depth==0)next.Depth=2;return next;});
        window.Resources["PlaybackHealth"]=new Func<PlaybackHealth>(Health);
        window.Resources["TroubleshootingApply"]=new Func<PlaybackPreferences,Task<bool>>(async value=>{if(value.Comparison!=0 || value.Depth==0 || value.Rate==0)return false;string identity=Identity();await Save(value);return identity==Identity() && TroubleshootingPanel.Same(Preferences(),value);});
        window.Resources["PlaybackRetry"]=new Func<Task>(Retry);
        ((Border)window.FindName("TelephonyGuardHost")).Child=new TelephonyGuardPanel(()=>{var peer=engine.View<ComboBox>("Headphones").SelectedItem as Choice;return peer==null?null:peer.Id;},()=>engine.Running).View;
        window.Resources["EqualizerExchange"]=new Func<EqPreset,bool,bool,Task<EqReply>>(Equalizer);
        new DesktopShell(window);
        ((Border)window.FindName("PlaybackModeHost")).Child=new PlaybackModePanel(true,SwitchMode).View;
        panel=new PlaybackPanel(Save,Retry,false,true);
        panel.NoiseSelection=mode=>Noise(mode);
        ((Border)window.FindName("SettingsHost")).Child=panel.View;
        ((Border)window.FindName("AdvancedSettingsHost")).Child=panel.SettingsView;
        Button("PlaybackTab").Click+=(s,e)=>DesktopShell.Navigate(window,false);
        Button("SettingsTab").Click+=(s,e)=>DesktopShell.Navigate(window,true);
        Button("UsbWindowsBluetooth").Click+=(s,e)=>Open("ms-settings:bluetooth");
        Button("UsbRestoreWindows").Click+=async(s,e)=>{
            if(restoringWindows)return;
            restoringWindows=true;Refresh();
            try{notice=await engine.RestoreForModeSwitch()?"Windows Bluetooth is ready.":"Restoration needs attention. Review the message above and try Restore Windows Bluetooth again.";}
            catch(Exception error){if(!(error is IOException || error is UnauthorizedAccessException || error is InvalidOperationException))throw;notice="Windows Bluetooth could not be restored. Your recovery record has been kept.";}
            finally{restoringWindows=false;Refresh();}
        };
        Button("UndoPlayback").Click+=async(s,e)=>{if(undo!=null){var restore=undo;undo=null;await Save(restore);}};
        Button("MinimizeTray").Click+=(s,e)=>window.Hide();
        Button("Diagnostics").Click+=(s,e)=>Click("Logs");
        Button("Compatibility").Click+=(s,e)=>CopyReport();
        Button("SessionReport").Click+=(s,e)=>CopyReport();
        Button("Sound").Click+=(s,e)=>Open("ms-settings:sound");
        Button("Updates").Click+=(s,e)=>Open("https://github.com/jvnee/ecifircas/releases/latest");
        Text("AudioPathStatus","Windows output → loopback capture → USB engine at 48 kHz → negotiated Bluetooth codec → headphones. Original file format is not exposed by loopback.");
        var stability=new StackPanel();stability.Children.Add(new TextBlock{Text="Playback stability",FontSize=17});
        stability.Children.Add(new TextBlock{Text="Try Balanced LDAC if you hear clicks. For SBC, keep the reported bitpool limit unless testing an override. Share a playback report if problems remain.",TextWrapping=TextWrapping.Wrap,Foreground=DesktopTheme.B("Muted"),Margin=new Thickness(0,10,0,14)});
        var stable=new Button{Content="Try balanced LDAC",HorizontalAlignment=HorizontalAlignment.Left};stable.Click+=async(s,e)=>{var value=Preferences();value.Codec=0;value.Mode=2;await Save(value);};stability.Children.Add(stable);((Border)window.FindName("TuningHost")).Child=stability;
        var automation=new StackPanel();var startup=new Button{Content="Configure background USB playback",HorizontalAlignment=HorizontalAlignment.Left};startup.Click+=(s,e)=>Click("BackgroundPlayback");automation.Children.Add(startup);
        automation.Children.Add(new TextBlock{Text="Closing the window keeps USB playback in the tray. Exit from the tray to stop and return the adapter to Windows. Sign-in startup remains limited to supported controllers.",Foreground=DesktopTheme.B("Muted"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,14,0,0)});
        var routing=new StackPanel();routing.Children.Add(new TextBlock{Text="Windows audio output",FontSize=15,FontWeight=FontWeights.SemiBold});
        routing.Children.Add(new TextBlock{Text="USB copies the selected Windows output. Use a virtual output to listen only through your headphones. The ecifircas virtual output is available if native playback was installed earlier; other virtual outputs can be selected in Windows Sound.",Foreground=DesktopTheme.B("Muted"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,9,0,14)});
        var routeStatus=new TextBlock{Foreground=DesktopTheme.B("Muted"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,0)};
        var quiet=new Button{Content="Use ecifircas virtual output",HorizontalAlignment=HorizontalAlignment.Left};
        quiet.Click+=(s,e)=>{try{routeStatus.Text=UsbAudioRouting.Select();if(engine.Playing)Click("Reconnect");}catch(Exception error){routeStatus.Text=error.Message;}};
        var restoreOutput=new Button{Content="Restore previous output",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,10,0,0)};
        restoreOutput.Click+=(s,e)=>{try{routeStatus.Text=UsbAudioRouting.Restore();if(engine.Playing)Click("Reconnect");}catch(Exception error){routeStatus.Text=error.Message;}};
        routing.Children.Add(quiet);routing.Children.Add(restoreOutput);routing.Children.Add(routeStatus);
        automation.Children.Add(new Border{Background=DesktopTheme.B("Surface"),CornerRadius=new CornerRadius(15),Padding=new Thickness(20),Margin=new Thickness(0,22,0,0),Child=routing});
        ((Border)window.FindName("DesktopSettingsHost")).Child=automation;
        tray=new Forms.NotifyIcon{Text="ecifircas USB",Visible=true};using(var stream=typeof(Ecifircas).Assembly.GetManifestResourceStream("ecifircas.ico"))tray.Icon=new System.Drawing.Icon(stream);
        tray.MouseUp+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left || e.Button==Forms.MouseButtons.Right)window.Dispatcher.BeginInvoke(new Action(OpenTray));};
        timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(500)};timer.Tick+=(s,e)=>Refresh();timer.Start();
        window.Loaded+=(s,e)=>{Text("Version","ecifircas USB preview");Text("BuildMode","USB playback · close to keep listening in the tray");Refresh();};window.Closed+=(s,e)=>Dispose();Refresh();
    }
    Button Button(string name){return (Button)window.FindName(name);}
    async Task SwitchMode(bool usb){
        if(modeBusy)throw new InvalidOperationException("A playback mode switch is already running.");
        if(usb && (engine.Running || !PlaybackModeApps.NativeInstalled()))return;
        string other=PlaybackModeApps.Resolve(false);
        modeBusy=true;((FrameworkElement)window.FindName("PlaybackPage")).IsEnabled=false;((FrameworkElement)window.FindName("CategoryPages")).IsEnabled=false;
        try{
            if(usb){if(!engine.Running && PlaybackModeApps.NativeInstalled())await PlaybackModeApps.NativeOperation(other,true);return;}
            if(!await engine.RestoreForModeSwitch())throw new IOException("Windows Bluetooth has not been restored yet. Finish adapter recovery before switching to native.");
            if(PlaybackModeApps.NativeInstalled())await PlaybackModeApps.NativeOperation(other,false);
            PlaybackModeApps.Open(other);window.Hide();
        }finally{modeBusy=false;((FrameworkElement)window.FindName("PlaybackPage")).IsEnabled=true;((FrameworkElement)window.FindName("CategoryPages")).IsEnabled=true;}
    }
    bool CodecAvailable(byte codec){
        var ids=new[]{"ldac","sbc","sbc-xq","aac","aptx","aptx-hd","ldac","lhdc-v5","opus","opus-pipewire"};
        if(codec>=ids.Length || (codec==6 && !File.Exists(Path.Combine(Ecifircas.Bundle,"ecifircas-sony-ldac.dll"))))return false;
        foreach(var item in engine.View<ComboBox>("CodecPicker").Items){var choice=item as Choice;if(choice!=null && choice.Id==ids[codec])return true;}
        return false;
    }
    string Read(string name){return engine.View<TextBlock>(name).Text;}
    NoiseSnapshot NoiseSnapshot(){return new NoiseSnapshot{Key=engine.Playing ? engine.SessionDirectory : null,Available=engine.Playing && !noiseBusy && !noiseUnavailable && noiseState!=null,Mode=noiseState==null ? 0 : noiseState.Mode};}
    readonly UsbPlaybackHealth healthReader=new UsbPlaybackHealth();
    PlaybackHealth Health(){return healthReader.Read(engine.StreamLog,engine.SessionDirectory,Identity(),engine.Playing,Read("Codec"),DateTime.UtcNow);}
    void Text(string name,string value){((TextBlock)window.FindName(name)).Text=value;}
    internal static void UpdateMeasurements(Window window,bool playing,string codec,string sampleRate,string rate,string channels){
        ((TextBlock)window.FindName("CurrentCodec")).Text=playing?codec:"-";
        ((TextBlock)window.FindName("CurrentFormat")).Text=playing?sampleRate:"-";
        ((TextBlock)window.FindName("MeasuredRate")).Text=playing?rate:"-";
        ((TextBlock)window.FindName("MeasurementNote")).Text=playing?channels+" · codec payload · one-second average":"USB playback is not active.";
    }
    void Click(string name){var button=engine.View<Button>(name);if(button.IsEnabled)button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));}
    static void Open(string uri){Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});}
    internal void Show(){window.Show();if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;window.Activate();}
    internal static bool KeepInTray(Window owner,CancelEventArgs args){if(current==null || current.window!=owner || current.exiting || !owner.IsLoaded)return false;args.Cancel=true;owner.Hide();return true;}
    internal PlaybackPreferences Preferences(){
        var selected=engine.View<ComboBox>("CodecPicker").SelectedItem as Choice;int codec=Array.IndexOf(new[]{"ldac","sbc","sbc-xq","aac","aptx","aptx-hd","sony","lhdc-v5","opus","opus-pipewire"},selected==null?"ldac":selected.Id);
        return new PlaybackPreferences{Codec=codec<=0 && engine.UsbSonyEncoder?(byte)6:(byte)Math.Max(0,codec),Mode=engine.View<CheckBox>("AutoBitrate").IsChecked==true?(byte)0:engine.View<RadioButton>("Quality990").IsChecked==true?(byte)1:engine.View<RadioButton>("Quality660").IsChecked==true?(byte)2:(byte)3,Depth=engine.View<RadioButton>("Depth16").IsChecked==true?(byte)1:engine.View<RadioButton>("Depth32").IsChecked==true?(byte)3:(byte)2,Latency=engine.UsbLatency,Rate=(byte)(Array.IndexOf(new[]{0,44100,48000,88200,96000,192000},engine.UsbSampleRate)),Enabled=engine.Running,Bitpool=(byte)engine.View<Slider>("SbcBitpool").Value,SbcOverride=engine.View<CheckBox>("SbcOverride").IsChecked==true};
    }
    async Task Save(PlaybackPreferences value){
        if(saving)return;var before=Preferences();string[] ids={"ldac","sbc","sbc-xq","aac","aptx","aptx-hd","sony","lhdc-v5","opus","opus-pipewire"};
        if(value.Codec==3 && !File.Exists(Path.Combine(Ecifircas.Bundle,"ecifircas-aac.dll"))){notice="The AAC encoder is missing from this USB bundle.";Refresh();return;}
        if(value.Codec==6 && !File.Exists(Path.Combine(Ecifircas.Bundle,"ecifircas-sony-ldac.dll"))){notice="The Sony encoder is missing from this USB bundle.";Refresh();return;}
        if(value.Comparison!=0){notice="This option is not yet connected to the USB engine. Your current settings are unchanged.";Refresh();return;}
        if(engine.Running && value.Codec!=before.Codec && !(value.IsLdac && before.IsLdac)){notice="Stop USB playback before changing codecs. Adapter recovery and the current pairing are preserved.";Refresh();return;}
        bool requestedLdacChange=value.IsLdac && before.IsLdac && (value.Rate!=before.Rate || value.Codec!=before.Codec);
        if(engine.Running && requestedLdacChange && !engine.CanReconnectAudio){notice="The current audio handoff is still finishing. Try this setting again when playback is ready.";Refresh();return;}
        saving=true;
        panel.View.IsEnabled=false;panel.SettingsView.IsEnabled=false;
        try{
            if(value.Rate>5 || (value.Rate==5 && value.Codec!=7) || (value.Codec==7 && value.Rate==3)){notice="That sample rate is not supported by the selected codec.";return;} undo=before;notice=null;
            bool reconnect=engine.CanReconnectAudio && (value.Rate!=before.Rate || value.Codec!=before.Codec || value.Latency!=before.Latency || (value.Codec==7 && value.Depth!=before.Depth) || NeedsSbcRenegotiation(value,engine.SbcNegotiatedMaximum));
            int requestedRate=(value.IsLdac || value.Codec==7)?new[]{48000,44100,48000,88200,96000,192000}[value.Rate]:48000;
            engine.UsbSampleRate=requestedRate;engine.UsbSonyEncoder=value.Codec==6;engine.UsbLatency=value.Latency;
            var picker=engine.View<ComboBox>("CodecPicker");foreach(Choice choice in picker.Items)if(choice.Id==ids[value.Codec==6?0:value.Codec]){picker.SelectedItem=choice;break;}
            engine.View<CheckBox>("AutoBitrate").IsChecked=value.Mode==0;
            engine.View<RadioButton>(value.Mode==2?"Quality660":value.Mode==3?"Quality330":"Quality990").IsChecked=true;
            engine.View<RadioButton>(value.Depth==1?"Depth16":value.Depth==3?"Depth32":"Depth24").IsChecked=true;
            engine.View<CheckBox>("SbcOverride").IsChecked=value.SbcOverride;
            if(value.Codec==1 || value.Codec==2)engine.SetUsbBitpool(value.Bitpool==0?value.Mode==1?(value.Codec==2?38:51):value.Mode==3?2:27:value.Bitpool);
            if(value.Enabled!=engine.Running)Click("Play");
            else if(reconnect){
                bool changedLdacFormat=value.IsLdac && before.IsLdac && (value.Rate!=before.Rate || value.Codec!=before.Codec);
                bool bridge=engine.CanReconnectAudio && NeedsHighRateBridge(before,value);
                if(bridge)await ReconnectHighLdacRateThrough48(before,value,requestedRate);
                else if(changedLdacFormat){
                    if(!await ApplyLdacFormat(requestedRate,value.Codec==6,"Applying the selected LDAC format.")){
                        int previousRate=new[]{48000,44100,48000,88200,96000,192000}[before.Rate];bool previousSony=before.Codec==6;
                        bool restored=await ApplyLdacFormat(previousRate,previousSony,"The selected LDAC format was not confirmed. Restoring the last confirmed format.");
                        notice=restored?"The selected LDAC format was not confirmed. The previous format is playing again.":"The LDAC format change could not be confirmed. Reconnect to resume at the previous format.";
                    }
                }else if(!engine.RequestAudioReconnect())notice="The audio session ended before the setting could be applied. Start playback again to use it.";
            }
            Persist();await Task.Yield();
        }finally{saving=false;panel.View.IsEnabled=true;panel.SettingsView.IsEnabled=true;Refresh();}
    }
    async Task<bool> ApplyLdacFormat(int sampleRate,bool sony,string message){
        engine.UsbSampleRate=sampleRate;engine.UsbSonyEncoder=sony;
        bool started=engine.RequestAudioReconnect(message);
        return started && await engine.WaitForUsbStreamAsync(sampleRate,sony,30000);
    }
    internal static bool NeedsHighRateBridge(PlaybackPreferences before,PlaybackPreferences requested){
        return before!=null && requested!=null && before.IsLdac && requested.IsLdac && before.Rate!=requested.Rate &&
            before.Rate>=3 && before.Rate<=4 && requested.Rate>=3 && requested.Rate<=4;
    }
    async Task ReconnectHighLdacRateThrough48(PlaybackPreferences before,PlaybackPreferences requested,int requestedRate){
        bool sony=requested.Codec==6;
        int previousRate=new[]{48000,44100,48000,88200,96000,192000}[before.Rate];
        bool bridgeReady=await ApplyLdacFormat(48000,sony,"Refreshing LDAC at 48 kHz before switching between high sample rates.");
        if(!bridgeReady){
            bool restored=await ApplyLdacFormat(previousRate,before.Codec==6,"Restoring the previous LDAC format after an unconfirmed handoff.");
            notice=restored?"The 48 kHz handoff could not be confirmed. The previous LDAC format is playing again.":"The 48 kHz handoff could not be confirmed. Reconnect to resume playback at the previous format.";
            return;
        }
        bool targetReady=await ApplyLdacFormat(requestedRate,sony,"Applying the selected LDAC sample rate to the refreshed stream.");
        if(targetReady)return;
        bool fallbackReady=await ApplyLdacFormat(48000,sony,"Returning to the confirmed 48 kHz LDAC format.");
        if(fallbackReady){requested.Rate=2;notice="The high-rate handoff did not complete. Playback is back at 48 kHz.";}
        else notice="The high-rate handoff did not complete. Use Reconnect to resume playback at 48 kHz.";
    }
    Task Retry(){if(engine.CanReconnectAudio)engine.RequestAudioReconnect();else if(!engine.Running)Click("Play");return Task.FromResult(0);}
    internal static bool NeedsSbcRenegotiation(PlaybackPreferences value,int agreedMaximum){
        int pool=value.Bitpool==0?value.Mode==1?(value.Codec==2?38:51):value.Mode==3?2:27:value.Bitpool;
        return (value.Codec==1 || value.Codec==2) && pool>agreedMaximum;
    }
    void Refresh(){
        Button("UsbRestoreWindows").IsEnabled=!restoringWindows && (engine.Running || engine.RecoveryRequired);
        Button("UsbRestoreWindows").Content=restoringWindows?"Restoring Windows Bluetooth...":"Restore Windows Bluetooth";
        Button("UsbRestoreWindows").Visibility=restoringWindows || engine.Running || engine.RecoveryRequired?Visibility.Visible:Visibility.Collapsed;
        string identity=Identity();
        var selectedRadio=engine.View<ComboBox>("Adapter").SelectedItem as Choice;
        string compatibility=selectedRadio==null?"No USB playback adapter is selected.":AdapterCompatibility.Describe(selectedRadio.Id,true,Devices.SupportedUsb(selectedRadio.Id));
        if(selectedRadio==null){foreach(var radio in engine.DetectedRadios)compatibility+="\n"+radio.Name+": "+AdapterCompatibility.Describe(radio.Id,true,Devices.SupportedUsb(radio.Id));}
        Text("AdapterCompatibility",compatibility);
        if(!saving && !engine.Running && identity!=selectedIdentity){selectedIdentity=identity;LoadDevice(identity);}
        if(saving)return;Text("InstalledHeadphones",Read("Destination"));Text("ConnectionState",Read("Status"));UpdateMeasurements(window,engine.Playing,Read("Codec"),Read("SampleRate"),Read("Rate"),Read("Channels"));Text("TimingStatus",Read("Footer"));
        var feedback=(TextBlock)window.FindName("UsbPlaybackFeedback");feedback.Text=engine.Playing?"":Read("Explanation");feedback.Visibility=string.IsNullOrEmpty(feedback.Text)?Visibility.Collapsed:Visibility.Visible;
        Text("UsbConnectionFeedback",Read("Status")+"\n"+Read("Explanation"));
        Text("AudioPathStatus","Windows output → loopback capture → USB engine at "+(engine.UsbSampleRate/1000.0).ToString("0.#")+" kHz → negotiated Bluetooth codec → headphones. Original file format is not exposed by loopback.");
        if(engine.Playing && engine.SessionDirectory!=eqSession){eqSession=engine.SessionDirectory;RestoreEqualizer();}
        if(!engine.Running)eqSession=null;
        ((FrameworkElement)window.FindName("UsbSbcFormatOptions")).Visibility=Preferences().Codec==1 || Preferences().Codec==2?Visibility.Visible:Visibility.Collapsed;
        ((FrameworkElement)window.FindName("UsbSbcFormatOptions")).IsEnabled=!engine.Running;
        ((FrameworkElement)window.FindName("UsbHeadphoneHint")).Visibility=Read("Destination").IndexOf("buds pro 2",StringComparison.OrdinalIgnoreCase)>=0?Visibility.Visible:Visibility.Collapsed;
        int n;int? battery=int.TryParse(Read("BatteryStatus"),out n)&&n>=0&&n<=100?(int?)n:null;BatteryPresenter.Paint((Border)window.FindName("BatteryFill"),(TextBlock)window.FindName("BatteryValue"),battery,44);
        panel.Update(new PlaybackControlReply{Available=true,MaximumCodec=9,Preferences=Preferences(),Phase=engine.Playing?(byte)2:(byte)0,EffectiveQuality=1},false,notice,engine.UsbSampleRate);
        if(!engine.Playing || noiseSession!=engine.SessionDirectory){noiseState=null;noiseUnavailable=false;noiseMessage=null;noiseSession=engine.Playing?engine.SessionDirectory:null;}
        bool sony=Regex.IsMatch(Read("Destination"),@"(?:\bSony\b|\bW[HF]-)",RegexOptions.IgnoreCase);
        if(engine.Playing && sony && !noiseBusy && !noiseUnavailable && DateTime.UtcNow>=nextNoiseRead){var pending=Noise(null);}
        panel.UpdateNoise(noiseState,noiseBusy,noiseMessage ?? (!engine.Playing?"Start USB playback to connect headphone controls.":!sony?"Use your headphones' controls.":noiseUnavailable?"Headphone controls are unavailable on this connection.":null));panel.LimitUsbFormats(File.Exists(Path.Combine(Ecifircas.Bundle,"ecifircas-sony-ldac.dll")));Button("UndoPlayback").IsEnabled=undo!=null;Button("UndoPlayback").Visibility=undo!=null?Visibility.Visible:Visibility.Collapsed;
    }
    async Task Noise(int? mode){
        if(noiseBusy || !engine.Playing || string.IsNullOrEmpty(engine.SessionDirectory))return;
        noiseBusy=true;noiseMessage=null;string session=engine.SessionDirectory;noiseSession=session;
        string revision=Guid.NewGuid().ToString("N").Substring(0,16);
        try{
            string file=Path.Combine(session,"noise-control"),temporary=file+".tmp";
            File.WriteAllText(temporary,revision+" "+(mode.HasValue?mode.Value.ToString(System.Globalization.CultureInfo.InvariantCulture):"read"));
            if(File.Exists(file))File.Replace(temporary,file,null);else File.Move(temporary,file);
            var watch=Stopwatch.StartNew();
            while(watch.Elapsed.TotalSeconds<50 && engine.Playing && engine.SessionDirectory==session){
                string reply=engine.UsbNoiseReply(revision);SonyControl.State state;bool unavailable;
                if(ParseNoiseReply(reply,revision,out state,out unavailable)){
                    if(engine.SessionDirectory!=session)return;
                    if(unavailable){noiseUnavailable=true;noiseMessage="Headphone controls are unavailable on this connection.";}
                    else{noiseState=state;noiseMessage=null;noiseUnavailable=false;noiseRevision++;}
                    return;
                }
                await Task.Delay(200);
            }
            if(engine.SessionDirectory==session){noiseUnavailable=true;noiseMessage="The headphones did not confirm the control request. Audio can keep playing.";}
        }catch(IOException){noiseMessage="Could not send the headphone control request.";}
        catch(UnauthorizedAccessException){noiseMessage="Could not access the playback control session.";}
        finally{noiseBusy=false;nextNoiseRead=DateTime.UtcNow.AddSeconds(15);Refresh();}
    }
    internal static bool ParseNoiseReply(string line,string revision,out SonyControl.State state,out bool unavailable){
        state=null;unavailable=false;if(line==null || revision==null || !Regex.IsMatch(revision,@"\A[0-9a-f]{16}\z"))return false;
        var match=Regex.Match(line,@"\AECIFIRCAS_SONY "+revision+@" (?:(confirmed) ([0-2]) ([0-9]{1,2})|(unavailable))\z");
        if(!match.Success)return false;
        if(match.Groups[4].Success){unavailable=true;return true;}
        int level=int.Parse(match.Groups[3].Value,System.Globalization.CultureInfo.InvariantCulture);if(level>20)return false;
        state=new SonyControl.State{Mode=int.Parse(match.Groups[2].Value,System.Globalization.CultureInfo.InvariantCulture),Level=level};return true;
    }
    async Task<EqReply> Equalizer(EqPreset preset,bool apply,bool read){
        if(read)return new EqReply{Available=true,Enabled=equalizerEnabled,Preset=equalizer.Copy()};
        if(!engine.Running || string.IsNullOrEmpty(engine.SessionDirectory))return new EqReply{Error="Start USB playback before applying EQ."};
        var selected=engine.View<ComboBox>("Headphones").SelectedItem as Choice;
        string identity=selected==null?null:selected.Id;
        string session=engine.SessionDirectory;
        var next=apply?preset.Copy():equalizer.Copy();next.Validate();
        ulong revision=BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(),0)|1UL;
        byte[] request=EqualizerControlClient.Encode(revision,next,apply);
        try{
            string path=Path.Combine(session,"equalizer"),temporary=path+".next";
            File.WriteAllBytes(temporary,request);if(File.Exists(path))File.Replace(temporary,path,null);else File.Move(temporary,path);
            var deadline=DateTime.UtcNow.AddSeconds(3);
            while(DateTime.UtcNow<deadline){
                await Task.Delay(100);
                var currentPeer=engine.View<ComboBox>("Headphones").SelectedItem as Choice;
                if(!engine.Running || engine.SessionDirectory!=session || (currentPeer==null?null:currentPeer.Id)!=identity)return new EqReply{Error="The USB session changed before EQ was confirmed."};
                if(engine.EqualizerApplied(revision)){equalizer=next;equalizerEnabled=apply;Persist();return new EqReply{Available=true,Enabled=apply,Preset=next.Copy()};}
            }
            return new EqReply{Error="USB EQ was not confirmed. The running engine may need updating."};
        }catch(IOException){return new EqReply{Error="Could not update USB EQ. Your previous confirmed settings are retained."};}
        catch(UnauthorizedAccessException){return new EqReply{Error="Windows blocked the USB EQ settings file."};}
    }
    string Identity(){var peer=engine.View<ComboBox>("Headphones").SelectedItem as Choice;var radio=engine.View<ComboBox>("Adapter").SelectedItem as Choice;return peer==null || radio==null?null:radio.Id+"/"+peer.Id;}
    void Persist(){if(loadingDevice)return;try{new UsbDeviceSettings{Playback=Preferences(),Equalizer=equalizer.Copy(),EqualizerEnabled=equalizerEnabled}.Save(Identity());}catch(Exception error){if(!(error is IOException || error is UnauthorizedAccessException || error is FormatException))throw;notice="Playback changed, but these device settings could not be saved.";}}
    async void LoadDevice(string identity){
        if(identity==null || loadingDevice)return;loadingDevice=true;
        try{var saved=UsbDeviceSettings.Load(identity);if(Identity()!=identity)return;equalizer=saved==null?EqPreset.Flat():saved.Equalizer;equalizerEnabled=saved!=null && saved.EqualizerEnabled;await Save(saved==null?new PlaybackPreferences{Codec=1,Bitpool=27,Depth=1,Rate=2,Enabled=false}:saved.Playback);}
        catch(Exception error){if(!(error is IOException || error is UnauthorizedAccessException || error is FormatException))throw;notice="Saved settings could not be read. Choose your playback settings again.";}
        finally{loadingDevice=false;if(Identity()!=identity)selectedIdentity=null;}
    }
    async void RestoreEqualizer(){var result=await Equalizer(equalizer,equalizerEnabled,false);if(!result.Available){notice=result.Error;Refresh();}}
    void CopyReport(){
        var radio=engine.View<ComboBox>("Adapter").SelectedItem as Choice;var id=Regex.Match(radio==null?"":radio.Id,@"VID_[0-9a-f]{4}&PID_[0-9a-f]{4}",RegexOptions.IgnoreCase);
        string report="ecifircas USB playback report\r\nWindows: "+Environment.OSVersion.Version+"\r\nController: "+(id.Success?id.Value:"Not detected")+"\r\nCodec: "+Read("Codec")+"\r\nSample rate: "+Read("SampleRate")+"\r\nMeasured bitrate: "+Read("Rate")+" kbps\r\nSBC bitpool: "+Preferences().Bitpool+"\r\nDescribe the headphones and what you heard:\r\n";
        foreach(var detected in engine.DetectedRadios){var hardware=Regex.Match(detected.Id??"",@"\AUSB\\(VID_[0-9a-f]{4}&PID_[0-9a-f]{4})",RegexOptions.IgnoreCase);if(hardware.Success)report+="Detected radio: "+hardware.Groups[1].Value.ToUpperInvariant()+" · "+(Devices.SupportedUsb(detected.Id)?"experimental USB candidate":"not enabled for USB")+"\r\n";}
        try{Clipboard.SetText(report);Text("UpdateStatus","Playback summary copied. Review it and add what you heard before sharing.");((TextBlock)window.FindName("UpdateStatus")).Visibility=Visibility.Visible;}catch(System.Runtime.InteropServices.ExternalException){notice="Clipboard busy. Try again.";}
    }
    void OpenTray(){
        if(flyout!=null){CloseTray();return;}var content=new StackPanel{Margin=new Thickness(18)};
        content.Children.Add(new TextBlock{Text=Read("Destination"),FontSize=19,Foreground=DesktopTheme.B("Text"),TextTrimming=TextTrimming.CharacterEllipsis});content.Children.Add(new TextBlock{Text=Read("Status")+" · "+Read("Rate")+" kbps",Foreground=DesktopTheme.B("Muted"),Margin=new Thickness(0,6,0,16)});
        Action<string,Action> add=(label,action)=>{var button=new Button{Content=label,Margin=new Thickness(0,0,0,7),Padding=new Thickness(12,9,12,9),Style=(Style)window.FindResource(typeof(Button))};button.Click+=(s,e)=>{CloseTray();action();};content.Children.Add(button);};add("Open ecifircas",Show);add("Settings",()=>{Show();DesktopShell.Navigate(window,true);});add("Exit and stop USB playback",()=>{exiting=true;window.Close();});
        flyout=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,Background=Brushes.Transparent,ShowInTaskbar=false,Topmost=true,Width=280,SizeToContent=SizeToContent.Height,Content=new Border{Background=DesktopTheme.B("Surface"),BorderBrush=DesktopTheme.B("Border"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(18),Child=content}};
        var opened=flyout;
        opened.Closed+=(s,e)=>{if(flyout==opened)flyout=null;};opened.Deactivated+=(s,e)=>{if(flyout==opened)CloseTray();};opened.Loaded+=(s,e)=>{var area=SystemParameters.WorkArea;opened.Left=area.Right-opened.ActualWidth-12;opened.Top=area.Bottom-opened.ActualHeight-12;};opened.Show();opened.Activate();
    }
    void CloseTray(){CloseFlyout(ref flyout);}
    internal static void CloseFlyout(ref Window value){
        var closing=value;
        value=null;
        if(closing!=null)closing.Close();
    }
    public void Dispose(){timer.Stop();CloseTray();tray.Visible=false;tray.Icon.Dispose();tray.Dispose();if(current==this)current=null;}
}

internal static partial class Ecifircas {
    [STAThread]
    private static int Main(string[] args) {
        if(args.Length>0 && args[0]=="--telephony-guard")return TelephonyGuardPanel.Run(args);
        AppDomain.CurrentDomain.UnhandledException+=(sender,eventArgs)=>RecordCrash(eventArgs.ExceptionObject as Exception);
        Dashboard.SonyProbeFirst=args.Length==1 && args[0]=="--sony-probe-first";
        var application = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        application.DispatcherUnhandledException+=(sender,eventArgs)=>RecordCrash(eventArgs.Exception);
        DesktopActivation activation=null;
        try {
            bool preview=args.Length==2 && args[0].StartsWith("--snapshot",StringComparison.Ordinal);
            if(!preview){activation=new DesktopActivation(true);if(activation.Existing){activation.Notify();return 0;}}
            Window window;
            window = DesktopMarkup.Load(typeof(Ecifircas).Assembly,"Main.xaml");
            using (var icon = typeof(Ecifircas).Assembly.GetManifestResourceStream("ecifircas.ico"))
                window.Icon = System.Windows.Media.Imaging.BitmapFrame.Create(icon, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            MatchCaption(window);
            DesktopTheme.Attach(window);DesktopMotion.Register(window);
            var brand = new BrandMotion(window);
            var controller = new Dashboard(window);
            if (args.Length == 2 && (args[0] == "--snapshot" || args[0] == "--snapshot-stream" || args[0] == "--snapshot-driver" || args[0] == "--snapshot-windows" || args[0] == "--snapshot-sbc")) {
                controller.Snapshot(args[1], args[0]);
                return 0;
            }
            var desktop=new UsbDesktop(window,controller);
            if(activation!=null)activation.Attach(window,desktop.Show);
            return application.Run(window);
        } catch (Exception error) {
            MessageBox.Show(error.Message, "ecifircas", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        } finally {if(activation!=null)activation.Dispose();}
    }

}

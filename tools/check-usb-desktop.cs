using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class CheckUsbDesktop {
    [STAThread]
    static int Main(string[] args) {
        try {
            new Application();
            if(!AdapterCompatibility.Describe(@"USB\VID_33FA&PID_0010\fixture",true,true).StartsWith("Tested USB controller") || !AdapterCompatibility.Describe(@"USB\VID_13D3&PID_3558\fixture",true,true).StartsWith("Experimental USB controller") || !AdapterCompatibility.Describe(@"USB\VID_9999&PID_9999\fixture",true,false).StartsWith("Not enabled for USB") || !AdapterCompatibility.Describe("9999:9999",false,false).StartsWith("Windows-managed"))throw new Exception("Compatibility guidance overclaims support or confuses native and USB modes.");
            Window flyout=new Window();var closing=flyout;int closeCalls=0;
            closing.Closing+=(sender,eventArgs)=>{closeCalls++;UsbDesktop.CloseFlyout(ref flyout);};
            UsbDesktop.CloseFlyout(ref flyout);
            if(flyout!=null || closeCalls!=1)throw new Exception("Tray closure re-entered the closing window.");
            Exception captured;
            try{throw new IOException("private-fixture-key C:\\Users\\private-fixture\\secret");}catch(Exception error){captured=error;}
            string summary=Ecifircas.CrashSummary(captured);
            if(!summary.Contains("System.IO.IOException") || !summary.Contains("CheckUsbDesktop.Main") || summary.Contains("private-fixture") || summary.Contains("C:\\Users"))throw new Exception("Crash summaries lost diagnostic frames or retained private exception contents.");
            if(!UsbDesktop.NeedsSbcRenegotiation(new PlaybackPreferences{Codec=1,Bitpool=53},51) || !UsbDesktop.NeedsSbcRenegotiation(new PlaybackPreferences{Codec=1,Bitpool=0,Mode=1},27) || UsbDesktop.NeedsSbcRenegotiation(new PlaybackPreferences{Codec=1,Bitpool=51},53) || UsbDesktop.NeedsSbcRenegotiation(new PlaybackPreferences{Codec=0,Bitpool=53},51))throw new Exception("SBC ceiling changes do not follow the negotiated range.");
            var aac=Dashboard.StreamMeasurement("ECIFIRCAS_STREAM AAC 48000 Stereo 256 256 16 157");
            if(!aac.Success || aac.Groups[1].Value!="AAC" || aac.Groups["rate"].Value!="48000" || aac.Groups[5].Value!="157")throw new Exception("AAC telemetry does not reach the USB dashboard parser.");
            if(Dashboard.StreamMeasurement("ECIFIRCAS_STREAM AAC 0 Stereo 256 256 16 157").Success)throw new Exception("Invalid AAC telemetry was accepted.");
            SonyControl.State noise;bool unavailable;
            const string request="1234567890abcdef";
            if(!UsbDesktop.ParseNoiseReply("ECIFIRCAS_SONY "+request+" confirmed 1 20",request,out noise,out unavailable) || noise.Mode!=1 || noise.Level!=20 || unavailable)throw new Exception("Confirmed USB headphone control state was lost.");
            if(UsbDesktop.ParseNoiseReply("ECIFIRCAS_SONY fedcba0987654321 confirmed 2 20",request,out noise,out unavailable) || UsbDesktop.ParseNoiseReply("ECIFIRCAS_SONY "+request+" confirmed 3 20",request,out noise,out unavailable) || UsbDesktop.ParseNoiseReply("ECIFIRCAS_SONY "+request+" confirmed 1 99",request,out noise,out unavailable))throw new Exception("USB headphone controls accepted stale or invalid confirmation.");
            if(!UsbDesktop.ParseNoiseReply("ECIFIRCAS_SONY "+request+" unavailable",request,out noise,out unavailable) || !unavailable || noise!=null)throw new Exception("Unsupported USB headphone controls were not reported honestly.");
            using(var catalog=typeof(Ecifircas).Assembly.GetManifestResourceStream("controllers.csv"))using(var rows=new StreamReader(catalog)){
                rows.ReadLine();string row;int entries=0;while((row=rows.ReadLine())!=null){if(row.Length==0)continue;var fields=row.Split(',');string id=@"USB\VID_"+fields[0]+"&PID_"+fields[1]+@"\fixture";if(!Devices.SupportedUsb(id) || Devices.SupportedUsb(id.Replace(@"\fixture",@"&MI_01\fixture")))throw new Exception("Controller catalog and USB authorization disagree.");entries++;}if(entries<22)throw new Exception("Controller catalog entries were unexpectedly lost.");
            }
            var physical=new Choice(@"USB\VID_33FA&PID_0010\fixture","Bluetooth adapter"){DriverService="BTHUSB"};
            var adapters=Dashboard.UsbChoices(new[]{new Choice("windows-bluetooth","Windows Bluetooth"){DriverService="BTHUSB"},physical},null);
            if(adapters.Count!=1 || adapters[0]!=physical)throw new Exception("USB playback selected a Windows-only placeholder instead of a physical adapter.");
            string modeBundle=Environment.GetEnvironmentVariable("ECIFIRCAS_MODE_TEST_BUNDLE");
            if(!string.IsNullOrEmpty(modeBundle)){
                string native=Path.Combine(modeBundle,"native","ecifircas-native.exe"),usb=Path.Combine(modeBundle,"usb","ecifircas.exe");
                if(!PlaybackModeApps.IsRole(native,false) || PlaybackModeApps.IsRole(native,true) || !PlaybackModeApps.IsRole(usb,true) || PlaybackModeApps.IsRole(usb,false))throw new Exception("The mode launcher accepted the wrong companion app.");
            }
            if(!Devices.SupportedUsb(@"USB\VID_13D3&PID_3558\fixture") || Devices.SupportedUsb(@"BTH\MS_RFCOMM") || Devices.SupportedUsb(@"PCI\VEN_10EC&DEV_C821"))throw new Exception("USB radio selection accepted a non-radio identifier.");
            Window window;
            using(var stream=typeof(Ecifircas).Assembly.GetManifestResourceStream("Main.xaml"))window=(Window)XamlReader.Load(stream);
            DesktopTheme.Attach(window);DesktopMotion.Reduced=true;
            UsbDesktop.UpdateMeasurements(window,false,"LDAC","48 kHz","990","Stereo");
            if(((TextBlock)window.FindName("MeasuredRate")).Text!="-" || ((TextBlock)window.FindName("CurrentCodec")).Text!="-")throw new Exception("An idle USB preset was displayed as measured playback.");
            UsbDesktop.UpdateMeasurements(window,true,"LDAC","48 kHz","659","Stereo");
            if(((TextBlock)window.FindName("MeasuredRate")).Text!="659")throw new Exception("The actual USB send rate was replaced by a preset.");
            UsbDesktop.UpdateMeasurements(window,false,"LDAC","48 kHz","990","Stereo");
            if(((TextBlock)window.FindName("MeasuredRate")).Text!="-")throw new Exception("Stopping USB playback left stale measurements visible.");
            Require<TextBlock>(window,"UsbPlaybackFeedback");
            Require<TextBlock>(window,"AdapterCompatibility");
            Require<Button>(window,"UsbRestoreWindows");
            var deviceChoice=new ComboBox{Style=(Style)window.FindResource(typeof(ComboBox)),DisplayMemberPath="Name",Width=300};deviceChoice.Items.Add(new NamedDeviceFixture{Name="Regression headphones"});deviceChoice.SelectedIndex=0;
            deviceChoice.Measure(new Size(300,50));deviceChoice.Arrange(new Rect(0,0,300,50));deviceChoice.UpdateLayout();
            if(!HasText(deviceChoice,"Regression headphones"))throw new Exception("The selected device renders its object type instead of its name.");
            DesktopShell.Demo=true;new DesktopShell(window);
            var panel=new PlaybackPanel(value=>System.Threading.Tasks.Task.FromResult(0),()=>System.Threading.Tasks.Task.FromResult(0),false,true);
            var preferences=new PlaybackPreferences{Codec=7,Rate=5,Depth=2,Enabled=false};
            var saved=new UsbDeviceSettings{Playback=preferences,Equalizer=EqPreset.Flat(),EqualizerEnabled=true};
            var restored=UsbDeviceSettings.Decode(saved.Encode());
            if(restored.Playback.Rate!=5 || restored.Playback.Codec!=7 || !restored.EqualizerEnabled || restored.Playback.Enabled)throw new Exception("USB device format or EQ failed to round-trip safely.");
            panel.Update(new PlaybackControlReply{Available=true,MaximumCodec=9,Preferences=preferences},false,null,192000);panel.LimitUsbFormats(true);
            var codecChoice=(ComboBox)typeof(PlaybackPanel).GetField("codec",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(panel);
            if(((ComboBoxItem)codecChoice.Items[3]).IsEnabled!=File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ecifircas-aac.dll")))throw new Exception("USB AAC availability does not match the bundled encoder.");
            var sampleChoice=(ComboBox)typeof(PlaybackPanel).GetField("rateChoice",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(panel);
            if(!sampleChoice.IsEnabled || sampleChoice.SelectedIndex!=5 || Array.IndexOf((int[])sampleChoice.Tag,5)<0 || Array.IndexOf((int[])sampleChoice.Tag,3)>=0)throw new Exception("LHDC formats did not reach the shared USB controls.");
            if(PlaybackControlClient.Encode(1,1,preferences)[4]!=8)throw new Exception("192 kHz requires the new native protocol.");
            ((Border)window.FindName("SettingsHost")).Child=panel.View;
            ((Border)window.FindName("AdvancedSettingsHost")).Child=panel.SettingsView;
            panel.Update(new PlaybackControlReply{Available=true,MaximumCodec=7,Phase=2,EffectiveQuality=1,Preferences=new PlaybackPreferences{Codec=0,Rate=2,Depth=2,Mode=0,Enabled=true}},false,null,48000);
            panel.UpdateNoise(null,false,"CMF control transport awaits hardware verification.");panel.LimitUsbFormats();
            foreach(string name in new[]{"Play","Pair","Reconnect","Install","Restore","Refresh","BackgroundPlayback","Logs","Defaults","SettingsTab","PlaybackTab","WindowClose","WindowMinimize","WindowMaximize"})Require<Button>(window,name);
            foreach(string name in new[]{"Adapter","Headphones","CodecPicker","SbcBlocks","SbcSubbands","SbcAllocation"})Require<ComboBox>(window,name);
            foreach(string name in new[]{"Quality330","Quality660","Quality990","Depth16","Depth24","Depth32"})Require<RadioButton>(window,name);
            foreach(string name in new[]{"Status","Destination","Explanation","Rate","Format","Codec","SampleRate","Channels","ActivePcmDepth","Footer","SbcBitpoolValue","SbcLimit","SbcWarning","DriverHint","SetupHint"})Require<TextBlock>(window,name);
            Require<Grid>(window,"StreamDetails");Require<Slider>(window,"SbcBitpool");Require<Expander>(window,"DriverOptions");
            if(args.Length==1){
                Directory.CreateDirectory(args[0]);
                ((TextBlock)window.FindName("InstalledHeadphones")).Text="CMF Buds Pro 2";
                ((TextBlock)window.FindName("ConnectionState")).Text="Streaming · interface preview";
                ((TextBlock)window.FindName("CurrentCodec")).Text="LDAC";
                ((TextBlock)window.FindName("CurrentFormat")).Text="48 kHz";
                ((TextBlock)window.FindName("MeasuredRate")).Text="990";
                Require<TextBlock>(window,"Destination").Text="CMF Buds Pro 2";
                Require<TextBlock>(window,"Status").Text="Streaming";
                Require<TextBlock>(window,"Explanation").Text="Windows audio through USB playback.";
                Require<TextBlock>(window,"Codec").Text="LDAC";
                Require<TextBlock>(window,"SampleRate").Text="48 kHz";
                Require<TextBlock>(window,"Channels").Text="Stereo";
                Require<TextBlock>(window,"ActivePcmDepth").Text="24-bit";
                Require<TextBlock>(window,"Footer").Text="Interface preview · illustrative playback values";
                Require<ComboBox>(window,"CodecPicker").Items.Add("LDAC");Require<ComboBox>(window,"CodecPicker").SelectedIndex=0;
                foreach(string theme in new[]{"Dark","Light"}){
                    DesktopTheme.Apply(theme,false,false);Render(window,Path.Combine(args[0],"usb-"+theme.ToLowerInvariant()+".png"));
                }
                ((FrameworkElement)window.FindName("PlaybackPage")).Visibility=Visibility.Collapsed;
                ((FrameworkElement)window.FindName("SettingsPage")).Visibility=Visibility.Visible;
                DesktopTheme.Apply("Dark",false,false);Render(window,Path.Combine(args[0],"usb-settings.png"));
            }
            Console.WriteLine("USB desktop loaded; playback controls and settings names retain their expected types. No Bluetooth or driver action executed.");
            window.Close();return 0;
        }catch(Exception error){Console.Error.WriteLine(error.ToString());return 1;}
    }
    static T Require<T>(Window window,string name) where T:class {
        var value=(window.FindName("UsbEngine_"+name) ?? window.FindName(name)) as T;if(value==null)throw new InvalidOperationException("Missing or incompatible USB control: "+name);return value;
    }
    static bool HasText(DependencyObject root,string expected){var text=root as TextBlock;if(text!=null && text.Text==expected)return true;for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)if(HasText(VisualTreeHelper.GetChild(root,i),expected))return true;return false;}
    static void Render(Window window,string path){
        var view=(FrameworkElement)window.Content;var size=new Size(window.Width,window.Height);
        view.Measure(size);view.Arrange(new Rect(size));view.UpdateLayout();
        var bitmap=new RenderTargetBitmap((int)size.Width,(int)size.Height,96,96,PixelFormats.Pbgra32);bitmap.Render(view);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(path))encoder.Save(file);
    }
}
internal sealed class NamedDeviceFixture {public string Name {get;set;}}

using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Text;

class EcifircasSetup {
    const string ServiceName = "EcifircasNativeLab";
    const string Guide = "https://github.com/jvnee/ecifircas/blob/main/docs/SETUP.md";
    internal static Window window;
    static TextBlock state, detail;
    static Button install, remove;
    static CheckBox consent;
    static ComboBox headphones;
    static TextBlock adapter;
    static bool busy;
    static bool loadingHeadphones;
    static bool previewMode;
    static BrandMotion brand;
    static bool? lastInstalled;

    [STAThread] static int Main(string[] args) { if(args.Length>0 && args[0]=="--telephony-guard")return TelephonyGuardPanel.Run(args); DesktopShell.Demo=Array.IndexOf(args,"--demo")>=0 || Assembly.GetExecutingAssembly().GetName().Name=="ecifircas-preview"; if((args.Length==4 || args.Length==6) && args[0]=="--render")return DesktopPreview.Render(args[1],args[2],args[3],args.Length==6 ? Int32.Parse(args[4]) : 860,args.Length==6 ? Int32.Parse(args[5]) : 850); if(args.Length==1 && args[0]=="--self-test")return DesktopChecks.Run();
        try {
#if LOCAL_PREVIEW
            if (args.Length > 0 && (args[0] == "--install" || args[0] == "--remove" || args[0] == "--check" || args[0]=="--suspend-native" || args[0]=="--resume-native")) return 2;
#endif
            if (args.Length == 2 && (args[0] == "--export-preview" || args[0] == "--export-settings-preview")) {
                BuildWindow();
                if(args[0] == "--export-settings-preview") {
                    ((FrameworkElement)window.FindName("PlaybackPage")).Visibility=Visibility.Collapsed;
                    ((FrameworkElement)window.FindName("SettingsPage")).Visibility=Visibility.Visible;
                }
                ExportPreview(args[1]);
                brand.Dispose();
                window.Close();
                return 0;
            }
            if (args.Length == 1 && args[0] == "--verify") {
                using(Stream modePayload=Assembly.GetExecutingAssembly().GetManifestResourceStream("mode.zip"))using(var mode=new ZipArchive(modePayload,ZipArchiveMode.Read)){
                    if(mode.Entries.Count!=4 || mode.GetEntry("Setup.ps1")==null || mode.GetEntry("PlaybackMode.ps1")==null || mode.GetEntry("DeviceSetup.cs")==null || mode.GetEntry("manifest.json")==null)return 1;
                }
                using (Stream payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
                using (var zip = new ZipArchive(payload, ZipArchiveMode.Read)) {
                    if (zip.GetEntry("manifest.json") == null || zip.GetEntry("Setup.ps1") == null) return 1;
                    return 0;
                }
            }
            if (args.Length == 1 && (args[0]=="--suspend-native" || args[0]=="--resume-native")) {
                if(!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))return 5;
                return SetupRunner.Run(args[0]=="--suspend-native"?"SuspendNative":"ResumeNative","");
            }
            if ((args.Length == 1 || args.Length == 2) && (args[0] == "--install" || args[0] == "--remove" || args[0] == "--check")) {
                if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)) return 5;
                string token=args.Length==2?args[1]:"";
                if(token.Length>4096 || (token.Length>0 && !System.Text.RegularExpressions.Regex.IsMatch(token,@"^[A-Za-z0-9+/=]+$"))) return 2;
                return SetupRunner.Run(args[0].Substring(2),token);
            }
            bool preview = args.Length == 1 && args[0] == "--preview";
            bool startInTray = args.Length == 1 && args[0] == "--tray";
#if LOCAL_PREVIEW
            preview = true;
#endif
            if (args.Length != 0 && !preview && !startInTray) return 2;
            previewMode = preview;
            using(var activation=new DesktopActivation()) {
            if(activation.Existing){if(!startInTray)activation.Notify();return 0;}
            BuildWindow();
            if (preview) {
                // Local visual testing never offers driver installation/removal.
                install.Visibility = remove.Visibility = consent.Visibility = Visibility.Collapsed;
                ((TextBlock)window.FindName("Version")).Text += " · local preview";
            }
            if(startInTray){window.Opacity=0;window.ShowInTaskbar=false;window.ShowActivated=false;window.Loaded+=(s,e)=>window.Hide();}
            using (var companion = new DesktopCompanion(window, Installed, () => busy, DesktopShell.Demo)) { new DesktopShell(window);
                activation.Attach(window,companion.ActivateWindow);
                new Application().Run(window);
            }
            }
            return 0;
        } catch (Exception error) {
            if(args.Length==1 && (args[0]=="--suspend-native" || args[0]=="--resume-native"))return 34;
            MessageBox.Show(error.Message, "ecifircas", MessageBoxButton.OK, MessageBoxImage.Information);
            return 1;
        }
    }

    internal static void BuildWindow() {
        window = DesktopMarkup.Load(Assembly.GetExecutingAssembly(),"Setup.xaml");
        ((TextBlock)window.FindName("Version")).Text = ReleaseVersion.Value + " / test-signed drivers";
        DesktopTheme.Attach(window); brand = new BrandMotion(window);
        ((Border)window.FindName("PlaybackModeHost")).Child=new PlaybackModePanel(false,SwitchMode).View;

        state=(TextBlock)window.FindName("State"); detail=(TextBlock)window.FindName("Detail");
        consent=(CheckBox)window.FindName("Consent"); install=(Button)window.FindName("Install"); remove=(Button)window.FindName("Remove");
        headphones=(ComboBox)window.FindName("Headphones"); adapter=(TextBlock)window.FindName("Adapter");
        headphones.SelectionChanged += (sender,e) => { var device=headphones.SelectedItem as EcifircasDeviceSetup.Headset; adapter.Text=device==null?"Pair headphones in Windows Bluetooth, then refresh.":"Adapter: "+device.Adapter+". Windows manages this radio."; if(!loadingHeadphones)Refresh(); };
        ((Button)window.FindName("Refresh")).Click += (sender,e) => {LoadHeadphones();Refresh();};
        install.Click += async (sender, e) => await Elevate("--install");
        remove.Click += async (sender, e) => {
            if (MessageBox.Show("Stop native playback and restore the Microsoft headset audio driver? Restart Windows afterward.","Remove ecifircas",MessageBoxButton.OKCancel)==MessageBoxResult.OK) await Elevate("--remove");
        };
        ((Button)window.FindName("Help")).Click += (sender,e) => Open(Guide);
        ((Button)window.FindName("Sound")).Click += (sender,e) => Open("ms-settings:sound");
        consent.Checked += (sender,e) => Refresh(); consent.Unchecked += (sender,e) => Refresh();
        window.Closing += (sender,e) => { if (busy) e.Cancel=true; };
        LoadHeadphones(); Refresh();
    }
    static void Open(string destination) { Process.Start(new ProcessStartInfo(destination) { UseShellExecute=true }); }
    static async Task SwitchMode(bool usb){
        if(busy || previewMode || DesktopShell.Demo)throw new InvalidOperationException("Mode switching is unavailable in the design preview or while setup is running.");
        if(!usb){if(Installed())await PlaybackModeApps.NativeOperation(Assembly.GetExecutingAssembly().Location,false);return;}
        string other=PlaybackModeApps.Resolve(true);busy=true;Refresh();
        try{
            bool suspended=PlaybackModeApps.NativeInstalled();
            if(suspended)await PlaybackModeApps.NativeOperation(Assembly.GetExecutingAssembly().Location,true);
            Exception launchError=null;try{PlaybackModeApps.Open(other);}catch(Exception error){launchError=error;}
            if(launchError!=null){if(suspended)await PlaybackModeApps.NativeOperation(Assembly.GetExecutingAssembly().Location,false);throw launchError;}
            window.Hide();
        }finally{busy=false;Refresh();}
    }
    static void ExportPreview(string path) {
        var host = (Border)window.FindName("SettingsHost");
        if (host.Child == null) {
            var panel = new PlaybackPanel(value => Task.FromResult(0), () => Task.FromResult(0), false);
            var bound = EcifircasDeviceSetup.BoundHeadset();
            var reply = bound == null ? new PlaybackControlReply { Error = "Connect the local playback service to load saved settings." }
                : PlaybackControlClient.Exchange(0, PlaybackControlClient.DeviceKey(bound.Instance), new PlaybackPreferences()).GetAwaiter().GetResult();
            panel.Update(reply, false, null);
            host.Child = panel.View;
            ((Border)window.FindName("AdvancedSettingsHost")).Child = panel.SettingsView;
            var desktop=new DesktopSettingsPanel(DesktopPreferences.Load(),value=>Task.FromResult("Preview only."),()=>Task.FromResult<System.Collections.Generic.IList<AudioOutput>>(new System.Collections.Generic.List<AudioOutput>()));
            ((Border)window.FindName("DesktopSettingsHost")).Child=desktop.View;
            var tuner=new StabilityTuner(()=>reply,value=>Task.FromResult(false));
            ((Border)window.FindName("TuningHost")).Child=new StabilityTunerPanel(tuner).View;
            var snapshot = PlaybackStatus.Read();
            if (reply.Available && reply.Phase == 2 && snapshot.Current(DateTime.UtcNow)) {
                ((TextBlock)window.FindName("ConnectionState")).Text = "Streaming";
                ((TextBlock)window.FindName("CurrentCodec")).Text = snapshot.Codec;
                ((TextBlock)window.FindName("CurrentFormat")).Text = snapshot.SampleRate.HasValue ? (snapshot.SampleRate.Value / 1000.0).ToString("0.#") + " kHz" : "-";
                ((TextBlock)window.FindName("MeasuredRate")).Text = snapshot.Rate(DateTime.UtcNow);
                ((TextBlock)window.FindName("MeasurementNote")).Text = "Stereo · Codec payload · one-second average";
            }
        }
        // Render the actual view, without a desktop capture, cursor, or non-client chrome.
        var content = (FrameworkElement)window.Content;
        window.Content = null;
        var surface = new Border {
            Width = 760, Height = 950,
            Resources = window.Resources,
            CornerRadius = new CornerRadius(24),
            Clip = new RectangleGeometry(new Rect(0, 0, 760, 950), 24, 24),
            Background = DesktopTheme.B("Window"),
            Child = content
        };
        System.Windows.Documents.TextElement.SetForeground(surface, window.Foreground);
        System.Windows.Documents.TextElement.SetFontFamily(surface, window.FontFamily);
        surface.Measure(new Size(760, 950));
        surface.Arrange(new Rect(0, 0, 760, 950));
        surface.UpdateLayout();
        var bitmap = new RenderTargetBitmap(1140, 1425, 144, 144, PixelFormats.Pbgra32);
        bitmap.Render(surface);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write)) encoder.Save(file);
    }
    static bool Installed() {
        try { using(var service=new ServiceController(ServiceName)) { var status=service.Status; return true; } }
        catch(InvalidOperationException) { }
        return EcifircasDeviceSetup.BoundHeadset() != null || EcifircasDeviceSetup.HasRenderOutput();
    }
    static void Refresh() {
        bool installed=Installed();
        var bound = installed ? EcifircasDeviceSetup.BoundHeadset() : null;
        bool ready=false;
        try { using(var service=new ServiceController(ServiceName)) { ready=service.Status==ServiceControllerStatus.Running && bound!=null && EcifircasDeviceSetup.HasRenderOutput(); } }
        catch(InvalidOperationException) { }
        state.Text=ready ? "Native playback is ready." : installed ? "Native playback needs recovery." : "LDAC, with the app closed.";
        detail.Text=ready ? "Use the installed headphone output in Windows Sound. The background service starts with Windows and reconnects when you turn the headset on." : installed ? "Reconnect your adapter and headphones, then remove playback to finish recovery. Restart Windows if requested before installing again." : "Install once, select the ecifircas audio output, then turn your headphones on to listen. Windows keeps control of your Bluetooth adapter.";
        install.Visibility = installed || previewMode ? Visibility.Collapsed : Visibility.Visible;
        consent.Visibility = installed || previewMode ? Visibility.Collapsed : Visibility.Visible;
        remove.Visibility = installed && !previewMode ? Visibility.Visible : Visibility.Collapsed;
        headphones.Visibility=Visibility.Visible;headphones.IsEnabled=!busy && !installed;headphones.ToolTip=installed ? "Playback is configured for these headphones. Remove native playback before selecting different headphones." : "Choose paired headphones";
        var installedName = (TextBlock)window.FindName("InstalledHeadphones");
        installedName.Visibility = Visibility.Visible;
        var selected = headphones.SelectedItem as EcifircasDeviceSetup.Headset;
        ((TextBlock)window.FindName("AdapterCompatibility")).Text=selected==null?"Pair headphones in Windows, then select them here to check their Bluetooth connection. Native playback keeps the Windows radio driver.":AdapterCompatibility.Describe(selected.AdapterHardwareId,false,true);
        installedName.Text = bound != null ? bound.Name : selected != null ? selected.Name : "Bluetooth headphones";
        if (lastInstalled != installed) {
            ((Expander)window.FindName("Requirements")).IsExpanded = !installed;
            lastInstalled = installed;
        }
        install.IsEnabled = !busy && !installed && consent.IsChecked == true && selected != null;
        remove.IsEnabled = !busy && installed;
        consent.IsEnabled = !busy;
        headphones.IsEnabled = !busy && !installed;
    }
    static void LoadHeadphones() { loadingHeadphones=true;try{if(DesktopShell.Demo){headphones.ItemsSource=new[]{new EcifircasDeviceSetup.Headset{Name="WH-1000XM5",Instance="design-preview",Adapter="Preview adapter"}};headphones.SelectedIndex=0;return;}
        try { headphones.ItemsSource=EcifircasDeviceSetup.Headsets(); if(headphones.Items.Count>0) headphones.SelectedIndex=0; else adapter.Text="Pair headphones in Windows Bluetooth, then refresh."; }
        catch(Exception error) { adapter.Text="Could not read paired devices: "+error.Message; }
        }finally{loadingHeadphones=false;}
    }
    static async Task Elevate(string action) {
        busy=true; Refresh(); state.Text="Waiting for Windows setup...";
        try {
            string exe=Assembly.GetExecutingAssembly().Location;
            var headset=headphones.SelectedItem as EcifircasDeviceSetup.Headset;
            string token=action=="--install" && headset!=null ? " "+Convert.ToBase64String(Encoding.UTF8.GetBytes(headset.Instance)) : "";
            using(var process=Process.Start(new ProcessStartInfo(exe,action+token) { UseShellExecute=true, Verb="runas" })) {
                int result=await Task.Run(() => { process.WaitForExit(); return process.ExitCode; });
                if(result!=0) MessageBox.Show("Setup did not complete. The elevated setup window shows the reason and log location.","ecifircas");
            }
        } catch(System.ComponentModel.Win32Exception error) {
            MessageBox.Show(error.NativeErrorCode==1223 ? "Windows setup was cancelled." : error.Message,"ecifircas");
        } finally { busy=false; Refresh(); }
    }
}

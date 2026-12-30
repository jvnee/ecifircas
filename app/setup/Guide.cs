using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;

internal sealed class Guide {
    readonly Window window;
    readonly StackPanel page;
    readonly Button next,back;
    readonly TextBlock message;
    Action primary,previous;
    bool busy;
    Checks state;
    string selected;
    Checks.RadioInfo radio;
    bool? pendingTest;
    static Brush Color(string hex){return (Brush)new BrushConverter().ConvertFromString(hex);}
    static TextBlock Label(string text,double size=14,string color="#555F70",bool strong=false){
        return new TextBlock{Text=SetupLanguage.Translate(text),FontSize=size,Foreground=Color(color),FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap};
    }
    Guide(){
        using(var stream=Package.Resource("Guide.xaml"))window=(Window)XamlReader.Load(stream);
        page=(StackPanel)window.FindName("Page");
        next=(Button)window.FindName("Next");back=(Button)window.FindName("Back");
        message=(TextBlock)window.FindName("Message");
        var language=(ComboBox)window.FindName("Language");
        language.ItemsSource=SetupLanguage.Names;
        language.SelectedIndex=SetupLanguage.Index;
        language.SelectionChanged+=(s,e)=>{
            if(language.SelectedIndex<0 || busy)return;
            SetupLanguage.Index=language.SelectedIndex;
            Start();
        };
        next.Click+=(s,e)=>primary();back.Click+=(s,e)=>previous();
        window.Closing+=(s,e)=>{if(busy)e.Cancel=true;};
        window.MaxHeight=SystemParameters.WorkArea.Height;
    }
    void Page(string step,string title,string subtitle,string action,Action go,Action prev){
        page.Children.Clear();
        ((StackPanel)window.FindName("Footer")).Visibility=prev==null && go==null?Visibility.Collapsed:Visibility.Visible;
        ((ComboBox)window.FindName("Language")).Visibility=prev==null?Visibility.Visible:Visibility.Collapsed;
        ((ScrollViewer)window.FindName("Scroll")).ScrollToTop();
        ((TextBlock)window.FindName("Step")).Text=step;
        message.Text="";
        primary=go;previous=prev;
        next.Visibility=go==null?Visibility.Collapsed:Visibility.Visible;
        next.IsEnabled=true;next.Content=SetupLanguage.Translate(action);
        back.Visibility=prev==null?Visibility.Collapsed:Visibility.Visible;
        back.Content=SetupLanguage.Translate("Back");
        page.Children.Add(Label(title,29,"#171A20",true));
        var note=Label(subtitle);note.Margin=new Thickness(0,6,0,16);page.Children.Add(note);
        if(SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast){
            var move=new TranslateTransform();page.RenderTransform=move;
            move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(6,0,TimeSpan.FromMilliseconds(170)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
        }
    }
    void Option(string icon,string name,string description,Action run){
        var panel=new DockPanel();
        var mark=new Border{Background=Color("#EEF3FE"),Width=42,Height=42,CornerRadius=new CornerRadius(13),Margin=new Thickness(0,0,16,0),Child=new TextBlock{Text=icon,FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),FontSize=20,Foreground=Color("#2959B9"),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center}};
        panel.Children.Add(mark);
        var arrow=Label("›",22);DockPanel.SetDock(arrow,Dock.Right);arrow.VerticalAlignment=VerticalAlignment.Center;panel.Children.Add(arrow);
        var text=new StackPanel{Margin=new Thickness(0,0,12,0)};text.Children.Add(Label(name,16,"#15191F",true));
        var detail=Label(description,13);detail.Margin=new Thickness(0,3,0,0);text.Children.Add(detail);panel.Children.Add(text);
        var button=new Button{Content=panel,HorizontalContentAlignment=HorizontalAlignment.Stretch,Background=Brushes.White,Padding=new Thickness(18,16,18,16),Margin=new Thickness(0,0,0,10)};
        System.Windows.Automation.AutomationProperties.SetName(button,SetupLanguage.Translate(name));
        button.Click+=(s,e)=>run();page.Children.Add(button);
    }
    void Row(string key,string value,bool ok){
        var panel=new Grid();panel.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});panel.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.4,GridUnitType.Star)});
        panel.Children.Add(Label(key,13,"#272D39",true));var right=Label(value,13,ok?"#12674D":"#93501A");Grid.SetColumn(right,1);right.TextAlignment=TextAlignment.Right;panel.Children.Add(right);
        page.Children.Add(new Border{Background=Brushes.White,Child=panel,CornerRadius=new CornerRadius(9),Padding=new Thickness(14,9,14,9),Margin=new Thickness(0,0,0,3)});
    }
    async void Work(string status,Func<Task> job){
        if(busy)return;
        busy=true;page.IsEnabled=false;back.IsEnabled=false;next.IsHitTestVisible=false;next.Focusable=false;
        ((ComboBox)window.FindName("Language")).IsEnabled=false;
        message.Text=status;
        ((StackPanel)window.FindName("Footer")).Visibility=Visibility.Visible;
        var progress=(ProgressBar)window.FindName("Progress");progress.Visibility=Visibility.Visible;
        try{await job();if(message.Text==status)message.Text="";}
        catch(Exception error){var win=error as Win32Exception;message.Text=win!=null&&win.NativeErrorCode==1223?"Windows cancelled the request. You can try again.":error.Message;}
        finally{busy=false;((ComboBox)window.FindName("Language")).IsEnabled=true;page.IsEnabled=true;back.IsEnabled=true;next.IsHitTestVisible=true;next.Focusable=true;progress.Visibility=Visibility.Collapsed;}
    }
    void Start(){
        if(window.WindowState==WindowState.Normal)window.Height=SetupLanguage.Index==0?608:648;
        Page(Package.Portable?"Portable  /  "+Bundle.Version:"Setup  /  "+Bundle.Version,"How do you want to listen?",
            "Both apps come together. Choose the one you want to set up first.",
            "",null,null);
        Option("\uE7F6","Native playback","Keep Windows Bluetooth. Listen with the app closed. Requires Test Mode.",()=>Scan(0));
        Option("\uE88E","USB playback","Use a supported adapter exclusively for audio. No Test Mode needed.",()=>Scan(1));
        Option("\uE73E","Check Windows","See Test Mode, Secure Boot and the two certificate stores.",()=>Scan(3));
        Option("\uE90F","Repair or remove","Check the audio output, restore missing certificates or uninstall playback.",()=>Scan(2));
        if(SetupLanguage.Index!=0)page.Children.Add(Label("Some instructions and security prompts are in English.",12));
    }
    void Scan(int mode){
        if(window.WindowState==WindowState.Normal)window.Height=648;
        Work("Checking Windows and Bluetooth…",async()=>{state=await Task.Run(()=>Checks.Read(mode==1));if(mode==0)Native();else if(mode==1)Usb();else if(mode==3)Requirements();else Manage();});
    }
    void Requirements(){
        Page("Windows","Check Windows","These checks are read-only. Only native playback needs Test Mode and the bundled test certificate.","Check again",()=>Scan(3),Start);
        Row("Windows 11 x64",state.Platform?"Compatible":"Requires Windows 11 x64",state.Platform);
        Row("Test Mode",state.Test?"Active":"Off",state.Test);
        Row("Secure Boot",!state.SecureKnown?"Unknown":state.Secure?"On":"Off",state.SecureKnown&&!state.Secure);
        Row("Trusted Root",state.Root?"Verified":"Missing or expired",state.Root);
        Row("Trusted Publishers",state.Publisher?"Verified":"Missing or expired",state.Publisher);
        page.Children.Add(Label("Driver certificate  ·  "+Bundle.Certificate,12));
        if(pendingTest.HasValue)message.Text="Restart Windows to apply your Test Mode change.";
        else if(state.CanEnableTest)Option("\uE72E","Enable Test Mode","Review the command and restart instructions.",()=>Boot(true));
        else if(state.CanDisableTest)Option("\uE72E","Turn off Test Mode","Review this change if you no longer use test drivers.",()=>Boot(false));
        else if(!state.Test)Option("\uE946","Why is Test Mode unavailable?","Check Windows requirements before continuing.",()=>Boot(true));
        if(state.CanRepairTrust)Option("\uE73E","Install missing certificate","Review the certificate before adding it to this PC.",()=>Consent(true));
        else if(state.Root && state.Publisher)Option("\uE73E","View certificate","Inspect the exact certificate used by both drivers.",()=>{
            using(var store=new System.Security.Cryptography.X509Certificates.X509Store(System.Security.Cryptography.X509Certificates.StoreName.Root,System.Security.Cryptography.X509Certificates.StoreLocation.LocalMachine)){
                store.Open(System.Security.Cryptography.X509Certificates.OpenFlags.ReadOnly);
                var certs=store.Certificates.Find(System.Security.Cryptography.X509Certificates.X509FindType.FindByThumbprint,Bundle.Certificate,false);
                if(certs.Count>0)System.Security.Cryptography.X509Certificates.X509Certificate2UI.DisplayCertificate(certs[0]);
                else Scan(3);
            }
        });
        if(state.Test && state.SecureKnown && !state.Secure)Option("\uE7F6","Native playback","Choose headphones or open your installed app.",()=>Scan(0));
    }
    void Boot(bool enable){
        bool allowed=enable?state.CanEnableTest:state.CanDisableTest;
        string command=enable?"/set {current} testsigning on":"/set {current} testsigning off";
        Page("Windows  /  Test Mode",enable?"Enable Test Mode?":"Turn off Test Mode?",
            enable?"Test Mode allows test-signed drivers across this PC. It weakens Windows driver protection until you turn it off and restart.":"Other test-signed drivers may stop working after the next restart.",
            allowed?"Run as administrator":"Check again",()=>{if(allowed)ChangeBoot(enable,command);else Scan(3);},Requirements);
        if(!allowed){
            page.Children.Add(Label(state.Secure?"Secure Boot is on. Setup cannot change firmware settings. You can use USB playback without changing Secure Boot.":"Setup could not confirm the required Windows settings. No boot changes are available."));
            Option("\uE88E","Check USB playback","Keep your current boot settings.",()=>Scan(1));
        }else{
            Row("Windows command","bcdedit.exe "+command,true);
            page.Children.Add(Label("Save your BitLocker recovery key if you use device encryption. Approve the Windows prompt only if you understand this change. Setup will not restart your PC."));
            var confirm=new CheckBox{Content="I understand this affects the entire PC.",Margin=new Thickness(0,16,0,12)};
            next.IsEnabled=false;confirm.Checked+=(s,e)=>next.IsEnabled=true;confirm.Unchecked+=(s,e)=>next.IsEnabled=false;page.Children.Add(confirm);
        }
        Option("\uE8A7","Microsoft’s Test Mode guide","Read about Secure Boot, BitLocker and restart requirements.",()=>Open("https://learn.microsoft.com/windows-hardware/drivers/install/the-testsigning-boot-configuration-option"));
    }
    void ChangeBoot(bool enable,string command){
        Work("Waiting for Windows approval…",async()=>{
            var live=await Task.Run(()=>Checks.Read(false));
            if(!(enable?live.CanEnableTest:live.CanDisableTest))throw new IOException("Windows settings changed. Check Windows again.");
            var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"bcdedit.exe"),command){Verb="runas",UseShellExecute=true};
            using(var child=Process.Start(info)){
                await Task.Run(()=>child.WaitForExit());
                if(child.ExitCode!=0)throw new IOException("Windows declined the change. Check Secure Boot and device encryption. Windows code "+child.ExitCode+".");
            }
            pendingTest=enable;
            Page("Windows","Restart when you’re ready","Save your work and restart Windows. Reopen setup and choose Check Windows to confirm the new Test Mode setting.","Close",()=>window.Close(),Start);
        });
    }
    void Native(){
        bool ready=state.Healthy;
        bool waiting=ready&&!state.HeadsetPresent;
        Page(ready?"Native playback":"Native  /  1 of 2",waiting?"Reconnect your headphones":ready?"Native playback is running":"Check your PC",
            waiting?"The service is running. Windows cannot see the saved headphones right now. Check Bluetooth before reinstalling.":
            ready?"Select Headphones (ecifircas Audio) in Windows Sound to listen.":
            state.Present?"Part of native playback is already installed. Check repair options before reinstalling.":
            "Pair your headphones in Windows first. Setup only changes the selected audio profile.",
            ready?"Open playback":state.Present?"Repair options":state.CanInstall?"Review setup":"Check again",
            ()=>{if(ready)Launch(false);else if(state.Present)Manage();else if(state.CanInstall)Consent(false);else Scan(0);},Start);
        Row("Windows 11 x64",state.Platform?"Compatible":"Requires Windows 11 x64",state.Platform);
        Row("Test Mode",state.Test?"Active":"Off",state.Test);
        Row("Secure Boot",!state.SecureKnown?"Unknown":state.Secure?"On":"Off",state.SecureKnown&&!state.Secure);
        Row("Trusted Root",state.Root?"Verified":"Missing or expired",state.Root);
        Row("Trusted Publishers",state.Publisher?"Verified":"Missing or expired",state.Publisher);
        if(!state.Test || !state.SecureKnown || state.Secure || !state.Platform || pendingTest.HasValue){
            next.Content=SetupLanguage.Translate("Check Windows");primary=()=>Scan(3);
            if(state.CanEnableTest && !pendingTest.HasValue)Option("\uE72E","Enable Test Mode","Review the command before Windows asks for approval.",()=>Boot(true));
            Option("\uE88E","Check USB instead","USB playback leaves your boot settings alone.",()=>Scan(1));
            return;
        }
        if(state.Present){
            Health();
            if(waiting)Option("\uE702","Windows Bluetooth","Reconnect the headphones, then check again.",()=>Open("ms-settings:bluetooth"));
            else if(ready)Option("\uE767","Windows Sound","Choose your audio output.",()=>Open("ms-settings:sound"));
            if(waiting)Option("\uE72C","Check again","Refresh the headphone status.",()=>Scan(0));
            return;
        }
        if(state.CanRepairTrust)Option("\uE73E","Install certificate separately","Optional. Install playback also adds any missing trust.",()=>Consent(true));
        if(state.Headsets.Length==0){Option("\uE702","Pair headphones","Open Bluetooth settings, then return and check again.",()=>Open("ms-settings:bluetooth"));return;}
        var title=Label("Headphones",13,"#232832",true);title.Margin=new Thickness(0,12,0,6);page.Children.Add(title);
        var pick=new ComboBox{ItemsSource=state.Headsets,DisplayMemberPath="Name",Padding=new Thickness(10,8,10,8)};
        pick.SelectionChanged+=(s,e)=>{var h=pick.SelectedItem as EcifircasDeviceSetup.Headset;selected=h==null?null:h.Instance;next.IsEnabled=state.CanInstall&&selected!=null;message.Text=selected==null?"Choose the headphones to set up.":"";};
        pick.SelectedItem=state.Headsets.FirstOrDefault(h=>h.Instance==selected)??(state.Headsets.Length==1?state.Headsets[0]:null);
        next.IsEnabled=state.Headsets.Length==1||pick.SelectedItem!=null;
        if(pick.SelectedItem==null)message.Text="Choose the headphones to set up.";
        page.Children.Add(pick);
    }
    void Health(){
        Row("Headphone profile",state.Device??"Missing",state.HeadsetPresent);
        Row("Playback service",state.Running?"Running":state.Service?"Stopped":"Missing",state.Running);
        Row("Audio output",state.Output?"Available":state.Render?"Driver present, output missing":"Missing",state.Output);
    }
    void Usb(){
        radio=state.Radios.FirstOrDefault(r=>r.Enabled);
        bool found=radio!=null && state.Platform;
        Page("USB  /  1 of 2",found?"Choose USB playback":"Check your adapter",
            "Windows Bluetooth will pause on this adapter during playback. Keep a wired mouse or keyboard handy if you rely on Bluetooth.",
            found?"Continue":"Check again",()=>{if(found)UsbSteps();else Scan(1);},Start);
        Row("Windows 11 x64",state.Platform?"Compatible":"Requires Windows 11 x64",state.Platform);
        if(state.Radios.Count==0)Row("Bluetooth adapter","No USB radio detected",false);
        foreach(var r in state.Radios.Where(r=>!r.Enabled))Row(r.ToString(),r.Reason,false);
        Row("Native test certificates","Not required",true);
        if(found){
            foreach(var item in state.Radios.Where(r=>r.Enabled)){
                var details=new StackPanel{Margin=new Thickness(10,0,0,0)};
                details.Children.Add(Label(item.ToString(),15,"#172238",true));
                details.Children.Add(Label(item.Reason,13));
                var pick=new RadioButton{Content=details,GroupName="Adapter",IsChecked=item==radio,
                    VerticalContentAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Stretch};
                var tile=new Border{CornerRadius=new CornerRadius(12),Padding=new Thickness(16),Child=pick,
                    BorderThickness=new Thickness(1),Margin=new Thickness(0,7,0,9)};
                Action paint=()=>{
                    tile.Background=pick.IsChecked==true?Color("#EEF4FF"):Brushes.White;
                    tile.BorderBrush=pick.IsChecked==true?Color("#759AE8"):Color("#DDE2EB");
                };
                pick.Checked+=(s,e)=>{radio=item;paint();};
                pick.Unchecked+=(s,e)=>paint();
                paint();page.Children.Add(tile);
            }
            page.Children.Add(Label("A separate dongle keeps your other Bluetooth devices connected. Check the adapter name in Connection before starting playback.",13));
        }
        else Option("\uE7F5","Check native playback","Leave the Bluetooth adapter under Windows control.",()=>Scan(0));
        if(found)page.Children.Add(new Border{Height=14});if(found)Option("\uE72C","Refresh adapters","Check again after plugging in another adapter.",()=>Scan(1));
        if(Checks.UsbState!=null)Option("\uE72C","Open USB recovery",Checks.UsbState,()=>Launch(true));
    }
    void UsbSteps(){
        bool switchMode=state.NeedsHandoff && Checks.UsbState==null;
        Page("USB  /  2 of 2","Connect your headphones",switchMode?
            "This pauses native playback and restores the Windows headphone driver. Approve the Windows prompt to switch. You can resume native playback from Repair or remove.":
            "Keep the adapter plugged in. Windows asks for administrator approval when you start playback.",switchMode?"Switch to USB":"Open USB playback",()=>Launch(true,switchMode),Usb);
        if(switchMode && !state.HeadsetPresent){
            message.Text="Reconnect your native headphones before switching modes.";
            next.Content="Check again";primary=()=>Scan(1);
        }
        Row("1   Confirm in Connection",radio.ToString(),true);
        Row("2   Saved headphones","Choose Connect and play",true);
        Row("3   First connection","Use Pair and play in pairing mode",true);
        page.Children.Add(Label("When you finish, select Restore Windows Bluetooth before unplugging the adapter. Pairing in USB mode can replace a Windows pairing."));
    }
    void Consent(bool repair){
        string device=repair?state.Device:state.Headsets.First(h=>h.Instance==selected).Name;
        Page("Native  /  2 of 2",repair?"Repair certificate trust":"Set up "+device,
            repair?"Only missing copies of this build’s certificate will be added. Other certificates stay in place.":
            "Setup adds the audio output and background service, then binds the selected headphones. Sound may pause. Windows may ask for a restart.",
            repair?"Install certificate":"Install playback",()=>Run(repair?"RepairTrust":"install"),()=>Scan(repair?3:0));
        Row("Trusted Root",state.Root?"Already present":"Add certificate",state.Root);
        Row("Trusted Publishers",state.Publisher?"Already present":"Add certificate",state.Publisher);
        page.Children.Add(Label("These are experimental drivers. Trust applies to the whole PC. Only continue if you trust the source of this build.",13));
        page.Children.Add(Label("Certificate thumbprint\n"+Bundle.Certificate,12));
        var accept=new CheckBox{Content=Label(repair?"I trust this certificate on this PC.":"I accept the test certificate and experimental drivers.",14,"#171A20",true),Margin=new Thickness(0,18,0,4),VerticalContentAlignment=VerticalAlignment.Center};
        next.IsEnabled=false;accept.Checked+=(s,e)=>next.IsEnabled=true;accept.Unchecked+=(s,e)=>next.IsEnabled=false;page.Children.Add(accept);
    }
    void Manage(){
        Page("Maintenance","Repair or remove","Keep the adapter plugged in and your headphones nearby.","Check again",()=>Scan(2),Start);
        Health();
        Row("Trusted Root",state.Root?"Verified":"Missing or expired",state.Root);
        Row("Trusted Publishers",state.Publisher?"Verified":"Missing or expired",state.Publisher);
        if(state.CanRepairTrust)Option("\uE72E","Repair certificates","Restore missing trust for this build only.",()=>Consent(true));
        if(!state.Present){
            Option("\uE7F5","Install native playback","Choose the headphones to set up.",()=>Scan(0));
            if(state.Root||state.Publisher)Option("\uE73E","Finish cleanup","After restarting, remove only certificate entries added by setup.",()=>Run("FinishCleanup"));
        }
        else{
            if(state.Service && !state.Running)Option("\uE768","Resume native playback","Restore the native profile after USB mode and start the service.",()=>Run("ResumeNative"));
            if(state.Output)Option("\uE767","Open Windows Sound","Select Headphones (ecifircas Audio).",()=>Open("ms-settings:sound"));
            Option("\uE74D","Remove native playback","Restore the Windows headphone driver. To reinstall, restart and choose Native playback.",()=>Removal());
        }
        if(Checks.UsbState!=null)Option("\uE88E","Restore USB adapter",Checks.UsbState,()=>Launch(true));
        if(Directory.Exists(UsbFiles.Folder))Option("\uE88E","Remove USB playback files","Remove this version’s shared runtime after restoring Windows Bluetooth.",()=>{
            Page("Maintenance","Remove USB playback files?","This affects everyone who uses this version on this PC. Close the USB app first. Your saved settings and pairing records will stay here.","Remove USB files",()=>Run("RemoveUsb"),Manage);
            if(Checks.UsbState!=null){message.Text=Checks.UsbState;next.IsEnabled=false;}
        });
        if(!Package.Portable && Package.Registered)Option("\uE74D","Uninstall desktop apps","Remove this build and its Start menu shortcut. Keep preferences and recovery data.",RemoveDesktop);
    }
    void Removal(){
        Page("Maintenance","Remove native playback?","Audio will stop. Windows will use its own headphone driver again. Restart Windows afterward. Keep the adapter connected.","Remove playback",()=>Run("remove"),Manage);
        Health();
        page.Children.Add(Label("If Windows still has a driver loaded, its certificate must stay until after restart. Then choose Finish cleanup in Repair or remove."));
    }
    void RemoveDesktop(){
        Page("Maintenance","Uninstall desktop apps?","Exit both apps from the tray first. This removes the desktop files for this build. It keeps shared USB runtimes, recovery data and preferences.","Uninstall",()=>Work("Removing desktop apps…",async()=>{
            var live=await Task.Run(()=>Checks.Read(false));
            if(live.Present||Checks.UsbState!=null)throw new IOException(Checks.UsbState??"Remove native playback first.");
            Package.Uninstall();busy=false;window.Close();
        }),Manage);
        if(state.Present||Checks.UsbState!=null){next.IsEnabled=false;message.Text=Checks.UsbState??"Remove native playback first.";}
    }
    void Run(string action){
        Work("Waiting for Windows setup…",async()=>{
            if(action=="install")await Task.Run(()=>Package.Prepare());
            string args="--action "+action+(action=="install"?" "+Convert.ToBase64String(Encoding.UTF8.GetBytes(selected)):"");
            using(var process=Process.Start(new ProcessStartInfo(Package.Self,args){UseShellExecute=true,Verb="runas"})){
                await Task.Run(()=>process.WaitForExit());
                state=await Task.Run(()=>Checks.Read(false));
                if(process.ExitCode!=0){Manage();message.Text="Setup did not finish. Check the message from Windows and try again.";return;}
            }
            if(action=="RepairTrust"){Requirements();message.Text=state.Root&&state.Publisher?"Certificate verified in both Windows stores.":"Windows could not verify both stores. Check your clock and installer version.";return;}
            if(action=="RemoveUsb"){Manage();message.Text="USB playback files removed.";return;}
            if(action=="FinishCleanup"){Manage();message.Text="Certificate cleanup finished.";return;}
            if(action=="remove"){
                Page("Maintenance","Restart Windows","After restarting, run Finish cleanup to remove any remaining test certificates added by setup.","Done",()=>window.Close(),Start);return;
            }
            if(!state.Healthy){Manage();message.Text="Windows has not confirmed playback yet. Check the results above.";return;}
            Page("Native  /  Ready","Choose your audio output","In Windows Sound, select Headphones (ecifircas Audio). Play music to check the connection.","Open playback",()=>Launch(false),Start);
            Option("\uE767","Windows Sound","Select the ecifircas output.",()=>Open("ms-settings:sound"));
            Health();
        });
    }
    static void Open(string path){Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
    static async Task SwitchNative(string action){
        using(var process=Process.Start(new ProcessStartInfo(Package.Self,"--action "+action){UseShellExecute=true,Verb="runas"})){
            await Task.Run(()=>process.WaitForExit());
            switch(process.ExitCode){
                case 0:return;
                case 33:throw new IOException("Restart Windows to finish switching playback modes.");
                case 36:throw new IOException("Restore Windows Bluetooth and reconnect your headphones first.");
                default:throw new IOException("The switch did not finish. Open Repair or remove to check native playback.");
            }
        }
    }
    void Launch(bool usb,bool switchMode=false){
        Work("Verifying playback files…",async()=>{
            await Task.Run(()=>Package.Prepare());
            if(switchMode){
                message.Text="Waiting for Windows to release the headphones…";
                await SwitchNative("SuspendNative");
            }
            Exception launchError=null;
            try{
                var path=Path.Combine(Package.Folder,usb?Package.Usb:Package.Native);
                if(usb && radio!=null && Checks.UsbState==null){
                    var info=new ProcessStartInfo(path){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)};
                    info.EnvironmentVariables["ECIFIRCAS_SETUP_RADIO"]=radio.Id;
                    Process.Start(info);
                }else Open(path);
            }
            catch(Exception error){if(!switchMode)throw;launchError=error;}
            if(launchError!=null){
                await SwitchNative("ResumeNative");
                throw new IOException("USB playback could not open. Native playback was restored.",launchError);
            }
            busy=false;window.Close();
        });
    }
    [STAThread] static int Main(string[] args){
        try{
            if(args.Length>=2 && args[0]=="--action"){
                if(!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))return 5;
                if(args.Length==2 && args[1]=="RemoveUsb"){UsbFiles.Remove();return 0;}
                if(args.Length==3 && args[1]=="install" && System.Text.RegularExpressions.Regex.IsMatch(args[2],@"\A[A-Za-z0-9+/=]{1,4096}\z"))return SetupRunner.Run("install",args[2],true);
                if(args.Length==2 && new[]{"remove","RepairTrust","FinishCleanup","ResumeNative","SuspendNative"}.Contains(args[1]))return SetupRunner.Run(args[1],"",true);
                return 2;
            }
            if(args.Length==2 && args[0]=="--finish-remove"){
                int pid=Int32.Parse(args[1]);
                try{using(var parent=Process.GetProcessById(pid))if(!parent.WaitForExit(10000))return 3;}catch(ArgumentException){}
                Package.Uninstall();MessageBox.Show("Desktop apps removed.","ecifircas");return 0;
            }
            if(args.Length>0 && (args.Length!=1 || args[0]!="--manage"))return 2;
            var app=new Application();var gui=new Guide();gui.Start();
            if(args.Length==1 && args[0]=="--manage")gui.Scan(2);
            return app.Run(gui.window);
        }catch(Exception ex){MessageBox.Show(ex.Message,"ecifircas");return 1;}
    }
}

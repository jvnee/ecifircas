using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

internal sealed class TelephonyGuardPanel {
    internal readonly Border View;
    readonly Func<string> identity;readonly Func<bool> usbActive;
    readonly TextBlock state;
    readonly Button protect,restore,refresh;
    bool busy;
    internal TelephonyGuardPanel(Func<string> identity,Func<bool> usbActive){
        this.identity=identity;this.usbActive=usbActive;
        var body=new StackPanel();body.Children.Add(new TextBlock{Text="HFP Guard",FontSize=15,FontWeight=FontWeights.SemiBold});
        body.Children.Add(new TextBlock{Text="Keep stereo audio during games and calls",FontSize=12,Foreground=DesktopTheme.B("Muted"),Margin=new Thickness(0,6,0,0)});
        body.Children.Add(new TextBlock{Text="Prevent games and voice chat from switching these headphones to telephone-quality audio. Their microphone will be unavailable while protection is on. Choose your PC or USB microphone in your chat app.",TextWrapping=TextWrapping.Wrap,FontSize=12,LineHeight=19,Foreground=DesktopTheme.B("Muted"),Margin=new Thickness(0,9,0,0)});
        state=new TextBlock{Text="Check the selected headphone's call-audio profiles.",TextWrapping=TextWrapping.Wrap,FontSize=12,LineHeight=19,Foreground=DesktopTheme.B("Muted"),Margin=new Thickness(0,12,0,0)};body.Children.Add(state);
        var row=new WrapPanel{Margin=new Thickness(0,14,0,0)};
        protect=new Button{Content="Protect stereo",Margin=new Thickness(0,0,8,8),IsEnabled=false};
        restore=new Button{Content="Restore call audio",Margin=new Thickness(0,0,8,8),IsEnabled=false};
        refresh=new Button{Content="Check",Margin=new Thickness(0,0,0,8)};
        row.Children.Add(protect);row.Children.Add(restore);row.Children.Add(refresh);body.Children.Add(row);
        protect.Click+=async(s,e)=>await Change(true);restore.Click+=async(s,e)=>await Change(false);refresh.Click+=async(s,e)=>await Refresh();
        View=new Border{Background=DesktopTheme.B("Surface"),BorderBrush=DesktopTheme.B("Selected"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(15),Padding=new Thickness(20),Margin=new Thickness(0,18,0,0),Child=body};
        View.IsVisibleChanged+=async(s,e)=>{if(View.IsVisible)await Refresh();};
    }
    async Task Refresh(){
        if(busy)return;protect.IsEnabled=restore.IsEnabled=false;
        if(DesktopShell.Demo){state.Text="Stereo protection is available for headphones paired in Windows.";return;}
        if(usbActive()){state.Text="USB playback already keeps Windows hands-free audio off this adapter. Restore Windows Bluetooth before changing call profiles.";return;}
        string peer=identity();if(string.IsNullOrEmpty(peer)){state.Text="Select a headphone paired in Windows first.";return;}
        busy=true;refresh.IsEnabled=false;
        try{var status=await Task.Run(()=>TelephonyGuard.Read(peer));if(peer!=identity() || usbActive()){state.Text="The selected headphone changed. Check again.";return;}state.Text=status.Message;protect.IsEnabled=status.CanEnable;restore.IsEnabled=status.CanRestore;}
        catch(Exception error){if(!Expected(error))throw;state.Text=error.Message;}
        finally{busy=false;refresh.IsEnabled=true;}
    }
    async Task Change(bool enable){
        if(busy || usbActive() || DesktopShell.Demo)return;
        string peer=identity();string address;
        try{address=TelephonyGuard.Address(peer);}catch(ArgumentException error){state.Text=error.Message;return;}
        busy=true;bool applied=false;protect.IsEnabled=restore.IsEnabled=refresh.IsEnabled=false;state.Text=enable?"Asking Windows to keep stereo audio…":"Restoring this headphone's call audio…";
        try{
            int code=await Task.Run(()=>{
                var start=new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"--telephony-guard "+(enable?"protect ":"restore ")+address){UseShellExecute=true,Verb="runas"};
                using(var process=Process.Start(start)){process.WaitForExit();return process.ExitCode;}
            });
            if(code!=0)state.Text="Windows did not complete the change. Check the headphone's profiles and use Restore call audio if needed.";
            else {applied=true;state.Text=enable?"Stereo protection applied. Use a separate microphone. Reconnect if a call was already active.":"The call profiles changed by ecifircas are restored. Reconnect if Windows has not refreshed the microphone.";}
        }catch(Exception error){if(!Expected(error))throw;state.Text=error is Win32Exception && ((Win32Exception)error).NativeErrorCode==1223?"The Windows prompt was cancelled. No change was requested.":error.Message;}
        finally{busy=false;refresh.IsEnabled=true;}
        if(applied && peer==identity())await Refresh();
    }
    static bool Expected(Exception error){return error is Win32Exception || error is InvalidOperationException || error is ArgumentException || error is System.IO.IOException || error is UnauthorizedAccessException || error is System.Security.SecurityException;}
    internal static int Run(string[] args){
        if(args.Length!=3 || args[0]!="--telephony-guard" || (args[1]!="protect" && args[1]!="restore") || !System.Text.RegularExpressions.Regex.IsMatch(args[2],@"\A[0-9A-Fa-f]{12}\z"))return 2;
        if(!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))return 5;
        try{TelephonyGuard.Apply(args[2],args[1]=="protect");return 0;}
        catch(Exception error){if(!Expected(error))throw;MessageBox.Show(error.Message,"ecifircas · Stereo protection",MessageBoxButton.OK,MessageBoxImage.Information);return 1;}
    }
}

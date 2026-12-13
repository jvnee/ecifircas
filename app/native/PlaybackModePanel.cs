using System;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

internal sealed class PlaybackModePanel {
    internal readonly Border View;
    internal PlaybackModePanel(bool usb,Func<bool,Task> change){
        var body=new StackPanel();body.Children.Add(new TextBlock{Text="Playback mode",FontSize=15,FontWeight=FontWeights.SemiBold});
        var row=new Grid{Margin=new Thickness(0,14,0,12)};row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition());
        var status=new TextBlock{Text=usb?"USB controls the selected adapter. Native keeps Windows Bluetooth available.":"Native keeps Windows Bluetooth available. USB takes control of one supported adapter.",TextWrapping=TextWrapping.Wrap,Foreground=DesktopTheme.B("Muted"),LineHeight=19};
        foreach(bool target in new[]{false,true}){
            bool useUsb=target;var button=new Button{Content=target?"Use USB":"Use native",Margin=new Thickness(target?4:0,0,target?0:4,0)};Grid.SetColumn(button,target?1:0);row.Children.Add(button);
            button.Click+=async(s,e)=>{row.IsEnabled=false;status.Text="Preparing playback mode…";try{await change(useUsb);status.Text=useUsb?"USB app opened. Choose your adapter and headphones, then connect.":"Native app opened. Complete setup if this is your first time.";}catch(Exception error){if(!(error is IOException || error is UnauthorizedAccessException || error is InvalidOperationException || error is System.ComponentModel.Win32Exception))throw;status.Text=error is System.ComponentModel.Win32Exception && ((System.ComponentModel.Win32Exception)error).NativeErrorCode==1223?"The switch was cancelled. No new playback session was started.":error.Message;}finally{row.IsEnabled=true;}};
        }
        body.Children.Add(row);body.Children.Add(status);View=new Border{Background=DesktopTheme.B("Surface"),CornerRadius=new CornerRadius(15),Padding=new Thickness(20),Margin=new Thickness(0,0,0,18),Child=body};
    }
}

internal static class PlaybackModeApps {
    static Task<int> pendingOperation;
    internal static bool NativeInstalled(){try{using(var search=new ManagementObjectSearcher("SELECT Name FROM Win32_Service WHERE Name='EcifircasNativeLab'"))using(var rows=search.Get())return rows.Count!=0;}catch(ManagementException){throw new IOException("Windows could not read the native playback service status. Check Windows Management Instrumentation before switching modes.");}}
    internal static bool IsRole(string path,bool usb){
        try{var file=new FileInfo(path);if(!file.Exists || file.Length>128*1024*1024 || file.FullName.StartsWith(@"\\",StringComparison.Ordinal))return false;var assembly=Assembly.ReflectionOnlyLoad(File.ReadAllBytes(file.FullName));var resources=assembly.GetManifestResourceNames();return Array.IndexOf(resources,usb?"Main.xaml":"Setup.xaml")>=0 && Array.IndexOf(resources,usb?"runtime-hashes.txt":"payload.zip")>=0 && (usb || Array.IndexOf(resources,"mode.zip")>=0);}
        catch(Exception error){if(error is IOException || error is UnauthorizedAccessException || error is BadImageFormatException || error is System.Security.SecurityException || error is ArgumentException)return false;throw;}
    }
    internal static string Resolve(bool usb){
        string folder=Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        string file=usb?"ecifircas.exe":"ecifircas-native.exe";
        foreach(string candidate in new[]{Path.Combine(folder,usb?"usb":"native",file),Path.Combine(folder,"..",usb?"usb":"native",file),Path.Combine(folder,file)})if(IsRole(candidate,usb))return Path.GetFullPath(candidate);
        throw new IOException("The other playback app is missing or incomplete. Extract the full ecifircas desktop bundle and keep its native and usb folders together.");
    }
    internal static async Task NativeOperation(string path,bool suspend){
        if(pendingOperation!=null && !pendingOperation.IsCompleted)throw new InvalidOperationException("Windows is still finishing the previous mode switch. Check for its administrator prompt before retrying.");
        pendingOperation=Task.Run(()=>{using(var process=Process.Start(new ProcessStartInfo(path,suspend?"--suspend-native":"--resume-native"){UseShellExecute=true,Verb="runas"})){process.WaitForExit();return process.ExitCode;}});
        var operation=pendingOperation;
        {
            int code=await Task.WhenAny(operation,Task.Delay(90000))==operation?await operation:35;
            if(code!=0)throw new IOException(code==32?"Native playback is not installed. Open native setup first.":code==33?"Windows requires a restart before this mode switch can finish. The recovery record has been kept.":code==35?"Windows has not completed the mode switch. Check for a pending administrator prompt. Do not start another switch until setup finishes.":code==36?"Windows cannot find the configured headphone profile. Restore Windows Bluetooth, leave the adapter connected, and reconnect the headphones before retrying.":"The mode switch failed. Keep the adapter connected and retry. If Windows Bluetooth needs recovery, restore it before switching again.");
        }
    }
    internal static void Open(string path){Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
}

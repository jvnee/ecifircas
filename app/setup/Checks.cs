using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;

internal sealed class Checks {
    internal bool Test, Secure, SecureKnown, Platform, Root, Publisher, Service, Running, Render, Bound, Output;
    internal string Device;
    internal readonly List<RadioInfo> Radios=new List<RadioInfo>();
    internal sealed class RadioInfo {
        internal string Id,Name,Hardware,Reason;
        internal bool Enabled;
        public override string ToString(){return Name+"  ·  "+Hardware;}
    }
    internal bool HeadsetPresent;
    internal bool NeedsHandoff {get{return Service && (Running || Bound);}}
    internal EcifircasDeviceSetup.Headset[] Headsets;
    internal bool Present { get {return Service || Render || Bound;} }
    internal bool Healthy {get{return Platform && SecureKnown && !Secure && Service && Running && Bound && Render && Output && Test && Root && Publisher;}}
    internal bool CanInstall {get{return Platform && Test && SecureKnown && !Secure && Headsets.Length>0 && !Present;}}
    internal bool CanRepairTrust {get{return Platform && Test && SecureKnown && !Secure && (!Root||!Publisher);}}
    internal bool CanEnableTest {get{return Platform && SecureKnown && !Secure && !Test;}}
    internal bool CanDisableTest {get{return Platform && Test && !Present;}}
    internal static string UsbState {
        get {
            var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Ecifircas","state",WindowsIdentity.GetCurrent().User.Value);
            if(File.Exists(Path.Combine(path,"adapter.json")))return "Restore Windows Bluetooth in USB playback first.";
            if(File.Exists(Path.Combine(path,"startup.txt")))return "Turn off background USB playback at sign-in first.";
            return null;
        }
    }
    static bool Trusted(StoreName name){
        using(var store=new X509Store(name,StoreLocation.LocalMachine)){
            store.Open(OpenFlags.ReadOnly|OpenFlags.OpenExistingOnly);
            foreach(var cert in store.Certificates.Find(X509FindType.FindByThumbprint,Bundle.Certificate,false))
                if(cert.NotBefore<=DateTime.Now && cert.NotAfter>=DateTime.Now)return true;
            return false;
        }
    }
    internal static Checks Read(bool usb){
        var c=new Checks();
        int build;
        c.Platform=Int32.TryParse(Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion","CurrentBuildNumber","")),out build)
            && build>=22000 && String.Equals(Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Environment","PROCESSOR_ARCHITECTURE","")),"AMD64",StringComparison.OrdinalIgnoreCase);
        c.Headsets=EcifircasDeviceSetup.Headsets();
        c.Test=EcifircasDeviceSetup.TestSigningEnabled();
        object secure=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\SecureBoot\State","UEFISecureBootEnabled",null);
        c.SecureKnown=secure!=null;
        c.Secure=secure!=null && Convert.ToInt32(secure)!=0;
        c.Root=Trusted(StoreName.Root);c.Publisher=Trusted(StoreName.TrustedPublisher);
        using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\EcifircasNativeLab"))c.Service=key!=null;
        if(c.Service)using(var sc=new ServiceController("EcifircasNativeLab"))c.Running=sc.Status==ServiceControllerStatus.Running;
        c.Render=EcifircasDeviceSetup.HasRenderOutput();
        var bound=EcifircasDeviceSetup.BoundHeadset();
        c.Bound=bound!=null;
        if(c.Bound){
            c.HeadsetPresent=c.Headsets.Any(h=>String.Equals(h.Instance,bound.Instance,StringComparison.OrdinalIgnoreCase));
            c.Device=c.HeadsetPresent?bound.Name:"Saved, currently unavailable";
        }
        if(c.Render)using(var search=new ManagementObjectSearcher("SELECT Name FROM Win32_PnPEntity WHERE PNPClass='AudioEndpoint' AND ConfigManagerErrorCode=0"))
        using(var rows=search.Get())foreach(ManagementObject row in rows)
            if(Convert.ToString(row["Name"]).EndsWith("(ecifircas Audio)",StringComparison.OrdinalIgnoreCase))c.Output=true;
        if(usb){
            var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using(var reader=new StreamReader(Package.Resource("controllers.csv"))){
                reader.ReadLine();
                while(!reader.EndOfStream){var fields=reader.ReadLine().Split(',');ids.Add("USB\\VID_"+fields[0]+"&PID_"+fields[1]);}
            }
            using(var search=new ManagementObjectSearcher("SELECT Name,DeviceID,Service,PNPClass,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE Present=TRUE AND (PNPClass='Bluetooth' OR Service='WinUSB')"))
            using(var rows=search.Get())foreach(ManagementObject row in rows){
                var radio=Identify(ids,Convert.ToString(row["DeviceID"]),Convert.ToString(row["Name"]),Convert.ToString(row["Service"]),Convert.ToString(row["PNPClass"]),Convert.ToInt32(row["ConfigManagerErrorCode"]));
                if(radio!=null)c.Radios.Add(radio);
            }
        }
        return c;
    }
    internal static RadioInfo Identify(HashSet<string> ids,string id,string name,string service,string category,int problem){
        var match=System.Text.RegularExpressions.Regex.Match(id,@"\AUSB\\VID_([0-9a-fA-F]{4})&PID_([0-9a-fA-F]{4})([^\\]*)\\([A-Za-z0-9&_.-]+)\z",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if(!match.Success)return null;
        bool known=ids.Contains(id.Substring(0,id.LastIndexOf('\\')));
        if(!known && !String.Equals(category,"Bluetooth",StringComparison.OrdinalIgnoreCase))return null;
        var r=new RadioInfo{Id=id,Name=name,Hardware=(match.Groups[1].Value+":"+match.Groups[2].Value).ToUpperInvariant()};
        if(problem!=0)r.Reason="Windows device error "+problem;
        else if(r.Hardware=="1286:204C")r.Reason="Marvell Wi-Fi and Bluetooth. Use native playback to keep Wi-Fi connected.";
        else if(match.Groups[3].Value.Length!=0)r.Reason="Shared USB interface. Use native playback.";
        else if(!known && match.Groups[1].Value.Equals("0e8d",StringComparison.OrdinalIgnoreCase))r.Reason="MediaTek radio requires its Windows driver. Use native playback.";
        else if(!known)r.Reason="Not on the USB compatibility list";
        else if(String.Equals(service,"WinUSB",StringComparison.OrdinalIgnoreCase))r.Reason="Already using WinUSB. Check adapter recovery.";
        else if(!String.Equals(service,"BTHUSB",StringComparison.OrdinalIgnoreCase))r.Reason="Requires the Windows USB Bluetooth driver";
        else{r.Enabled=true;r.Reason=r.Hardware=="33FA:0010"?"Tested with WH-1000XM5":"Listed, experimental";}
        return r;
    }
}

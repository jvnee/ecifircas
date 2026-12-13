using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

// Changes only the selected peer's call profiles. A2DP and the radio stay enabled.
// Journal before changing Windows so an interrupted operation can be restored.
internal static class TelephonyGuard {
    internal static readonly Guid[] CallProfiles = {
        new Guid("0000111e-0000-1000-8000-00805f9b34fb"),
        new Guid("00001108-0000-1000-8000-00805f9b34fb")
    };
    internal interface Device {
        HashSet<Guid> Enabled();
        void Set(Guid service, bool enabled);
    }
    internal interface Journal {
        HashSet<Guid> Read();
        void Write(HashSet<Guid> services);
    }
    internal sealed class Status {
        internal bool Guarded, CanRestore, CanEnable;
        internal string Message;
    }
    internal static bool IsCallProfile(Guid id) { return Array.IndexOf(CallProfiles,id)>=0; }
    internal static Status Inspect(Device device,Journal journal) {
        var enabled=device.Enabled();var saved=journal.Read();
        if(enabled.Count==0 && saved.Count==0)throw new InvalidOperationException("Windows has not loaded audio profiles for these headphones. Restore Windows Bluetooth and reconnect, then check again.");
        foreach(var id in saved)if(!IsCallProfile(id))throw new InvalidOperationException("The saved call-profile record is invalid.");
        bool active=false;foreach(var id in CallProfiles)active|=enabled.Contains(id);
        return new Status{Guarded=!active,CanRestore=saved.Count>0,CanEnable=active,
            Message=!active?"Stereo protected. Use a separate microphone for calls and games.":
            saved.Count>0?"The previous change is incomplete. Restore call audio or try protection again.":
            "Windows can switch to telephone-quality audio when an app uses this headphone's microphone."};
    }
    internal static void Change(Device device,Journal journal,bool protect) {
        var saved=journal.Read();foreach(var id in saved)if(!IsCallProfile(id))throw new InvalidOperationException("The saved call-profile record is invalid.");
        var enabled=device.Enabled();
        if(protect) {
            foreach(var id in CallProfiles)if(enabled.Contains(id))saved.Add(id);
            journal.Write(saved);
            foreach(var id in CallProfiles)if(enabled.Contains(id))device.Set(id,false);
            enabled=device.Enabled();
            foreach(var id in CallProfiles)if(enabled.Contains(id))throw new InvalidOperationException("Windows has not confirmed stereo protection. Your restore record is retained. Reconnect the headphones, then check again.");
        } else {
            foreach(var id in saved)if(!enabled.Contains(id))device.Set(id,true);
            enabled=device.Enabled();
            foreach(var id in saved)if(!enabled.Contains(id))throw new InvalidOperationException("Windows has not confirmed call-audio restoration. Your restore record is retained. Reconnect the headphones and retry.");
            journal.Write(new HashSet<Guid>());
        }
    }
    internal static string Address(string identity) {
        string value=HeadphoneBattery.Address(identity);
        if(value==null)throw new ArgumentException("Select a headphone paired in Windows first.");
        return value;
    }
    internal static Status Read(string identity) {
        string address=Address(identity);
        using(var device=new WindowsDevice(address))return Inspect(device,new RegistryJournal(address));
    }
    internal static void Apply(string identity,bool protect) {
        string address=Address(identity);
        using(var gate=new Mutex(false,@"Global\ecifircas.TelephonyGuard."+address)) {
            bool held=false;
            try {
                try{held=gate.WaitOne(0);}catch(AbandonedMutexException){held=true;}
                if(!held)throw new InvalidOperationException("Windows is still applying another call-audio change for these headphones.");
                using(var device=new WindowsDevice(address))Change(device,new RegistryJournal(address),protect);
            }finally{if(held)gate.ReleaseMutex();}
        }
    }
    sealed class RegistryJournal : Journal {
        readonly string path;
        internal RegistryJournal(string address){path=@"SOFTWARE\Ecifircas\TelephonyGuard\"+address;}
        public HashSet<Guid> Read(){
            var result=new HashSet<Guid>();
            using(var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64))
            using(var key=root.OpenSubKey(path)){
                if(key==null)return result;
                var values=key.GetValue("DisabledProfiles",new string[0]) as string[];
                if(values==null || values.Length>CallProfiles.Length)throw new InvalidOperationException("The saved call-profile record is invalid.");
                foreach(string value in values){Guid id;if(!Guid.TryParseExact(value,"D",out id) || !IsCallProfile(id))throw new InvalidOperationException("The saved call-profile record is invalid.");result.Add(id);}
            }
            return result;
        }
        public void Write(HashSet<Guid> services){
            var values=new List<string>();foreach(var id in services){if(!IsCallProfile(id))throw new InvalidOperationException("Only headphone call profiles can be saved.");values.Add(id.ToString("D"));}
            using(var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64))
            using(var key=root.CreateSubKey(path)){
                key.SetValue("DisabledProfiles",values.ToArray(),RegistryValueKind.MultiString);key.Flush();
            }
        }
    }
    [StructLayout(LayoutKind.Sequential)] struct SystemTime {public ushort Year,Month,DayOfWeek,Day,Hour,Minute,Second,Milliseconds;}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct DeviceInfo {
        public uint Size;public ulong Address;public uint Class;public int Connected,Remembered,Authenticated;
        public SystemTime LastSeen,LastUsed;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=248)]public string Name;
    }
    [DllImport("bluetoothapis.dll",SetLastError=true)]static extern IntPtr BluetoothFindFirstRadio(ref uint size,out IntPtr radio);
    [DllImport("bluetoothapis.dll",SetLastError=true)][return:MarshalAs(UnmanagedType.Bool)]static extern bool BluetoothFindNextRadio(IntPtr search,out IntPtr radio);
    [DllImport("bluetoothapis.dll")][return:MarshalAs(UnmanagedType.Bool)]static extern bool BluetoothFindRadioClose(IntPtr search);
    [DllImport("bluetoothapis.dll")]static extern uint BluetoothGetDeviceInfo(IntPtr radio,ref DeviceInfo device);
    [DllImport("bluetoothapis.dll")]static extern uint BluetoothEnumerateInstalledServices(IntPtr radio,ref DeviceInfo device,ref uint count,[Out]Guid[] services);
    [DllImport("bluetoothapis.dll")]static extern uint BluetoothSetServiceState(IntPtr radio,ref DeviceInfo device,ref Guid service,uint flags);
    [DllImport("kernel32.dll")][return:MarshalAs(UnmanagedType.Bool)]static extern bool CloseHandle(IntPtr handle);
    sealed class WindowsDevice : Device,IDisposable {
        IntPtr radio;DeviceInfo info;
        internal WindowsDevice(string address){
            uint size=4;IntPtr candidate;var search=BluetoothFindFirstRadio(ref size,out candidate);
            if(search==IntPtr.Zero)throw new InvalidOperationException("Windows Bluetooth is unavailable. Restore Windows Bluetooth after USB playback, then try again.");
            try{
                do{
                    try{
                        var found=new DeviceInfo{Size=(uint)Marshal.SizeOf(typeof(DeviceInfo)),Address=UInt64.Parse(address,NumberStyles.HexNumber,CultureInfo.InvariantCulture)};
                        if(BluetoothGetDeviceInfo(candidate,ref found)==0 && found.Remembered!=0){radio=candidate;candidate=IntPtr.Zero;info=found;return;}
                    }finally{if(candidate!=IntPtr.Zero)CloseHandle(candidate);}
                }while(BluetoothFindNextRadio(search,out candidate));
            }finally{BluetoothFindRadioClose(search);}
            throw new InvalidOperationException("Windows cannot find this paired headphone on an available adapter. Restore Windows Bluetooth and reconnect it.");
        }
        public HashSet<Guid> Enabled(){
            uint count=0;uint code=BluetoothEnumerateInstalledServices(radio,ref info,ref count,null);
            if(code!=0 && code!=234)throw new Win32Exception((int)code,"Windows could not read the headphone's enabled profiles.");
            if(count>64)throw new InvalidOperationException("The headphone returned too many profiles.");
            if(count==0)return new HashSet<Guid>();
            var services=new Guid[count];uint capacity=count;
            code=BluetoothEnumerateInstalledServices(radio,ref info,ref count,services);
            if(code!=0)throw new Win32Exception((int)code,"Windows could not confirm the headphone's enabled profiles.");
            if(count>capacity)throw new InvalidOperationException("The profile list changed. Try again.");
            var result=new HashSet<Guid>();for(int i=0;i<count;i++)result.Add(services[i]);return result;
        }
        public void Set(Guid service,bool enabled){
            if(!IsCallProfile(service))throw new InvalidOperationException("Only headphone call profiles can be changed.");
            uint code=BluetoothSetServiceState(radio,ref info,ref service,enabled?1u:0u);
            if(code!=0)throw new Win32Exception((int)code,"Windows could not change this headphone's call profile. The restore record has been retained.");
        }
        public void Dispose(){if(radio!=IntPtr.Zero){CloseHandle(radio);radio=IntPtr.Zero;}}
    }
}

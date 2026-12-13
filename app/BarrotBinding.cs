using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

public static class BarrotBinding {
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern uint CM_Locate_DevNodeW(out uint node,string instance,uint flags);
    public static bool IsPresent(string instance){
        if(string.IsNullOrWhiteSpace(instance))throw new ArgumentException("Choose one Bluetooth adapter.");
        uint node;
        // NORMAL (zero) excludes phantom devices and does not cancel removal.
        uint result=CM_Locate_DevNodeW(out node,instance,0);
        if(result==0)return true;
        if(result==13)return false; // CR_NO_SUCH_DEVNODE.
        throw new InvalidOperationException("Windows could not check adapter presence (configuration status "+result+").");
    }
    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey {public Guid Format;public uint Id;public PropertyKey(string format,uint id){Format=new Guid(format);Id=id;}}
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool SetupDiGetDevicePropertyW(IntPtr set,ref Device device,ref PropertyKey key,out uint type,byte[] data,uint size,out uint needed,uint flags);
    [DllImport("cfgmgr32.dll")]
    static extern uint CM_Get_DevNode_Status(out uint status,out uint problem,uint node,uint flags);
    public static System.Collections.Generic.Dictionary<string,object> Properties(string instance){
        if(string.IsNullOrWhiteSpace(instance))throw new ArgumentException("Choose one Bluetooth adapter.");
        var set=SetupDiCreateDeviceInfoList(IntPtr.Zero,IntPtr.Zero);
        Check(set!=IntPtr.Zero && set!=new IntPtr(-1),"Create adapter information set");
        try{
            var device=new Device{Size=Marshal.SizeOf(typeof(Device))};
            Check(SetupDiOpenDeviceInfoW(set,instance,IntPtr.Zero,0,ref device),"Open selected adapter metadata");
            var values=new System.Collections.Generic.Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            string[] names={"DriverInfPath","DriverDesc","Service","ClassGuid","ProblemCode"};
            var keys=new[]{new PropertyKey("a8b865dd-2e3d-4094-ad97-e593a70c75d6",5),new PropertyKey("a8b865dd-2e3d-4094-ad97-e593a70c75d6",4),new PropertyKey("a45c254e-df1c-4efd-8020-67d146a850e0",6),new PropertyKey("a45c254e-df1c-4efd-8020-67d146a850e0",10),new PropertyKey("4340a6c5-93fa-4706-972c-7b648008a5a7",3)};
            uint[] types={18,18,18,13,7};
            for(int i=0;i<names.Length;i++){
                var bytes=new byte[4096];uint type,needed;var key=keys[i];
                if(!SetupDiGetDevicePropertyW(set,ref device,ref key,out type,bytes,(uint)bytes.Length,out needed,0)){
                    int error=Marshal.GetLastWin32Error();
                    // Healthy devices can omit the optional ProblemCode property.
                    // Confirm the devnode status rather than assuming it is healthy.
                    if(names[i]=="ProblemCode" && error==1168){
                        uint status,problem;
                        if(CM_Get_DevNode_Status(out status,out problem,device.Node,0)!=0)throw new InvalidOperationException("Windows has not finished enumerating the adapter.");
                        values.Add(names[i],(status&0x400)!=0?problem:0U);
                        continue;
                    }
                    throw new Win32Exception(error,"Read adapter "+names[i]);
                }
                if(type!=types[i] || needed>bytes.Length)throw new InvalidOperationException("Unexpected adapter metadata type or size.");
                if(type==18){
                    if(needed<2 || needed%2!=0 || bytes[needed-1]!=0 || bytes[needed-2]!=0)throw new InvalidOperationException("Malformed adapter metadata string.");
                    string text=Encoding.Unicode.GetString(bytes,0,(int)needed-2);
                    if(text.Length==0 || text.IndexOf('\0')>=0)throw new InvalidOperationException("Malformed adapter metadata value.");
                    values.Add(names[i],text);
                }else if(type==13 && needed==16){var guid=new byte[16];Array.Copy(bytes,guid,16);values.Add(names[i],new Guid(guid));}
                else if(type==7 && needed==4){values.Add(names[i],BitConverter.ToUInt32(bytes,0));}
                else throw new InvalidOperationException("Malformed adapter metadata size.");
            }
            return values;
        }finally{SetupDiDestroyDeviceInfoList(set);}
    }
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr SetupDiGetClassDevsW(IntPtr type, string enumerator, IntPtr parent, uint flags);
    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref Device device);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiGetDeviceRegistryPropertyW(IntPtr set, ref Device device, uint property, out uint type, byte[] data, uint size, out uint needed);

    public static bool HasNativeHeadsetBinding() {
        var set = SetupDiGetClassDevsW(IntPtr.Zero, "BTHENUM", IntPtr.Zero, 6);
        if (set == IntPtr.Zero || set == new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error());
        try {
            for (uint i = 0; i < 4096; i++) {
                var device = new Device { Size = Marshal.SizeOf(typeof(Device)) };
                if (!SetupDiEnumDeviceInfo(set, i, ref device)) {
                    int error = Marshal.GetLastWin32Error();
                    if (error == 259) return false;
                    throw new Win32Exception(error);
                }
                var bytes = new byte[512]; uint type, needed;
                if (!SetupDiGetDeviceRegistryPropertyW(set, ref device, 4, out type, bytes, (uint)bytes.Length, out needed)) {
                    int error = Marshal.GetLastWin32Error();
                    if (error == 13) continue;
                    throw new Win32Exception(error);
                }
                if (type != 1 || needed > bytes.Length) throw new InvalidOperationException("Unexpected headphone driver service metadata.");
                if (Encoding.Unicode.GetString(bytes, 0, (int)needed).TrimEnd('\0').Equals("EcifircasProfileProbe", StringComparison.OrdinalIgnoreCase)) return true;
            }
            throw new InvalidOperationException("Too many Bluetooth device records to verify safely.");
        } finally { SetupDiDestroyDeviceInfoList(set); }
    }
    const uint PresentInterfaces = 0, BufferTooSmall = 0x1a;
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern uint CM_Get_Device_Interface_List_SizeW(out uint length, ref Guid type, string instance, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern uint CM_Get_Device_Interface_ListW(ref Guid type, string instance, [Out] char[] buffer, uint length, uint flags);

    public static string ActiveInterface(string instance, Guid type) {
        if (string.IsNullOrWhiteSpace(instance)) throw new ArgumentException("Choose one Bluetooth adapter.");
        for (int attempt = 0; attempt < 4; attempt++) {
            uint length;
            uint result = CM_Get_Device_Interface_List_SizeW(out length, ref type, instance, PresentInterfaces);
            if (result != 0) throw new InvalidOperationException("Windows could not read active USB interface sizes (code " + result + ").");
            if (length < 2) return null;
            if (length > 32768) throw new InvalidOperationException("Windows reported an unexpectedly large USB interface list.");
            var buffer = new char[(int)length];
            result = CM_Get_Device_Interface_ListW(ref type, instance, buffer, length, PresentInterfaces);
            if (result == BufferTooSmall) continue;
            if (result != 0) throw new InvalidOperationException("Windows could not read active USB interfaces (code " + result + ").");
            string selected = null;
            foreach (string path in new string(buffer).Split(new[] {'\0'}, StringSplitOptions.RemoveEmptyEntries)) {
                if (!path.StartsWith(@"\\?\USB#", StringComparison.OrdinalIgnoreCase) || !path.EndsWith("#" + type.ToString("B"), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Windows returned an unexpected USB interface path.");
                if (selected != null && !string.Equals(selected, path, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("More than one active playback interface belongs to this adapter.");
                selected = path;
            }
            return selected;
        }
        throw new InvalidOperationException("The USB interface list kept changing. Retry after Windows finishes connecting the adapter.");
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Device { public int Size; public Guid Class; public uint Node; public IntPtr Reserved; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct InstallParams {
        public int Size;
        public uint Flags, FlagsEx;
        public IntPtr Parent, Callback, Context, Queue, Reserved;
        public uint Reserved2;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Path;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Driver {
        public int Size;
        public uint Type;
        public IntPtr Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Manufacturer;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Provider;
        public System.Runtime.InteropServices.ComTypes.FILETIME Date;
        public ulong Version;
    }

    [DllImport("setupapi.dll", SetLastError = true)]
    static extern IntPtr SetupDiCreateDeviceInfoList(IntPtr guid, IntPtr parent);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool SetupDiOpenDeviceInfoW(IntPtr set, string instance, IntPtr parent, uint flags, ref Device device);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool SetupDiGetDeviceInstallParamsW(IntPtr set, ref Device device, ref InstallParams parameters);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool SetupDiSetDeviceInstallParamsW(IntPtr set, ref Device device, ref InstallParams parameters);
    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiBuildDriverInfoList(IntPtr set, ref Device device, uint type);
    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiDestroyDriverInfoList(IntPtr set, ref Device device, uint type);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool SetupDiEnumDriverInfoW(IntPtr set, ref Device device, uint type, uint index, ref Driver driver);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool SetupDiSetSelectedDriverW(IntPtr set, ref Device device, ref Driver driver);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool SetupDiSetDeviceRegistryPropertyW(IntPtr set, ref Device device, uint property, byte[] data, uint length);
    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("newdev.dll", SetLastError = true)]
    static extern bool DiInstallDevice(IntPtr parent, IntPtr set, ref Device device, ref Driver driver, uint flags, out bool restart);

    static void Check(bool ok, string operation) {
        if (!ok) throw new InvalidOperationException(operation, new Win32Exception(Marshal.GetLastWin32Error()));
    }

    public static string Select(string instance, string inf, string description, Guid targetClass, bool apply) {
        var set = SetupDiCreateDeviceInfoList(IntPtr.Zero, IntPtr.Zero);
        Check(set != new IntPtr(-1), "Create device information set");
        var device = new Device { Size = Marshal.SizeOf(typeof(Device)) };
        Guid originalClass = Guid.Empty;
        bool changedClass = false, installed = false;
        try {
            Check(SetupDiOpenDeviceInfoW(set, instance, IntPtr.Zero, 0, ref device), "Open USB Bluetooth device instance");
            originalClass = device.Class;
            var driver = Find(set, ref device, inf, description);
            if (!driver.HasValue && device.Class != targetClass && apply) {
                Check(SetClass(set, ref device, targetClass), "Set driver setup class");
                changedClass = true;
                device.Class = targetClass;
                driver = Find(set, ref device, inf, description);
            }
            if (!driver.HasValue) return null;
            var selected = driver.Value;
            if (!apply) return selected.Description + " [" + selected.Provider + "]";
            Check(SetupDiSetSelectedDriverW(set, ref device, ref selected), "Select driver model");
            bool restart;
            Check(DiInstallDevice(IntPtr.Zero, set, ref device, ref selected, 2, out restart), "Install selected driver model");
            installed = true;
            return selected.Description + " [" + selected.Provider + "] restart=" + restart;
        } finally {
            if (changedClass && !installed) SetClass(set, ref device, originalClass);
            SetupDiDestroyDeviceInfoList(set);
        }
    }

    static bool SetClass(IntPtr set, ref Device device, Guid value) {
        byte[] clsid = Encoding.Unicode.GetBytes(value.ToString("B") + "\0");
        return SetupDiSetDeviceRegistryPropertyW(set, ref device, 8, clsid, (uint)clsid.Length);
    }

    static Driver? Find(IntPtr set, ref Device device, string inf, string description) {
        var parameters = new InstallParams { Size = Marshal.SizeOf(typeof(InstallParams)) };
        Check(SetupDiGetDeviceInstallParamsW(set, ref device, ref parameters), "Get driver selection parameters");
        parameters.Flags |= 0x10000; // DI_ENUMSINGLEINF
        parameters.FlagsEx |= 0x800; // DI_FLAGSEX_ALLOWEXCLUDEDDRVS
        parameters.Path = inf;
        Check(SetupDiSetDeviceInstallParamsW(set, ref device, ref parameters), "Select exact INF path");
        Check(SetupDiBuildDriverInfoList(set, ref device, 1), "Read signed INF driver models");
        for (uint index = 0; ; index++) {
            var driver = new Driver { Size = Marshal.SizeOf(typeof(Driver)) };
            if (!SetupDiEnumDriverInfoW(set, ref device, 1, index, ref driver)) {
                int error = Marshal.GetLastWin32Error();
                if (error == 259) {
                    Check(SetupDiDestroyDriverInfoList(set, ref device, 1), "Release driver model list");
                    return null;
                }
                throw new Win32Exception(error);
            }
            if (string.Equals(driver.Description, description, StringComparison.OrdinalIgnoreCase)) return driver;
        }
    }
}

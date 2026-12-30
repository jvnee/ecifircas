using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Microsoft.Win32;

internal static class Package {
    internal static readonly string Self = Assembly.GetExecutingAssembly().Location;
    internal static readonly string Here = Path.GetDirectoryName(Self);
    internal static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","ecifircas",Bundle.Id);
    internal static readonly string Manager = Path.Combine(Home,"Setup.exe");
    internal static readonly bool Portable = Assembly.GetExecutingAssembly().GetManifestResourceInfo("desktop.zip")==null;
    internal static string Folder { get { return Portable ? Here : Home; } }
    internal const string Native = @"native\ecifircas-native.exe", Usb = @"usb\ecifircas.exe";
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ecifircas-";
    static string Shortcut {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"ecifircas "+Bundle.Version+".lnk");}}
    internal static Stream Resource(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }
    internal static string Hash(Stream source) {
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(source)).Replace("-","");
    }
    static string Digest(string file) {using(var input=File.OpenRead(file))return Hash(input);}
    static Dictionary<string,string> Files() {
        var entries=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        using(var reader=new StreamReader(Resource("files.txt"))){
            string line;
            while((line=reader.ReadLine())!=null)entries.Add(line.Substring(66).Replace('/','\\'),line.Substring(0,64).ToUpperInvariant());
        }
        return entries;
    }
    internal static string Safe(string root,string relative) {
        string path=Path.GetFullPath(Path.Combine(root,relative));
        if(!path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) || relative.Contains(":"))
            throw new IOException("Invalid package path.");
        for(string p=path;p!=null;p=Path.GetDirectoryName(p)){
            try{if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("Use a local folder without linked directories.");}
            catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
        }
        return path;
    }
    internal static void Verify(string root) {
        foreach(var file in Files()){
            string path=Safe(root,file.Key);
            if(!File.Exists(path)||Digest(path)!=file.Value)
                throw new IOException("Missing or changed file: "+file.Key+". Extract a fresh copy or run setup again.");
        }
    }
    internal static void Extract(string root){
        var files=Files();
        using(var zip=new ZipArchive(Resource("desktop.zip"),ZipArchiveMode.Read)){
            foreach(var item in zip.Entries){
                if(item.Name.Length==0)continue;
                string key=item.FullName.Replace('/','\\');
                if(!files.ContainsKey(key))throw new IOException("Unexpected package entry.");
                string path=Safe(root,key);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                if(!File.Exists(path)||Digest(path)!=files[key]){
                    string temp=path+"."+Guid.NewGuid().ToString("N");
                    try{
                        item.ExtractToFile(temp,false);
                        if(Digest(temp)!=files[key])throw new IOException("The download is damaged. Download setup again.");
                        if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
                    }finally{File.Delete(temp);}
                }
                files.Remove(key);
            }
        }
        if(files.Count!=0)throw new IOException("Incomplete download.");
        Verify(root);
    }
    internal static void Prepare(){
        if(Portable){Verify(Here);return;}
        Extract(Home);
        Safe(Home,"Setup.exe");
        if(!File.Exists(Manager))File.Copy(Self,Manager);
        if(Digest(Manager)!=Digest(Self))throw new IOException("Another setup build occupies this folder. Remove that build first.");
        using(var key=Registry.CurrentUser.CreateSubKey(Key+Bundle.Id)){
            key.SetValue("DisplayName","ecifircas");
            key.SetValue("DisplayVersion",Bundle.Version);
            key.SetValue("DisplayIcon",Manager);
            key.SetValue("InstallLocation",Home);
            key.SetValue("UninstallString","\""+Manager+"\" --manage");
        }
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic link=shell.CreateShortcut(Shortcut);
        link.TargetPath=Manager;
        link.WorkingDirectory=Home;
        link.Save();
    }
    internal static bool Registered {get{using(var key=Registry.CurrentUser.OpenSubKey(Key+Bundle.Id))return key!=null;}}
    internal static void Uninstall(){
        if(Portable||!Registered)throw new IOException("This copy is not installed.");
        Safe(Home,"Setup.exe");
        if(String.Equals(Self,Manager,StringComparison.OrdinalIgnoreCase)){
            string copy=Path.Combine(Path.GetTempPath(),"ecifircas-"+Guid.NewGuid().ToString("N")+".exe");
            File.Copy(Self,copy);
            Process.Start(new ProcessStartInfo(copy,"--finish-remove "+Process.GetCurrentProcess().Id){UseShellExecute=false});
            return;
        }
        if(File.Exists(Manager)&&Digest(Manager)!=Digest(Self))throw new IOException("The installed setup has changed. Run its own uninstaller.");
        var folders=new HashSet<string>();
        foreach(var file in Files()){
            string path=Safe(Home,file.Key);
            if(File.Exists(path)&&Digest(path)==file.Value)File.Delete(path);
            for(var dir=Path.GetDirectoryName(path);dir!=Home;dir=Path.GetDirectoryName(dir))folders.Add(dir);
        }
        File.Delete(Manager);
        foreach(string dir in folders.OrderByDescending(d=>d.Length).Concat(new[]{Home}))
            if(Directory.Exists(dir)&&!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir,false);
        File.Delete(Shortcut);
        Registry.CurrentUser.DeleteSubKey(Key+Bundle.Id,false);
    }
}

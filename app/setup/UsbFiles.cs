using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;

// Mirrors PlaybackRuntime's content address. Only this bundle's exact files are eligible.
internal static class UsbFiles {
    static readonly SortedDictionary<string,string> expected=new SortedDictionary<string,string>(StringComparer.Ordinal);
    static readonly string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Ecifircas");
    internal static readonly string Folder;
    static UsbFiles(){
        using(var reader=new StreamReader(Package.Resource("runtime-hashes.txt"))){
            while(!reader.EndOfStream){
                string[] fields=reader.ReadLine().Split(' ');
                if(fields.Length!=2 || fields[0]!=Path.GetFileName(fields[0]) || fields[1].Length!=64)
                    throw new InvalidDataException("Invalid USB file list.");
                expected.Add(fields[0],fields[1]);
            }
        }
        string contents=String.Join("\n",expected.Select(item=>item.Key+":"+item.Value));
        using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(contents)))
            Folder=Path.Combine(root,"runtime-"+Package.Hash(stream).Substring(0,32).ToLowerInvariant());
    }
    static void Protected(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("The USB folder is redirected.");
        var acl=Directory.GetAccessControl(path);
        if(!acl.AreAccessRulesProtected || acl.GetOwner(typeof(SecurityIdentifier)).Value!="S-1-5-32-544")
            throw new IOException("Unexpected USB folder permissions.");
        foreach(FileSystemAccessRule rule in acl.GetAccessRules(true,true,typeof(SecurityIdentifier))){
            if(rule.AccessControlType==AccessControlType.Allow && rule.IdentityReference.Value!="S-1-5-32-544"
                && rule.IdentityReference.Value!="S-1-5-18" && (rule.FileSystemRights & ~(FileSystemRights.ReadAndExecute|FileSystemRights.Synchronize))!=0)
                throw new IOException("The USB folder permits unexpected access.");
        }
    }
    internal static void Remove(){
        using(var gate=new Mutex(false,@"Global\Ecifircas-UsbDriver")){
            bool locked;
            try{locked=gate.WaitOne(0);}catch(AbandonedMutexException){locked=true;}
            if(!locked)throw new IOException("Stop USB playback before removing the runtime.");
            try{
                if(!Directory.Exists(Folder))return;
                Protected(root);Protected(Folder);
                var state=Path.Combine(root,"state");
                if(Directory.Exists(state)){
                    Package.Safe(root,"state");
                    foreach(string user in Directory.GetDirectories(state)){
                        Package.Safe(state,Path.GetFileName(user));
                        if(Directory.EnumerateFileSystemEntries(user).Any(p=>String.Equals(Path.GetFileName(p),"adapter.json",StringComparison.OrdinalIgnoreCase)
                            || String.Equals(Path.GetFileName(p),"startup.txt",StringComparison.OrdinalIgnoreCase)))
                            throw new IOException("Restore Windows Bluetooth and disable USB sign-in playback for every user first.");
                    }
                }
                var files=Directory.GetFileSystemEntries(Folder);
                foreach(string path in files){
                    string hash;
                    if(!expected.TryGetValue(Path.GetFileName(path),out hash) || (File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)
                        throw new IOException("Unexpected USB files were preserved.");
                    using(var stream=File.OpenRead(path))if(Package.Hash(stream)!=hash)throw new IOException("The USB runtime differs from this build. Files were preserved.");
                }
                foreach(string path in files)File.Delete(path);
                Directory.Delete(Folder,false);
            }finally{gate.ReleaseMutex();}
        }
    }
}

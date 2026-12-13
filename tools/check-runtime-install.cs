using System;
using System.IO;
internal static class Ecifircas {
    internal static readonly string Data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Ecifircas");
    static int Main(string[] args){
        try{
            var runtime=new PlaybackRuntime(args[0]);
            Console.WriteLine("Before installation: verified runtime="+runtime.Ready);
            using(var install=runtime.Install()){install.WaitForExit();Console.WriteLine("Installer exit code="+install.ExitCode);if(install.ExitCode!=0)return install.ExitCode;}
            bool ready=runtime.Ready;Console.WriteLine("After installation: all manifest hashes and protected permissions verified="+ready);
            Console.WriteLine("Sony AOSP DLL installed="+File.Exists(Path.Combine(runtime.DirectoryPath,"ecifircas-sony-ldac.dll")));
            return ready?0:1;
        }catch(System.ComponentModel.Win32Exception error){Console.Error.WriteLine(error.NativeErrorCode==1223?"Windows approval was cancelled.":"Windows could not launch protected setup.");return 1;}
        catch(Exception error){Console.Error.WriteLine(error.Message);return 1;}
    }
}

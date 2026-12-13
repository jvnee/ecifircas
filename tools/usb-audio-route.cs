using System;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

internal static class UsbAudioRoute {
    sealed class Saved {public string Console,Multimedia,Target;}
    static int Main(string[] args){
        try{
            if(args.Length!=2)throw new ArgumentException("Use list, select or restore with a recovery-file path.");
            var outputs=WindowsAudioOutputs.List();var access=new WindowsAudioOutputs();
            if(args[0]=="list"){
                foreach(var output in outputs)Console.WriteLine(output.Name);
                return 0;
            }
            var current=access.ReadDefaults();var json=new JavaScriptSerializer();
            if(args[0]=="restore"){
                var saved=json.Deserialize<Saved>(File.ReadAllText(args[1]));
                if(!current.Is(saved.Target)){Console.WriteLine("A manual output change was kept.");return 0;}
                if(!access.TrySetDefaults(current,new AudioDefaults(saved.Console,saved.Multimedia)))throw new IOException("Windows could not restore the saved outputs.");
                Console.WriteLine("Restored the previous Windows outputs.");return 0;
            }
            if(args[0]!="select")throw new ArgumentException("Unknown audio route action.");
            var matches=outputs.Where(output=>output.Name.IndexOf("Ecifircas Audio",StringComparison.OrdinalIgnoreCase)>=0 || output.Name.IndexOf("ecifircas Audio",StringComparison.OrdinalIgnoreCase)>=0).ToArray();
            if(matches.Length!=1)throw new InvalidOperationException("Exactly one installed ecifircas virtual output is required.");
            var target=matches[0];
            if(current.Is(target.Id)){Console.WriteLine("The ecifircas virtual output is already selected.");return 0;}
            if(File.Exists(args[1])){
                var saved=json.Deserialize<Saved>(File.ReadAllText(args[1]));
                if(saved.Target!=target.Id || !new AudioDefaults(saved.Console,saved.Multimedia).Matches(current))throw new IOException("An earlier route recovery record belongs to different output settings.");
            }else File.WriteAllText(args[1],json.Serialize(new Saved{Console=current.Console,Multimedia=current.Multimedia,Target=target.Id}));
            if(!access.TrySetDefaults(current,new AudioDefaults(target.Id,target.Id)))throw new IOException(access.LastError ?? "Windows could not select the virtual output; the previous routing was kept.");
            Console.WriteLine("Selected "+target.Name+". Previous output choices were saved for restoration.");return 0;
        }catch(Exception error){Console.Error.WriteLine(error.Message);return 1;}
    }
}

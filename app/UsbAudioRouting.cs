using System;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

// Explicit output selection only. Never mutes a physical output or redirects
// another application's custom route. Keep the previous defaults for recovery.
internal static class UsbAudioRouting {
    internal sealed class Saved {public string Console,Multimedia,Target;}
    static readonly string Record=Path.Combine(Ecifircas.Data,"usb-output-routing.json");
    internal static string Select(){
        var access=new WindowsAudioOutputs();var current=access.ReadDefaults();
        var outputs=WindowsAudioOutputs.List().Where(output=>output.Name.IndexOf("Ecifircas Audio",StringComparison.OrdinalIgnoreCase)>=0 || output.Name.IndexOf("ecifircas Audio",StringComparison.OrdinalIgnoreCase)>=0).ToArray();
        if(outputs.Length!=1)throw new InvalidOperationException("Select a virtual output in Windows Sound first. USB captures that output; a physical output will also play locally. Installing native test drivers is not required to use USB mode.");
        string target=outputs[0].Id;
        if(current.Is(target))return "The ecifircas virtual output is already selected.";
        var json=new JavaScriptSerializer();
        if(File.Exists(Record)){
            var previous=Read();
            if(previous.Target!=target || !new AudioDefaults(previous.Console,previous.Multimedia).Matches(current))throw new InvalidOperationException("A previous USB output change is still saved. Restore it before choosing another output.");
        }else{
            Directory.CreateDirectory(Ecifircas.Data);
            File.WriteAllText(Record,json.Serialize(new Saved{Console=current.Console,Multimedia=current.Multimedia,Target=target}));
        }
        if(!access.TrySetDefaults(current,new AudioDefaults(target,target)))throw new IOException(access.LastError ?? "Windows could not select the virtual output.");
        return "Using the ecifircas virtual output. USB audio should now play only in the headphones.";
    }
    static Saved Read(){
        if(new FileInfo(Record).Length>8192)throw new IOException("The saved audio routing record is invalid.");
        var saved=new JavaScriptSerializer().Deserialize<Saved>(File.ReadAllText(Record));
        if(saved==null || !WindowsAudioOutputs.ValidId(saved.Console) || !WindowsAudioOutputs.ValidId(saved.Multimedia) || !WindowsAudioOutputs.ValidId(saved.Target))throw new IOException("The saved audio routing record is invalid.");
        return saved;
    }
    internal static string Restore(){
        if(!File.Exists(Record))return "No previous USB output selection is saved.";
        var saved=Read();var access=new WindowsAudioOutputs();var current=access.ReadDefaults();
        if(!current.Is(saved.Target))return "Keeping your manually selected Windows output. The previous output choice is still saved.";
        if(!access.TrySetDefaults(current,new AudioDefaults(saved.Console,saved.Multimedia)))throw new IOException(access.LastError ?? "Windows could not restore the previous outputs.");
        File.Delete(Record);return "Restored your previous Windows outputs.";
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

internal static class UsbAdapterPolicy {
    static readonly HashSet<string> ids=Load();
    static HashSet<string> Load(){
        var result=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using(var resource=typeof(Ecifircas).Assembly.GetManifestResourceStream("controllers.csv")){
            if(resource==null)throw new InvalidDataException("The USB controller catalog is missing from this app.");
            using(var reader=new StreamReader(resource)){
                if(reader.ReadLine()!="vendor,product,family")throw new InvalidDataException("Unsupported USB controller catalog.");
                string line;while((line=reader.ReadLine())!=null){if(line.Length==0)continue;var fields=line.Split(',');if(fields.Length!=3 || !Regex.IsMatch(fields[0],"^[0-9a-f]{4}$") || !Regex.IsMatch(fields[1],"^[0-9a-f]{4}$") || !result.Add("VID_"+fields[0]+"&PID_"+fields[1]))throw new InvalidDataException("Invalid USB controller catalog.");}
            }
        }return result;
    }
    internal static bool Matches(string instance){
        if(instance==null)return false;var match=Regex.Match(instance,@"\AUSB\\(VID_[0-9a-f]{4}&PID_[0-9a-f]{4})\\[A-Za-z0-9&_.-]+\z",RegexOptions.IgnoreCase);
        return match.Success && ids.Contains(match.Groups[1].Value);
    }
}

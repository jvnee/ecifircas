using System;
using System.Text.RegularExpressions;

internal static class AdapterCompatibility {
    internal static string Describe(string hardwareId,bool usb,bool enabled) {
        var match=Regex.Match(hardwareId??"",@"(?:VID_([0-9a-f]{4})&PID_([0-9a-f]{4})|\A([0-9a-f]{4}):([0-9a-f]{4})\z)",RegexOptions.IgnoreCase);
        string id=match.Success?(match.Groups[1].Success?match.Groups[1].Value+":"+match.Groups[2].Value:match.Groups[3].Value+":"+match.Groups[4].Value).ToUpperInvariant():null;
        if(!usb)return "Windows-managed Bluetooth"+(id==null?"":" · "+id)+". Native playback uses the Windows radio driver. This adapter and headphone combination may still need testing.";
        if(!enabled)return "Not enabled for USB playback"+(id==null?"":" · "+id)+". Its driver will stay with Windows. Use native playback where available, or share a compatibility report.";
        if(id=="33FA:0010")return "Tested USB controller · "+id+". Playback and recovery were tested with the WH-1000XM5. Other headphones still need their own compatibility check.";
        return "Experimental USB controller"+(id==null?"":" · "+id)+". Setup will check the controller before streaming. Firmware or hardware differences can prevent playback; Windows Bluetooth can be restored.";
    }
}

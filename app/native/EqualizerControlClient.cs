using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

internal sealed class EqReply {
    internal bool Available,Enabled;
    internal EqPreset Preset;
    internal string Error;
}
internal static class EqualizerControlClient {
    const int Size=672;
    internal static byte[] Encode(ulong key,EqPreset preset,bool enabled){
        if(key==0)throw new FormatException("Connect the configured headphones first.");if(preset!=null)preset.Validate();
        var bytes=new byte[Size];System.Text.Encoding.ASCII.GetBytes("SEQ1").CopyTo(bytes,0);bytes[4]=1;bytes[5]=(byte)(preset==null ? 0 : 1);BitConverter.GetBytes(key).CopyTo(bytes,8);
        if(preset==null)return bytes;bytes[6]=(byte)(enabled ? 1 : 0);bytes[7]=(byte)preset.Bands.Count;BitConverter.GetBytes(preset.Preamp).CopyTo(bytes,16);
        for(int i=0;i<preset.Bands.Count;i++){int at=32+i*32;var b=preset.Bands[i];bytes[at]=(byte)Array.IndexOf(new[]{"PK","LSC","HSC","HPQ","LPQ"},b.Kind);bytes[at+1]=(byte)(b.Enabled ? 1 : 0);BitConverter.GetBytes(b.Frequency).CopyTo(bytes,at+8);BitConverter.GetBytes(b.Gain).CopyTo(bytes,at+16);BitConverter.GetBytes(b.Q).CopyTo(bytes,at+24);}return bytes;
    }
    internal static EqReply Decode(byte[] bytes,ulong key){
        if(bytes==null || bytes.Length!=Size || System.Text.Encoding.ASCII.GetString(bytes,0,4)!="SER1" || bytes[4]!=1 || bytes[6]>1 || bytes[7]>20)throw new FormatException("The EQ service returned an invalid device response.");
        if(bytes[5]!=0)return new EqReply{Error=bytes[5]==2 ? "The selected headphones changed. Reconnect and retry." : bytes[5]==4 ? "The EQ settings could not be saved. Your previous EQ is unchanged." : "The EQ service could not accept these settings."};
        if(BitConverter.ToUInt64(bytes,8)!=key)throw new FormatException("The EQ response belongs to different headphones.");
        for(int i=24;i<32;i++)if(bytes[i]!=0)throw new FormatException("Unsupported EQ response.");
        var preset=new EqPreset{Preamp=BitConverter.ToDouble(bytes,16)};
        for(int i=0;i<20;i++){int at=32+i*32;if(i>=bytes[7]){for(int n=at;n<at+32;n++)if(bytes[n]!=0)throw new FormatException("Unexpected EQ data.");continue;}if(bytes[at]>4 || bytes[at+1]>1)throw new FormatException("Unsupported EQ filter.");for(int n=at+2;n<at+8;n++)if(bytes[n]!=0)throw new FormatException("Unsupported EQ filter data.");preset.Bands.Add(new EqBand{Kind=new[]{"PK","LSC","HSC","HPQ","LPQ"}[bytes[at]],Enabled=bytes[at+1]!=0,Frequency=BitConverter.ToDouble(bytes,at+8),Gain=BitConverter.ToDouble(bytes,at+16),Q=BitConverter.ToDouble(bytes,at+24)});}
        preset.Validate();return new EqReply{Available=true,Enabled=bytes[6]!=0,Preset=preset};
    }
    internal static Task<EqReply> Exchange(ulong key,EqPreset preset,bool enabled){
        var request=Encode(key,preset==null ? null : preset.Copy(),enabled);
        return Task.Run(()=>{
            try{
                // Match the service's interactive-user grant for two-way byte exchange.
                var rights = PipeAccessRights.ReadData | PipeAccessRights.WriteData
                    | PipeAccessRights.ReadExtendedAttributes | PipeAccessRights.WriteExtendedAttributes
                    | PipeAccessRights.ReadAttributes | PipeAccessRights.WriteAttributes
                    | PipeAccessRights.ReadPermissions | PipeAccessRights.Synchronize;
                using(var pipe=new NamedPipeClientStream(".","Ecifircas.Equalizer.v1",rights,PipeOptions.None,TokenImpersonationLevel.Identification,HandleInheritability.None)){
                    pipe.Connect(1200);uint pid;
                    if(!GetNamedPipeServerProcessId(pipe.SafePipeHandle,out pid) || pid==0 || pid!=PlaybackControlClient.ServiceProcessId())throw new IOException("Unverified EQ service.");
                    // Use the same nonblocking bounded exchange policy as playback controls.
                    uint mode=1;if(!SetNamedPipeHandleState(pipe.SafePipeHandle,ref mode,IntPtr.Zero,IntPtr.Zero))throw new IOException("Could not configure EQ controls.");
                    pipe.Write(request,0,request.Length);var response=new byte[Size];int offset=0;var deadline=Stopwatch.StartNew();
                    while(offset<Size){uint available;if(deadline.ElapsedMilliseconds>1500)throw new TimeoutException();if(!PeekNamedPipe(pipe.SafePipeHandle,IntPtr.Zero,0,IntPtr.Zero,out available,IntPtr.Zero))throw new IOException("EQ service disconnected.");if(available==0){Thread.Sleep(10);continue;}if(available>Size-offset)throw new IOException("Oversized EQ response.");int read=pipe.Read(response,offset,(int)available);if(read==0)throw new IOException("Incomplete EQ response.");offset+=read;}
                    return Decode(response,key);
                }
            }catch(Exception error){if(!(error is IOException || error is TimeoutException || error is UnauthorizedAccessException || error is FormatException || error is System.ComponentModel.Win32Exception))throw;return new EqReply{Error="Live EQ needs the updated ecifircas playback service. No driver or APO settings were changed."};}
        });
    }
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint pid);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetNamedPipeHandleState(SafePipeHandle pipe,ref uint mode,IntPtr maximum,IntPtr timeout);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool PeekNamedPipe(SafePipeHandle pipe,IntPtr buffer,uint size,IntPtr read,out uint available,IntPtr left);
}

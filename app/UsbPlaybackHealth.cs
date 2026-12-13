using System;
using System.Globalization;
using System.IO;
using System.Text;

// Observe new complete stream records without treating repeated log reads as samples.
internal sealed class UsbPlaybackHealth {
    string connection;
    long marker=-1,observedLength=-1;
    DateTime measuredAt,lastRead;
    double? bitrate;

    internal PlaybackHealth Read(string log,string session,string device,bool playing,string codec,DateTime now){
        if(!playing || connection!=session){
            connection=playing ? session : null;
            marker=observedLength=-1;
            measuredAt=lastRead=DateTime.MinValue;
            bitrate=null;
        }
        if(playing && session!=null && log!=null){
            try{
                using(var file=new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    long length=file.Length;
                    if(length<observedLength){marker=-1;measuredAt=DateTime.MinValue;}
                    long previous=now-lastRead>TimeSpan.FromSeconds(5) ? -1 : marker;
                    if(length!=observedLength){
                        long origin=Math.Max(0,length-65536);
                        file.Seek(origin,SeekOrigin.Begin);
                        var bytes=new byte[(int)(length-origin)];
                        int count=0;
                        while(count<bytes.Length){
                            int read=file.Read(bytes,count,bytes.Length-count);
                            if(read==0)break;
                            count+=read;
                        }
                        int beginning=0;
                        for(int i=0;i<count;i++){
                            if(bytes[i]!=10)continue;
                            string line=Encoding.UTF8.GetString(bytes,beginning,i-beginning).TrimEnd('\r');
                            beginning=i+1;
                            if(!line.StartsWith("ECIFIRCAS_STREAM ",StringComparison.Ordinal))continue;
                            var stream=Dashboard.StreamMeasurement(line);
                            if(!stream.Success || origin+i<=marker)continue;
                            marker=origin+i;
                            if(previous>=0)measuredAt=now;
                            double value;
                            bitrate=double.TryParse(stream.Groups[5].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out value) && value>=0 && value<=2000 ? (double?)value : null;
                        }
                        observedLength=length;
                    }
                    lastRead=now;
                }
            }catch(IOException){measuredAt=DateTime.MinValue;}
            catch(UnauthorizedAccessException){measuredAt=DateTime.MinValue;}
        }
        TimeSpan age=now-measuredAt;
        return new PlaybackHealth{
            Key=device,
            Streaming=playing,
            Fresh=playing && bitrate.HasValue && age>=TimeSpan.Zero && age<=TimeSpan.FromSeconds(5),
            MeasuredAt=measuredAt,
            Kbps=bitrate,
            Codec=codec,
            Message=null,
            Underruns=null,
            Resets=null
        };
    }
}

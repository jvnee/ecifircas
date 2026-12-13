using System;
using System.Diagnostics;

// For expensive read-only device discovery. Playback state and mutations are never cached.
internal sealed class ObservationCache<T> {
    readonly Func<T> read;readonly Func<long> clock;readonly long lifetime;
    readonly object gate=new object();T value;long expires;bool valid;
    internal ObservationCache(Func<T> read,TimeSpan lifetime):this(read,(long)(lifetime.TotalSeconds*Stopwatch.Frequency),Stopwatch.GetTimestamp){}
    internal ObservationCache(Func<T> read,long lifetime,Func<long> clock){
        if(read==null || clock==null || lifetime<=0)throw new ArgumentException("A cache requires a reader, clock and positive lifetime.");
        this.read=read;this.clock=clock;this.lifetime=lifetime;
    }
    internal T Read(){
        lock(gate){
            if(valid && clock()<expires)return value;
            valid=false;value=read();expires=clock()+lifetime;valid=true;return value;
        }
    }
    internal void Invalidate(){lock(gate)valid=false;}
}

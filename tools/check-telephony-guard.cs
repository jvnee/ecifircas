using System;
using System.Collections.Generic;

static class GuardChecks {
    static readonly Guid Stereo=new Guid("0000110b-0000-1000-8000-00805f9b34fb");
    static readonly Guid Remote=new Guid("0000110e-0000-1000-8000-00805f9b34fb");
    sealed class Memory : TelephonyGuard.Journal {
        internal HashSet<Guid> Saved=new HashSet<Guid>();internal bool Written;
        public HashSet<Guid> Read(){return new HashSet<Guid>(Saved);}
        public void Write(HashSet<Guid> values){Saved=new HashSet<Guid>(values);Written=true;}
    }
    sealed class Peer : TelephonyGuard.Device {
        internal readonly HashSet<Guid> Current=new HashSet<Guid>{Stereo,Remote};internal Memory Journal;
        internal int Writes,FailAt;internal bool Ignore;
        public HashSet<Guid> Enabled(){return new HashSet<Guid>(Current);}
        public void Set(Guid id,bool enabled){
            Assert(Journal.Written,"Changed a profile before saving recovery.");Assert(TelephonyGuard.IsCallProfile(id),"Changed a non-call profile.");
            Writes++;if(Writes==FailAt)throw new InvalidOperationException("Simulated Windows failure.");
            if(!Ignore){if(enabled)Current.Add(id);else Current.Remove(id);}
        }
    }
    static void Assert(bool value,string message){if(!value)throw new Exception(message);}
    static void Fails(Action action){bool failed=false;try{action();}catch(InvalidOperationException){failed=true;}Assert(failed,"Expected failure was ignored.");}
    static void Main(){
        var record=new Memory();var peer=new Peer{Journal=record};peer.Current.Add(TelephonyGuard.CallProfiles[0]);
        TelephonyGuard.Change(peer,record,true);Assert(!peer.Current.Contains(TelephonyGuard.CallProfiles[0]) && peer.Current.Contains(Stereo) && peer.Current.Contains(Remote),"Protection changed stereo or remote controls.");
        Assert(TelephonyGuard.Inspect(peer,record).Guarded,"Protection was not confirmed.");
        TelephonyGuard.Change(peer,record,true);Assert(peer.Writes==1,"Repeated protection changed an already disabled profile.");
        TelephonyGuard.Change(peer,record,false);Assert(peer.Current.Contains(TelephonyGuard.CallProfiles[0]) && !peer.Current.Contains(TelephonyGuard.CallProfiles[1]) && record.Saved.Count==0,"Restore enabled a profile the user had disabled.");
        TelephonyGuard.Change(peer,record,false);Assert(peer.Writes==2,"Empty restoration changed Windows profiles.");
        peer.Current.Add(TelephonyGuard.CallProfiles[1]);peer.FailAt=peer.Writes+2;
        Fails(()=>TelephonyGuard.Change(peer,record,true));Assert(record.Saved.Count==2,"Partial failure lost recovery.");
        peer.FailAt=0;TelephonyGuard.Change(peer,record,false);Assert(peer.Current.Contains(TelephonyGuard.CallProfiles[0]) && peer.Current.Contains(TelephonyGuard.CallProfiles[1]) && record.Saved.Count==0,"Partial failure could not be restored.");
        peer.Ignore=true;Fails(()=>TelephonyGuard.Change(peer,record,true));Assert(record.Saved.Count==2,"Unconfirmed write lost its recovery record.");
        peer.Ignore=false;TelephonyGuard.Change(peer,record,true);peer.Ignore=true;Fails(()=>TelephonyGuard.Change(peer,record,false));Assert(record.Saved.Count==2,"Unconfirmed restoration discarded recovery.");
        record.Saved.Add(Stereo);int writes=peer.Writes;Fails(()=>TelephonyGuard.Change(peer,record,false));Assert(peer.Writes==writes,"Malformed recovery modified Windows profiles.");
        Console.WriteLine("HFP Guard: profile isolation, write-ahead recovery, idempotence, partial failures, readback verification and invalid-record rejection passed.");
    }
}

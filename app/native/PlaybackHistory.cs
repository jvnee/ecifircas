internal sealed class PlaybackHistory {
    ulong device;
    uint revision;
    PlaybackPreferences previous,expected;
    internal bool Available(PlaybackControlReply current){return previous!=null && current!=null && current.Available && current.Key==device && current.Revision==revision && StabilityTuner.Same(current.Preferences,expected);}
    internal void Record(ulong beforeKey,PlaybackPreferences before,PlaybackControlReply after,PlaybackPreferences requested){
        if(beforeKey==0 || after==null || !after.Available || after.Key!=beforeKey || !StabilityTuner.Same(after.Preferences,requested) || StabilityTuner.Same(before,requested))return;
        device=beforeKey;revision=after.Revision;previous=before.Copy();expected=after.Preferences.Copy();
    }
    internal PlaybackPreferences Previous(PlaybackControlReply current){return Available(current) ? previous.Copy() : null;}
    internal void Clear(){previous=expected=null;device=0;}
}

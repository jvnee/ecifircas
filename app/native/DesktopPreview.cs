using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class DesktopPreview {
    internal static int Render(string path,string theme,string page,int width=860,int height=850){
        try{
            DesktopShell.Demo=true;EcifircasSetup.BuildWindow();var window=EcifircasSetup.window;DesktopMotion.Reduced=true;DesktopMotion.Stop();
            using(var companion=new DesktopCompanion(window,()=>true,null,true)){
                new DesktopShell(window);DesktopMotion.Reduced=true;DesktopTheme.Apply(theme,false,false);
                DesktopShell.Density(window,height);
                companion.PreviewRefresh().GetAwaiter().GetResult();
                ((TextBlock)window.FindName("Version")).Text=ReleaseVersion.Value;
                ((TextBlock)window.FindName("BuildMode")).Text="Interface preview";
                if(page!="Playback"){
                    DesktopShell.Navigate(window,true);var category=window.FindName("Category"+page) as RadioButton;if(category!=null)category.IsChecked=true;
                }
                var content=(FrameworkElement)window.Content;window.Content=null;
                var surface=new Border{Width=width,Height=height,Resources=window.Resources,Background=DesktopTheme.B("Window"),Child=content,Clip=new RectangleGeometry(new Rect(0,0,width,height),16,16)};
                System.Windows.Documents.TextElement.SetForeground(surface,DesktopTheme.B("Text"));System.Windows.Documents.TextElement.SetFontFamily(surface,window.FontFamily);
                surface.Measure(new Size(width,height));surface.Arrange(new Rect(0,0,width,height));surface.UpdateLayout();
                ValidateHeader(window,surface,width);
                var bitmap=new RenderTargetBitmap(width*3/2,height*3/2,144,144,PixelFormats.Pbgra32);bitmap.Render(surface);
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write))encoder.Save(file);
            }
            DesktopMotion.Stop();return 0;
        }catch(Exception error){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"render-error.txt"),error.ToString());return 1;}
    }
    static void ValidateHeader(Window window,FrameworkElement surface,int width){
        double? center=null;
        foreach(string name in new[]{"SettingsTab","WindowMinimize","WindowMaximize","WindowClose"}){
            var control=(FrameworkElement)window.FindName(name);var point=control.TranslatePoint(new Point(0,0),surface);
            double current=point.Y+control.ActualHeight/2;
            if(center.HasValue && Math.Abs(current-center.Value)>.5)throw new InvalidOperationException("Header controls are not vertically aligned.");
            if(point.X<0 || point.X+control.ActualWidth>width)throw new InvalidOperationException("A header control is clipped.");
            center=current;
        }
        double? baseline=null;
        foreach(string name in new[]{"CurrentCodec","CurrentFormat","MeasuredRate"}){
            var field=(FrameworkElement)window.FindName(name);double top=field.TranslatePoint(new Point(0,0),surface).Y;
            if(baseline.HasValue && Math.Abs(top-baseline.Value)>.5)throw new InvalidOperationException("Playback measurements are misaligned.");baseline=top;
        }
    }
}

internal static class DesktopChecks {
    static void Assert(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    internal static int Run(){
        try{
            AppLanguages.Validate();
            var translationWindow=new Window();var translationText=new TextBlock{Text="Settings"};translationWindow.Content=translationText;var translationPicker=new ComboBox();using(var translations=new AppLanguages(translationWindow,translationPicker)){for(int i=0;i<AppLanguages.Names.Length;i++){translations.Set(i);Assert(!string.IsNullOrEmpty(translationText.Text),"A language produced an empty label.");}translations.Set(1);Assert(translationText.Text=="Ajustes","Spanish label was not applied.");translations.Set(0);Assert(translationText.Text=="Settings","English did not restore the original label.");}translationWindow.Close();
            var flatEq=EqPreset.Flat();for(int hz=20;hz<20000;hz+=37)Assert(Math.Abs(flatEq.Response(hz,48000))<1e-8,"Flat EQ changed the response.");
            var peakEq=new EqPreset();peakEq.Bands.Add(new EqBand{Frequency=1000,Gain=6,Q=1});Assert(Math.Abs(peakEq.Response(1000,48000)-6)<1e-6,"Peak filter center gain is incorrect.");
            var roundtrip=EqPreset.Import(peakEq.Export());Assert(Math.Abs(roundtrip.Response(1000,48000)-6)<1e-6,"APO export/import changed the filter response.");double safe=peakEq.SuggestedPreampAllRates();foreach(double rate in new double[]{44100,48000,88200,96000})Assert(safe<=peakEq.SuggestedPreamp(rate),"Headroom did not cover every supported sample rate.");Assert(safe<= -7 && safe>= -7.2 && peakEq.Preamp==0,"Headroom calculation mutated settings or missed a boost.");
            var eqPacket=EqualizerControlClient.Encode(7,peakEq,true);Assert(eqPacket.Length==672 && eqPacket[5]==1 && eqPacket[6]==1 && eqPacket[7]==1 && BitConverter.ToDouble(eqPacket,40)==1000,"EQ request layout differs from the native protocol.");System.Text.Encoding.ASCII.GetBytes("SER1").CopyTo(eqPacket,0);eqPacket[5]=0;var eqDecoded=EqualizerControlClient.Decode(eqPacket,7);Assert(eqDecoded.Available && eqDecoded.Enabled && eqDecoded.Preset.Bands[0].Gain==6,"EQ response round trip changed settings.");eqPacket[34]=1;bool eqReservedRejected=false;try{EqualizerControlClient.Decode(eqPacket,7);}catch(FormatException){eqReservedRejected=true;}Assert(eqReservedRejected,"Reserved EQ protocol fields were accepted.");
            var curve=peakEq.Curve(401,48000);for(int i=0;i<curve.Length;i++)Assert(Math.Abs(curve[i]-peakEq.Response(20*Math.Pow(1000,i/400.0),48000))<1e-8,"Optimized response calculation differs from the reference.");
            foreach(string bad in new[]{"Include: private.txt","Preamp: NaN dB","Preamp: 2 dB","Filter: ON PK Fc 1000 Hz Gain 2 dB Q 0","Device: all","Preamp: -"+new string('9',400)+" dB"}){bool invalidPresetRejected=false;try{EqPreset.Import(bad);}catch(FormatException){invalidPresetRejected=true;}Assert(invalidPresetRejected,"Unsafe or invalid APO command was accepted.");}
            foreach(string kind in new[]{"PK","LSC","HSC","HPQ","LPQ"}){var eq=new EqPreset();eq.Bands.Add(new EqBand{Kind=kind,Frequency=2000,Gain=6,Q=.707});eq.Validate();for(int hz=20;hz<20000;hz+=127)Assert(!double.IsNaN(eq.Response(hz,48000)) && !double.IsInfinity(eq.Response(hz,48000)),"Filter response is not finite.");EqPreset.Import(eq.Export());}
            var spring=new ScalarSpring(0){Target=100};
            for(int i=0;i<12;i++)spring.Advance(1.0/60);
            double position=spring.Value,velocity=spring.Velocity;spring.Target=0;
            Assert(spring.Value==position && spring.Velocity==velocity,"Retargeting jumped or discarded velocity.");
            for(int i=0;i<180;i++)spring.Advance(1.0/60);
            Assert(spring.Settled && Math.Abs(spring.Value)<.001,"Spring did not settle after reversal.");
            for(int i=0;i<500;i++){spring.Target=i%2==0 ? 100 : 0;spring.Advance(.007);Assert(!double.IsNaN(spring.Value) && !double.IsInfinity(spring.Value),"Rapid interruptions produced invalid values.");}
            var uneven=new ScalarSpring(1){Target=0};uneven.Advance(1);Assert(uneven.Value<.001,"Long frames broke the spring.");
            foreach(string theme in new[]{"Light","Dark","Light"}){DesktopTheme.Apply(theme,false,false);Assert(!DesktopTheme.B("Text").IsFrozen,"Shared palette is frozen.");}
            DesktopMotion.Reduced=true;var transform=new TranslateTransform();DesktopMotion.To(transform,TranslateTransform.XProperty,40);Assert(transform.X==40 && DesktopMotion.ActiveCount==0,"Reduced motion did not settle immediately.");
            var first=new Border();var second=new Border();
            for(int i=0;i<100;i++){
                DesktopMotion.Navigate(first,second,true);
                Assert(first.IsEnabled && first.IsHitTestVisible && first.Visibility==Visibility.Visible,"Incoming page is unavailable.");
                Assert(!second.IsEnabled && !second.IsHitTestVisible && second.Visibility==Visibility.Collapsed,"Inactive page can paint or receive focus.");
                DesktopMotion.Navigate(second,first,true);
            }
            DesktopMotion.Reduced=false;
            DesktopMotion.Navigate(first,second,false);
            Assert(second.Visibility==Visibility.Collapsed && !second.IsEnabled,"Animated navigation overlaps the outgoing page.");
            DesktopMotion.Navigate(second,first,false);DesktopMotion.Stop();
            Assert(second.Visibility==Visibility.Visible && second.Opacity==1 && first.Visibility==Visibility.Collapsed,"Rapid page reversal left a stale transition.");
            DesktopMotion.To(transform,TranslateTransform.XProperty,100);DesktopMotion.Snap(transform,TranslateTransform.XProperty,5);DesktopMotion.Stop();
            Assert(transform.X==5 && DesktopMotion.ActiveCount==0,"A canceled transition resumed after snapping.");
            second.Opacity=.8;DesktopMotion.Navigate(second,first,true);
            Assert(second.Opacity==1,"Keyboard navigation failed to finish an existing transition.");
            first.Visibility=Visibility.Visible;second.Visibility=Visibility.Visible;
            for(int i=0;i<500;i++){DesktopMotion.Navigate(first,second,false);DesktopMotion.Navigate(second,first,false);Assert(first.Visibility==Visibility.Collapsed && !first.IsEnabled,"Rapid navigation revealed an inactive page.");}
            DesktopMotion.Stop();Assert(DesktopMotion.ActiveCount==0,"Motion tracks leaked after rapid navigation.");
            var history=new PlaybackHistory();var before=new PlaybackPreferences{Mode=1};var requested=new PlaybackPreferences{Mode=2};var reply=new PlaybackControlReply{Available=true,Key=17,Preferences=requested.Copy()};
            history.Record(17,before,reply,requested);Assert(history.Available(reply),"Accepted settings did not create an undo point.");before.Mode=3;
            Assert(history.Previous(reply).Mode==1,"Undo retained a mutable preference reference.");reply.Key=18;Assert(!history.Available(reply),"Undo can cross device boundaries.");reply.Key=17;reply.Preferences.Depth=2;Assert(!history.Available(reply),"Undo can overwrite an external setting change.");
            reply.Preferences=requested.Copy();reply.Revision=1;Assert(!history.Available(reply),"Undo remained available after a different service revision.");reply.Revision=0;
            var rejected=new PlaybackHistory();rejected.Record(17,new PlaybackPreferences(),reply,new PlaybackPreferences{Mode=3});Assert(!rejected.Available(reply),"An unacknowledged setting created undo history.");history.Clear();Assert(!history.Available(reply),"Cleared undo history remained available.");
            Assert(BatteryPresenter.ColorFor(20).R>BatteryPresenter.ColorFor(20).G && BatteryPresenter.ColorFor(80).G>BatteryPresenter.ColorFor(80).R,"Battery severity colors are incorrect.");
            var capture=new ListeningReport();var time=DateTime.UtcNow;var captureControls=new PlaybackControlReply{Available=true,Key=22,Phase=2,Preferences=new PlaybackPreferences()};var measured=new PlaybackStatus{ServiceRunning=true,Kbps=357,MeasuredAt=time,Codec="private-device-address",SampleRate=48000,Underruns=2};
            Assert(!DesktopShell.SuppressTabRepeat(System.Windows.Input.Key.Tab,false) && !DesktopShell.SuppressTabRepeat(System.Windows.Input.Key.Space,true),"Keyboard repeat filtering blocks ordinary navigation or typing.");for(int i=0;i<1000;i++)Assert(DesktopShell.SuppressTabRepeat(System.Windows.Input.Key.Tab,true),"Held Tab repeat was not filtered.");
            capture.Start(time,22);for(int i=0;i<10;i++)capture.Observe(measured,captureControls,time.AddSeconds(1));var summary=capture.Build("private-name");Assert(summary.Contains("Distinct measured windows: 1") && !summary.Contains("private-device-address") && !summary.Contains("private-name"),"Report duplicates windows or leaks non-allowlisted text.");captureControls.Key=23;capture.Observe(measured,captureControls,time.AddSeconds(2));Assert(!capture.Active && capture.Build("Steady").Contains("Device changed during capture: Yes"),"Report did not stop on a device change.");
            capture.Start(time,22);captureControls.Key=22;capture.Observe(measured,captureControls,time.AddSeconds(61));Assert(!capture.Active,"Timed report exceeded its duration.");
            var source=new ComboBox{ItemsSource=new[]{"Auto","16","24","32"},SelectedIndex=0};var options=(StackPanel)AudioFormatChoices.Build(source,new[]{"Auto","16","24","32"},new[]{"Auto","16 bit","24 bit","32 bit"});var grid=(Grid)((Border)options.Children[1]).Child;
            ((RadioButton)grid.Children[3]).IsChecked=true;Assert(source.SelectedIndex==2,"Inline choices did not update the existing preference picker.");source.SelectedIndex=3;Assert(((RadioButton)grid.Children[4]).IsChecked==true,"Inline choices did not follow a service update.");source.IsEnabled=false;Assert(!grid.IsEnabled,"Unavailable formats remained interactive.");
            Console.WriteLine("Retargeting continuity, rapid reversals, long frames, mutable theme brushes and reduced-motion idle cleanup passed.");return 0;
        }catch(Exception error){Console.Error.WriteLine(error);File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"self-test-error.txt"),error.ToString());return 1;}
    }
}

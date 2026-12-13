using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

internal sealed class EqGraph:FrameworkElement {
    internal EqPreset Preset;
    internal int Selected;
    internal Action<int,double,double> Edit;
    bool dragging;
    double[] curve;
    StreamGeometry responseGeometry;
    Size responseSize;
    struct ResponseBand {
        internal bool Enabled;
        internal string Kind;
        internal double Frequency,Gain,Q;
    }
    ResponseBand[] responseBands;
    double responsePreamp;
    internal void RefreshCurve(){InvalidateVisual();}
    static bool SameNumber(double left,double right){return BitConverter.DoubleToInt64Bits(left)==BitConverter.DoubleToInt64Bits(right);}
    bool ResponseMatches(){
        if(responseBands==null || responseBands.Length!=Preset.Bands.Count || !SameNumber(responsePreamp,Preset.Preamp))return false;
        for(int i=0;i<responseBands.Length;i++){
            var cached=responseBands[i];var band=Preset.Bands[i];
            if(cached.Enabled!=band.Enabled || cached.Kind!=band.Kind || !SameNumber(cached.Frequency,band.Frequency) || !SameNumber(cached.Gain,band.Gain) || !SameNumber(cached.Q,band.Q))return false;
        }
        return true;
    }
    void RememberResponse(){
        if(responseBands==null || responseBands.Length!=Preset.Bands.Count)responseBands=new ResponseBand[Preset.Bands.Count];
        responsePreamp=Preset.Preamp;
        for(int i=0;i<responseBands.Length;i++){
            var band=Preset.Bands[i];
            responseBands[i]=new ResponseBand{Enabled=band.Enabled,Kind=band.Kind,Frequency=band.Frequency,Gain=band.Gain,Q=band.Q};
        }
    }
    internal EqGraph(){Height=210;ClipToBounds=true;Focusable=true;Cursor=Cursors.Cross;System.Windows.Automation.AutomationProperties.SetName(this,"Equalizer response graph. Select a filter below for numeric editing; arrow keys adjust the selected filter.");}
    static double X(double hz,double width){return Math.Log(hz/20)/Math.Log(1000)*width;}
    protected override void OnRender(DrawingContext dc){
        double width=ActualWidth,height=ActualHeight;if(width<1)return;dc.DrawRoundedRectangle(DesktopTheme.B("Surface"),null,new Rect(0,0,width,height),12,12);
        var grid=new Pen(DesktopTheme.B("Border"),.7);foreach(double hz in new[]{20,100,1000,10000,20000})dc.DrawLine(grid,new Point(X(hz,width),0),new Point(X(hz,width),height));foreach(int gain in new[]{-12,-6,0,6,12})dc.DrawLine(grid,new Point(0,height/2-gain*height/36),new Point(width,height/2-gain*height/36));
        foreach(double hz in new[]{20,100,1000,10000,20000}){string label=hz>=1000 ? (hz/1000).ToString("0",CultureInfo.InvariantCulture)+"k" : hz.ToString(CultureInfo.InvariantCulture);var text=new FormattedText(label,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),10,DesktopTheme.B("Muted"),VisualTreeHelper.GetDpi(this).PixelsPerDip);dc.DrawText(text,new Point(Math.Max(6,Math.Min(width-text.Width-6,X(hz,width))),height-18));}
        if(Preset==null)return;
        // Selection and theme changes repaint markers and colors without
        // recalculating an unchanged response. Snapshot values, not model aliases.
        if(curve==null || !ResponseMatches()){
            curve=Preset.Curve(401,48000);RememberResponse();responseGeometry=null;
        }
        var size=new Size(width,height);
        if(responseGeometry==null || responseSize!=size){
            var geometry=new StreamGeometry();
            using(var context=geometry.Open()){
                for(int i=0;i<=400;i++){
                    double response=curve[i];if(double.IsNaN(response) || double.IsInfinity(response))continue;
                    var point=new Point(width*i/400,height/2-Math.Max(-18,Math.Min(18,response))*height/36);
                    if(i==0)context.BeginFigure(point,false,false);else context.LineTo(point,true,false);
                }
            }
            geometry.Freeze();responseGeometry=geometry;responseSize=size;
        }
        dc.DrawGeometry(null,new Pen(DesktopTheme.B("Accent"),1.8),responseGeometry);
        for(int i=0;i<Preset.Bands.Count;i++){var band=Preset.Bands[i];var point=new Point(X(band.Frequency,width),height/2-band.Gain*height/36);dc.DrawEllipse(DesktopTheme.B(i==Selected ? "Accent" : "Muted"),new Pen(DesktopTheme.B("Surface"),2),point,i==Selected ? 6 : 4,i==Selected ? 6 : 4);}
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){base.OnMouseLeftButtonDown(e);if(Preset==null || Preset.Bands.Count==0)return;var p=e.GetPosition(this);double distance=double.MaxValue;int closest=Selected;for(int i=0;i<Preset.Bands.Count;i++){double dx=X(Preset.Bands[i].Frequency,ActualWidth)-p.X,dy=ActualHeight/2-Preset.Bands[i].Gain*ActualHeight/36-p.Y,d=dx*dx+dy*dy;if(d<distance){distance=d;closest=i;}}if(distance>225)return;Selected=closest;dragging=CaptureMouse();Focus();UpdatePoint(p);e.Handled=true;}
    protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(dragging && e.LeftButton==MouseButtonState.Pressed)UpdatePoint(e.GetPosition(this));}
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){base.OnMouseLeftButtonUp(e);dragging=false;ReleaseMouseCapture();}
    protected override void OnLostMouseCapture(MouseEventArgs e){dragging=false;base.OnLostMouseCapture(e);}
    protected override void OnKeyDown(KeyEventArgs e){
        base.OnKeyDown(e);if(Preset==null || Selected<0 || Selected>=Preset.Bands.Count || Edit==null)return;
        var band=Preset.Bands[Selected];double hz=band.Frequency,db=band.Gain;
        if(e.Key==Key.Left)hz/=1.02;else if(e.Key==Key.Right)hz*=1.02;else if(e.Key==Key.Up)db+=.1;else if(e.Key==Key.Down)db-=.1;else return;
        Edit(Selected,Math.Max(20,Math.Min(20000,hz)),Math.Max(-18,Math.Min(18,db)));e.Handled=true;
    }
    void UpdatePoint(Point p){if(Edit==null || ActualWidth<=0)return;double hz=Math.Max(20,Math.Min(20000,20*Math.Pow(1000,p.X/ActualWidth))),gain=Math.Max(-18,Math.Min(18,(ActualHeight/2-p.Y)*36/ActualHeight));Edit(Selected,hz,gain);InvalidateVisual();}
}

internal sealed class EqualizerEditor {
    internal readonly StackPanel View=new StackPanel();
    EqPreset preset=EqPreset.Flat(),alternate;
    readonly EqGraph graph=new EqGraph();readonly ListBox bands=new ListBox{Height=110};
    readonly TextBox frequency=new TextBox(),gain=new TextBox(),q=new TextBox(),preamp=new TextBox();
    readonly ComboBox kind=new ComboBox{ItemsSource=new[]{"Peak","Low shelf","High shelf","High pass","Low pass"}};
    readonly CheckBox enabled=new CheckBox{Content="Filter enabled"};readonly TextBlock status=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,12,0,0)};
    readonly System.Collections.Generic.Stack<EqPreset> history=new System.Collections.Generic.Stack<EqPreset>();bool painting,dragSaved;
    readonly Window owner;
    readonly Border viewTrack,viewIndicator;
    static readonly Style ViewChoice=(Style)System.Windows.Markup.XamlReader.Parse(@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='RadioButton'>
 <Setter Property='Foreground' Value='{DynamicResource Muted}'/><Setter Property='Cursor' Value='Hand'/>
 <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
  <Border Background='Transparent' CornerRadius='16' Padding='10,5'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
 </ControlTemplate></Setter.Value></Setter>
 <Style.Triggers><Trigger Property='IsChecked' Value='True'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='FontWeight' Value='Medium'/></Trigger></Style.Triggers>
</Style>");
    readonly EqualizerSliders sliderView=new EqualizerSliders();
    readonly CheckBox snapFaders=new CheckBox{Content="Fader snapping · 0.5 dB",Margin=new Thickness(0,0,0,10),FontSize=12,ToolTip="Snap fader dragging to half-decibel steps. Typed values keep 0.1 dB precision."};
    readonly System.Collections.Generic.Stack<EqPreset> future=new System.Collections.Generic.Stack<EqPreset>();
    readonly WrapPanel liveActions=new WrapPanel{Margin=new Thickness(0,10,0,14)};
    readonly CheckBox autoHeadroom=new CheckBox{Content="Apply safe headroom",IsChecked=true,VerticalAlignment=VerticalAlignment.Center};
    bool liveBusy;
    readonly CheckBox eqPower=new CheckBox{Content="EQ",Margin=new Thickness(0,0,14,7),VerticalAlignment=VerticalAlignment.Center};
    bool syncingPower,confirmedPower;
    void SyncPower(bool value){confirmedPower=value;syncingPower=true;try{eqPower.IsChecked=value;}finally{syncingPower=false;}}
    internal EqualizerEditor(Window owner){
        this.owner=owner;
        View.Children.Add(new TextBlock{Text="Equalizer",FontSize=23});
        System.Windows.Automation.AutomationProperties.SetName(eqPower,"Equalizer on or off");
        eqPower.Checked+=async(s,e)=>{if(!syncingPower)await SendLive(true,false);};
        eqPower.Unchecked+=async(s,e)=>{if(!syncingPower)await SendLive(false,false);};
        eqPower.Content="EQ";eqPower.Margin=new Thickness(0,16,0,2);eqPower.HorizontalAlignment=HorizontalAlignment.Left;
        View.Children.Add(eqPower);
        LiveButton("Apply curve",()=>SendLive(true,false));LiveButton("Read from service",()=>SendLive(false,true));
        View.Loaded+=async(s,e)=>{DesktopShell.AttachDisclosures(View);await SendLive(false,true);};
        var views=new Grid{Width=180,Height=32,HorizontalAlignment=HorizontalAlignment.Left};
        views.ColumnDefinitions.Add(new ColumnDefinition());views.ColumnDefinitions.Add(new ColumnDefinition());
        var indicator=new Border{CornerRadius=new CornerRadius(16),HorizontalAlignment=HorizontalAlignment.Left,IsHitTestVisible=false,Margin=new Thickness(0,2,0,2)};
        viewIndicator=indicator;
        Grid.SetColumnSpan(indicator,2);views.Children.Add(indicator);
        string viewGroup="eq-view-"+Guid.NewGuid().ToString("N");
        var graphChoice=new RadioButton{Content="Graph",Style=ViewChoice,GroupName=viewGroup,IsChecked=true,Margin=new Thickness(2)};
        var slidersChoice=new RadioButton{Content="Sliders",Style=ViewChoice,GroupName=viewGroup,Margin=new Thickness(2)};
        Grid.SetColumn(slidersChoice,1);views.Children.Add(graphChoice);views.Children.Add(slidersChoice);
        new SelectionMotion(views,indicator,new[]{graphChoice,slidersChoice});
        viewTrack=new Border{Child=views,CornerRadius=new CornerRadius(18),Padding=new Thickness(2),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,14,0,12)};
        View.Children.Add(viewTrack);PaintViewTheme();
        graphChoice.Checked+=(s,e)=>ShowView(false);
        slidersChoice.Checked+=(s,e)=>ShowView(true);
        sliderView.View.Visibility=Visibility.Collapsed;
        sliderView.Edit=(index,db)=>{if(!dragSaved){Remember();dragSaved=true;}preset.Bands[index].Gain=db;bands.SelectedIndex=index;Paint(false);};
        sliderView.EndEdit=()=>{dragSaved=false;RefreshList();};
        sliderView.Select=index=>{bands.SelectedIndex=index;};
        snapFaders.Checked+=(s,e)=>sliderView.Snap=true;snapFaders.Unchecked+=(s,e)=>sliderView.Snap=false;
        snapFaders.Visibility=Visibility.Visible;
        graph.Preset=preset;View.Children.Add(graph);View.Children.Add(sliderView.View);View.Children.Add(new TextBlock{Text="20 Hz to 20 kHz · 48 kHz response preview · ±18 dB",FontSize=10,Foreground=DesktopTheme.B("Muted"),Margin=new Thickness(0,6,0,14)});
        graph.Edit=(index,hz,db)=>{if(!dragSaved){Remember();dragSaved=true;}preset.Bands[index].Frequency=Math.Round(hz,1);preset.Bands[index].Gain=preset.Bands[index].Kind=="HPQ" || preset.Bands[index].Kind=="LPQ" ? 0 : Math.Round(db,1);bands.SelectedIndex=index;Paint(false);};graph.LostMouseCapture+=(s,e)=>{dragSaved=false;RefreshList();};graph.KeyUp+=(s,e)=>{dragSaved=false;RefreshList();};
        var actions=new WrapPanel();Add(actions,"Add filter",()=>{if(preset.Bands.Count>=20){status.Text="The 20-filter limit has been reached.";return;}Remember();preset.Bands.Add(new EqBand());RefreshList();bands.SelectedIndex=preset.Bands.Count-1;});Add(actions,"Remove",()=>{int index=bands.SelectedIndex;if(index<0)return;Remember();preset.Bands.RemoveAt(index);RefreshList();});Add(actions,"Undo",()=>{if(history.Count>0){future.Push(preset.Copy());preset=history.Pop();RefreshList();}});Add(actions,"Redo",()=>{if(future.Count>0){history.Push(preset.Copy());preset=future.Pop();RefreshList();}});Add(actions,"Duplicate filter",()=>{int index=bands.SelectedIndex;if(index<0 || preset.Bands.Count>=20)return;Remember();preset.Bands.Insert(index+1,preset.Bands[index].Copy());RefreshList();bands.SelectedIndex=index+1;});Add(actions,"Reset filter",()=>{int index=bands.SelectedIndex;if(index<0)return;Remember();preset.Bands[index].Gain=0;preset.Bands[index].Q=1;preset.Bands[index].Enabled=true;RefreshList();});Add(actions,"A/B curve",()=>{if(alternate==null){alternate=preset.Copy();status.Text="Curve A saved. Make edits, then click again to compare the response graph.";}else{var swap=preset;preset=alternate;alternate=swap;RefreshList();status.Text="Compared curves in the editor. Live playback is unchanged.";}});Add(actions,"Flat",()=>{Remember();preset=EqPreset.Flat();RefreshList();});View.Children.Add(actions);
        bands.Background=DesktopTheme.B("Surface");bands.Foreground=DesktopTheme.B("Text");bands.BorderBrush=DesktopTheme.B("Border");bands.Margin=new Thickness(0,14,0,12);bands.SelectionChanged+=(s,e)=>Paint(false);System.Windows.Automation.AutomationProperties.SetName(bands,"Equalizer filters");View.Children.Add(bands);
        var fields=new Grid();for(int i=0;i<4;i++)fields.ColumnDefinitions.Add(new ColumnDefinition());Field(fields,0,"Frequency · Hz",frequency);Field(fields,1,"Gain · dB",gain);Field(fields,2,"Q",q);Field(fields,3,"Preamp · dB",preamp);View.Children.Add(fields);
        var controls=new Grid{Margin=new Thickness(0,12,0,0)};controls.ColumnDefinitions.Add(new ColumnDefinition());controls.ColumnDefinitions.Add(new ColumnDefinition());controls.Children.Add(kind);Grid.SetColumn(enabled,1);enabled.Margin=new Thickness(16,0,0,0);enabled.VerticalAlignment=VerticalAlignment.Center;controls.Children.Add(enabled);View.Children.Add(controls);
        var apply=new WrapPanel{Margin=new Thickness(0,12,0,0)};Add(apply,"Update filter",Commit);Add(apply,"Calculate headroom",()=>{try{var edited=ReadFields();double headroom=edited.SuggestedPreampAllRates();Remember();preset=edited;preset.Preamp=headroom;Paint(false);status.Text="Preamp includes 1 dB margin above the sampled response peak. This is an estimate, not a true-peak limiter.";}catch(FormatException error){status.Text=error.Message;}});View.Children.Add(apply);
        foreach(var input in new[]{frequency,gain,q,preamp})input.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){Commit();e.Handled=true;}};
        kind.SelectionChanged+=(s,e)=>{if(!painting)Commit();};enabled.Click+=(s,e)=>Commit();
        var files=new WrapPanel{Margin=new Thickness(0,14,0,0)};Add(files,"Import APO preset",()=>{var picker=new OpenFileDialog{Filter="Equalizer APO text|*.txt",CheckFileExists=true};if(picker.ShowDialog(owner)!=true)return;try{string text;using(var reader=new StreamReader(picker.FileName)){var buffer=new char[65537];int count=0,read;while(count<buffer.Length && (read=reader.Read(buffer,count,buffer.Length-count))>0)count+=read;if(count>65536)throw new FormatException("Use a file smaller than 64 KB.");text=new string(buffer,0,count);}var loaded=EqPreset.Import(text);Remember();preset=loaded;RefreshList();status.Text="Imported into the editor. No system configuration was changed.";}catch(Exception error){if(!(error is IOException || error is UnauthorizedAccessException || error is FormatException))throw;status.Text=error is FormatException ? error.Message : "Could not read the preset.";}});
        Add(files,"Export APO preset",()=>{var picker=new SaveFileDialog{FileName="ecifircas-equalizer.txt",Filter="Equalizer APO text|*.txt",OverwritePrompt=true};if(picker.ShowDialog(owner)!=true)return;try{File.WriteAllText(picker.FileName,preset.Export(),new System.Text.UTF8Encoding(false));status.Text="Saved. Load this file in Equalizer APO on the intended output device, then verify with a small preamp change. Avoid applying the same EQ twice.";}catch(Exception error){if(!(error is IOException || error is UnauthorizedAccessException || error is FormatException))throw;status.Text="Could not export the preset. Check values and choose a writable folder.";}});View.Children.Add(files);
        View.Children.Remove(files);
        var detailsBody=new StackPanel();detailsBody.Children.Add(snapFaders);
        foreach(UIElement item in new UIElement[]{actions,bands,fields,controls,apply}){View.Children.Remove(item);detailsBody.Children.Add(item);}
        View.Children.Add(new Expander{Header="Filter details",ToolTip="Edit frequency, gain, Q and filter type. Add, duplicate, reset or undo filters here.",Content=Surface(detailsBody),Margin=new Thickness(0,12,0,0)});
        var playback=new StackPanel();playback.Children.Add(Caption("Playback","Apply curve sends your current edits to playback. Read from service replaces the editor with the currently active EQ settings."));
        playback.Children.Add(liveActions);
        var headroomRow=new StackPanel{Orientation=Orientation.Horizontal};headroomRow.Children.Add(autoHeadroom);headroomRow.Children.Add(Help("Lowers the preamp when overlapping boosts could clip. It uses a sampled response estimate with 1 dB of margin. It is not a true-peak limiter."));
        playback.Children.Add(headroomRow);playback.Children.Add(status);
        var playbackSurface=Surface(playback);playbackSurface.Margin=new Thickness(0,18,0,0);View.Children.Add(playbackSurface);
        View.Children.Add(new Expander{Header="Presets and Equalizer APO",Content=files,Margin=new Thickness(0,16,0,0)});
        DesktopTheme.Changed+=ThemeChanged;owner.Closed+=(s,e)=>DesktopTheme.Changed-=ThemeChanged;RefreshList();
    }
    void ShowView(bool sliders){
        dragSaved=false;

        graph.Visibility=sliders ? Visibility.Collapsed : Visibility.Visible;
        sliderView.View.Visibility=sliders ? Visibility.Visible : Visibility.Collapsed;
        var visible=sliders ? (FrameworkElement)sliderView.View : graph;
        var hidden=sliders ? (FrameworkElement)graph : sliderView.View;
        // Only the active view participates in layout and input. A short opacity
        // transition avoids overlapping interactive copies when switching rapidly.
        DesktopMotion.To(hidden,UIElement.OpacityProperty,0);
        DesktopMotion.To(visible,UIElement.OpacityProperty,1);
    }
    void PaintViewTheme(){
        viewTrack.Background=DesktopTheme.B("Raised");
        viewIndicator.Background=DesktopTheme.B("Selected");
    }
    static Border Surface(UIElement content){var card=new Border{Child=content,CornerRadius=new CornerRadius(14),Padding=new Thickness(16)};card.SetResourceReference(Border.BackgroundProperty,"Surface");return card;}
    static StackPanel Caption(string title,string help){var row=new StackPanel{Orientation=Orientation.Horizontal};row.Children.Add(new TextBlock{Text=title,FontSize=13,FontWeight=FontWeights.Medium,VerticalAlignment=VerticalAlignment.Center});row.Children.Add(Help(help));return row;}
    static Button Help(string text){
        var tip=new ToolTip{Content=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,MaxWidth=290},Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom};
        var button=new Button{Content="?",Width=16,Height=16,Padding=new Thickness(0),Margin=new Thickness(6,0,0,0),FontSize=10,VerticalAlignment=VerticalAlignment.Center,ToolTip=tip};
        button.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border CornerRadius='8' Background='Transparent' BorderBrush='{DynamicResource Muted}' BorderThickness='.7'><TextBlock Text='?' FontSize='10' Foreground='{DynamicResource Muted}' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></ControlTemplate>");
        System.Windows.Automation.AutomationProperties.SetName(button,"Help. "+text);
        button.Click+=(s,e)=>{tip.PlacementTarget=button;tip.IsOpen=!tip.IsOpen;};
        return button;
    }
    void ThemeChanged(){PaintViewTheme();graph.InvalidateVisual();}
    void Remember(){future.Clear();if(history.Count>=32){var values=history.ToArray();history.Clear();for(int i=30;i>=0;i--)history.Push(values[i]);}history.Push(preset.Copy());}
    static void Add(Panel panel,string text,Action action){var button=new Button{Content=text,Margin=new Thickness(0,0,7,7),Padding=new Thickness(10,7,10,7),FontSize=12};button.Click+=(s,e)=>action();panel.Children.Add(button);}
    static void Field(Grid row,int column,string label,TextBox input){var stack=new StackPanel{Margin=new Thickness(0,0,column==3 ? 0 : 10,0)};stack.Children.Add(new TextBlock{Text=label,FontSize=11,Margin=new Thickness(0,0,0,7)});input.Padding=new Thickness(8);input.Background=DesktopTheme.B("Surface");input.Foreground=DesktopTheme.B("Text");input.BorderBrush=DesktopTheme.B("Border");System.Windows.Automation.AutomationProperties.SetName(input,label);stack.Children.Add(input);Grid.SetColumn(stack,column);row.Children.Add(stack);}
    void RefreshList(){int index=bands.SelectedIndex;painting=true;try{bands.Items.Clear();for(int i=0;i<preset.Bands.Count;i++){var b=preset.Bands[i];bands.Items.Add((i+1)+"   "+b.Kind+"   "+b.Frequency.ToString("0.#",CultureInfo.InvariantCulture)+" Hz   "+b.Gain.ToString("+0.0;-0.0;0.0",CultureInfo.InvariantCulture)+" dB   Q "+b.Q.ToString("0.##",CultureInfo.InvariantCulture)+(b.Enabled ? "" : "   off"));}bands.SelectedIndex=preset.Bands.Count==0 ? -1 : Math.Max(0,Math.Min(index,preset.Bands.Count-1));}finally{painting=false;}Paint(false);}
    void Paint(bool unused){painting=true;try{int index=bands.SelectedIndex;var b=index>=0 && index<preset.Bands.Count ? preset.Bands[index] : null;frequency.Text=b==null ? "" : b.Frequency.ToString("0.#",CultureInfo.InvariantCulture);gain.Text=b==null ? "" : b.Gain.ToString("0.#",CultureInfo.InvariantCulture);q.Text=b==null ? "" : b.Q.ToString("0.##",CultureInfo.InvariantCulture);preamp.Text=preset.Preamp.ToString("0.#",CultureInfo.InvariantCulture);kind.SelectedIndex=b==null ? -1 : Array.IndexOf(new[]{"PK","LSC","HSC","HPQ","LPQ"},b.Kind);enabled.IsChecked=b!=null && b.Enabled;frequency.IsEnabled=q.IsEnabled=kind.IsEnabled=enabled.IsEnabled=b!=null;gain.IsEnabled=b!=null && b.Kind!="HPQ" && b.Kind!="LPQ";graph.Preset=preset;graph.Selected=index;graph.RefreshCurve();sliderView.Paint(preset,index);}finally{painting=false;}}
    EqPreset ReadFields(){var next=preset.Copy();next.Preamp=Parse(preamp.Text);int index=bands.SelectedIndex;if(index>=0){var b=next.Bands[index];b.Frequency=Parse(frequency.Text);b.Gain=Parse(gain.Text);b.Q=Parse(q.Text);b.Kind=new[]{"PK","LSC","HSC","HPQ","LPQ"}[Math.Max(0,kind.SelectedIndex)];b.Enabled=enabled.IsChecked==true;}next.Validate();return next;}
    void Commit(){if(painting)return;try{var next=ReadFields();Remember();preset=next;RefreshList();status.Text="Curve updated. Apply it to playback or export an APO preset.";}catch(FormatException error){status.Text=error.Message;}}
    void LiveButton(string label,Func<System.Threading.Tasks.Task> action){var button=new Button{Content=label,Padding=new Thickness(10,7,10,7),FontSize=12,Margin=new Thickness(0,0,7,7)};button.Click+=async(s,e)=>await action();liveActions.Children.Add(button);}
    async System.Threading.Tasks.Task SendLive(bool apply,bool read){
        var alternateTransport=owner.Resources["EqualizerExchange"] as Func<EqPreset,bool,bool,System.Threading.Tasks.Task<EqReply>>;
        if(alternateTransport!=null){
            if(liveBusy)return;
            try{
                var next=apply ? ReadFields() : preset.Copy();
                if(apply && autoHeadroom.IsChecked==true)next.Preamp=Math.Min(next.Preamp,next.SuggestedPreampAllRates());
                liveBusy=true;liveActions.IsEnabled=false;eqPower.IsEnabled=false;
                var result=await alternateTransport(next,apply,read);
                if(!result.Available){status.Text=result.Error;return;}
                if(read || apply){Remember();preset=result.Preset.Copy();RefreshList();}
                SyncPower(result.Enabled);
                status.Text=result.Enabled ? "EQ is on. Changes crossfade over 30 ms." : "EQ is off. Your curve is saved.";
            }catch(FormatException error){status.Text=error.Message;}
            finally{SyncPower(confirmedPower);liveBusy=false;liveActions.IsEnabled=true;eqPower.IsEnabled=true;}
            return;
        }
        if(liveBusy)return;if(DesktopShell.Demo){SyncPower(confirmedPower);status.Text="Live EQ is unavailable in the device-free preview. Open the live build with the updated playback service.";return;}
        var source=owner.Resources["EqualizerControls"] as Func<PlaybackControlReply>;var controls=source==null ? null : source();if(controls==null || !controls.Available || controls.Key==0){SyncPower(confirmedPower);status.Text="Connect your configured headphones before changing live EQ.";return;}ulong key=controls.Key;
        try{
            var next=apply ? ReadFields() : preset.Copy();if(apply && autoHeadroom.IsChecked==true)next.Preamp=Math.Min(next.Preamp,next.SuggestedPreampAllRates());
            liveBusy=true;liveActions.IsEnabled=false;eqPower.IsEnabled=false;status.Text="Checking the playback service…";
            var reply=await EqualizerControlClient.Exchange(key,read || !apply ? null : next,apply);
            if(source().Key!=key){status.Text="The selected headphones changed. No further EQ request was sent.";return;}
            if(!reply.Available){status.Text=reply.Error;return;}
            if(!read && !apply){reply=await EqualizerControlClient.Exchange(key,reply.Preset,false);if(!reply.Available){status.Text=reply.Error;return;}}
            if(read || apply){Remember();preset=reply.Preset.Copy();RefreshList();}
            SyncPower(reply.Enabled);
            status.Text=reply.Enabled ? "EQ is on. Changes crossfade over 30 ms." : "EQ is off. Your curve is saved.";
        }catch(FormatException error){status.Text=error.Message;}
        finally{SyncPower(confirmedPower);liveBusy=false;liveActions.IsEnabled=true;eqPower.IsEnabled=true;}
    }
    static double Parse(string text){double number;if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out number) || double.IsInfinity(number) || double.IsNaN(number))throw new FormatException("Enter a valid number. Use a dot for decimals.");return number;}
}

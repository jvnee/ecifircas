using System;
using System.Globalization;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Controls.Primitives;

internal sealed class NoiseSnapshot {
    internal string Key,Error;
    internal bool Available;
    internal int Mode;
}

// Timed actions belong to one confirmed connection and never follow another device.
internal sealed class NoiseControlPanel : IDisposable {
    internal readonly StackPanel View=new StackPanel();
    readonly Func<NoiseSnapshot> read;
    readonly Func<int?,Task<NoiseSnapshot>> exchange;
    readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(1)};
    readonly TextBlock status=Label("Check compatibility to connect your headphone controls.");
    readonly TextBlock activity=Label("No timer running.");
    readonly ComboBox duration=new ComboBox{ItemsSource=new[]{"30 seconds","1 minute","5 minutes","15 minutes"},SelectedIndex=1,Width=150};
    readonly ComboBox temporaryMode=Modes();
    readonly ComboBox days=new ComboBox{ItemsSource=new[]{"Every day","Weekdays","Weekends"},SelectedIndex=0,Width=160,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,12)};
    readonly TextBlock favoriteStatus=Label("No favorite saved in this session.");
    readonly TextBlock history=Label("No mode changes confirmed in this app session.");
    readonly Queue<string> changes=new Queue<string>();
    readonly ComboBox firstMode=Modes(),secondMode=Modes();
    readonly TextBox firstTime=new TextBox{Text="09:00",Width=85},secondTime=new TextBox{Text="18:00",Width=85};
    readonly Button temporary=new Button{Content="Start timer"};
    readonly CheckBox schedule=new CheckBox{Content="Enable daily schedule"};
    readonly Button[] modes=new Button[3];
    readonly TextBlock modeTitle=SettingsSurface.Title("Headphone modes",22);
    readonly SettingsDurationDial dial=new SettingsDurationDial();
    readonly List<RadioButton> durationButtons=new List<RadioButton>();
    readonly Grid modeTrack=new Grid();
    readonly Border modeHighlight=new Border{Background=DesktopTheme.B("Surface"),CornerRadius=new CornerRadius(10),HorizontalAlignment=HorizontalAlignment.Left,IsHitTestVisible=false,Margin=new Thickness(0,4,0,4)};
    string key;
    DateTime restoreAt,previousTick;
    DateTime startDay,endDay;
    int restoreMode;
    int activeTemporaryMode=2;
    int? savedMode;
    string savedKey;
    TimeSpan start,end;
    int startMode,endMode;
    bool busy,disposed,painting;
    bool hasRestore {get{return restoreAt!=DateTime.MinValue;}}

    internal NoiseControlPanel(Func<NoiseSnapshot> read,Func<int?,Task<NoiseSnapshot>> exchange){
        this.read=read;this.exchange=exchange;
        System.Windows.Automation.AutomationProperties.SetName(duration,"Timed noise control duration");
        System.Windows.Automation.AutomationProperties.SetName(temporaryMode,"Timed noise control mode");
        System.Windows.Automation.AutomationProperties.SetName(firstTime,"First daily action time in 24-hour HH:mm format");
        System.Windows.Automation.AutomationProperties.SetName(secondTime,"Second daily action time in 24-hour HH:mm format");
        System.Windows.Automation.AutomationProperties.SetName(firstMode,"First scheduled mode");
        System.Windows.Automation.AutomationProperties.SetName(secondMode,"Second scheduled mode");
        System.Windows.Automation.AutomationProperties.SetName(days,"Schedule days");
        foreach(var time in new[]{firstTime,secondTime}){time.Padding=new Thickness(10,8,10,8);time.Margin=new Thickness(0,0,0,10);time.VerticalAlignment=VerticalAlignment.Top;time.ToolTip="24-hour local time, HH:mm";}
        duration.Margin=new Thickness(0,0,10,10);duration.VerticalAlignment=VerticalAlignment.Top;
        foreach(var button in new[]{temporary}){button.Padding=new Thickness(12,8,12,8);button.Margin=new Thickness(0,0,8,10);button.VerticalAlignment=VerticalAlignment.Top;}
        View.Children.Add(SettingsSurface.Title("Noise control",25));
        View.Children.Add(Label("Set a mode or use a timer."));
        var live=new StackPanel();
        live.Children.Add(SettingsSurface.Eyebrow("HEADPHONE CONTROLS"));live.Children.Add(modeTitle);
        status.Margin=new Thickness(0,8,0,18);live.Children.Add(status);
        Grid.SetColumnSpan(modeHighlight,3);modeTrack.Children.Add(modeHighlight);
        for(int i=0;i<3;i++){modeTrack.ColumnDefinitions.Add(new ColumnDefinition());int mode=i;modes[i]=Add(modeTrack,new[]{"Off","ANC","Ambient"}[i],async()=>{Cancel("Timed actions canceled by a manual mode change.");await Run(mode);});Grid.SetColumn(modes[i],i);modes[i].Style=SettingsSurface.ModeStyle;modes[i].Margin=new Thickness(4);modes[i].MinHeight=44;modes[i].Content=ModeContent(mode);System.Windows.Automation.AutomationProperties.SetName(modes[i],new[]{"Noise control off","Noise cancelling","Ambient sound"}[mode]);}
        modeTrack.SizeChanged+=(s,e)=>UpdateModeHighlight(true);
        live.Children.Add(new Border{Child=modeTrack,Background=DesktopTheme.B("Raised"),CornerRadius=new CornerRadius(14),Margin=new Thickness(0,0,0,14)});
        var check=new WrapPanel();var checkButton=Add(check,"Check compatibility",async()=>await Run(null));checkButton.Style=SettingsSurface.QuietButtonStyle;checkButton.FontSize=11;checkButton.Padding=new Thickness(0,4,0,4);checkButton.Margin=new Thickness(0);live.Children.Add(check);
        View.Children.Add(SettingsSurface.Surface(live,true));
        var timed=new StackPanel();
        timed.Children.Add(SettingsSurface.Title("Temporary mode",18));
        timed.Children.Add(Label("Return to your previous mode when the timer ends."));
        duration.ItemsSource=new[]{"30 seconds","1 minute","5 minutes","10 minutes","15 minutes","25 minutes","1 hour"};duration.SelectedIndex=1;
        temporaryMode.SelectedIndex=2;temporaryMode.Margin=new Thickness(0,0,10,10);temporary.Content="Start timer";
        var timerLayout=new Grid{Margin=new Thickness(0,2,0,12)};
        timerLayout.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(174)});timerLayout.ColumnDefinitions.Add(new ColumnDefinition());
        dial.Value=duration.SelectedIndex;dial.ValueChanged+=(s,e)=>{duration.SelectedIndex=(int)dial.Value;};
        timerLayout.Children.Add(dial);
        var timerOptions=new StackPanel{Margin=new Thickness(18,8,0,0),VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(timerOptions,1);
        timerOptions.Children.Add(SettingsSurface.Eyebrow("TEMPORARY MODE"));
        temporaryMode.Width=Double.NaN;temporaryMode.HorizontalAlignment=HorizontalAlignment.Stretch;temporaryMode.Margin=new Thickness(0,8,0,14);timerOptions.Children.Add(temporaryMode);
        var presets=new Grid();var durationFields=new RadioButton[7];
        var selection=new Border{Background=DesktopTheme.B("Surface"),CornerRadius=new CornerRadius(9),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,2,0,2),IsHitTestVisible=false};Grid.SetColumnSpan(selection,7);presets.Children.Add(selection);
        string group="noise-duration-"+GetHashCode();string[] numbers={"30","1","5","10","15","25","1"},units={"sec","min","min","min","min","min","hr"};
        for(int i=0;i<numbers.Length;i++){int choice=i;presets.ColumnDefinitions.Add(new ColumnDefinition());var caption=new StackPanel();caption.Children.Add(new TextBlock{Text=numbers[i],FontSize=14,FontWeight=FontWeights.Medium,HorizontalAlignment=HorizontalAlignment.Center});caption.Children.Add(new TextBlock{Text=units[i],FontSize=9,Foreground=DesktopTheme.B("Muted"),HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,3,0,0)});
            var field=new RadioButton{Content=caption,GroupName=group,Style=PlaybackPanel.ChoiceStyle,Padding=new Thickness(2,8,2,8)};System.Windows.Automation.AutomationProperties.SetName(field,new[]{"30 seconds","1 minute","5 minutes","10 minutes","15 minutes","25 minutes","1 hour"}[i]);field.Checked+=(s,e)=>{duration.SelectedIndex=choice;};durationButtons.Add(field);durationFields[i]=field;Grid.SetColumn(field,i);presets.Children.Add(field);}
        new SelectionMotion(presets,selection,durationFields);
        var rail=new Border{Child=presets,CornerRadius=new CornerRadius(12),Padding=new Thickness(3),Margin=new Thickness(0,0,0,6)};rail.SetResourceReference(Border.BackgroundProperty,"ControlSurface");timerOptions.Children.Add(rail);timerLayout.Children.Add(timerOptions);timed.Children.Add(timerLayout);
        duration.SelectionChanged+=(s,e)=>{if(duration.SelectedIndex<0)return;dial.Value=duration.SelectedIndex;durationButtons[duration.SelectedIndex].IsChecked=true;};durationButtons[duration.SelectedIndex].IsChecked=true;
        temporary.MinWidth=128;temporary.MinHeight=40;temporary.HorizontalAlignment=HorizontalAlignment.Left;temporary.Margin=new Thickness(0);SettingsSurface.Primary(temporary);timed.Children.Add(temporary);
        activity.Margin=new Thickness(0,12,0,0);timed.Children.Add(activity);
        temporary.Click+=async(s,e)=>{
            if(busy)return;
            if(hasRestore){await StopTimer();return;}
            Cancel("Preparing timed noise control.");
            var before=await Run(null);
            if(before==null || !before.Available)return;
            string identity=before.Key;int original=before.Mode;
            int target=temporaryMode.SelectedIndex;if(target<0 || target>2)return;
            var confirmed=await Run(target);
            if(confirmed==null || !confirmed.Available || confirmed.Key!=identity || confirmed.Mode!=target)return;
            activeTemporaryMode=target;
            key=identity;restoreMode=original;
            restoreAt=DateTime.UtcNow.AddSeconds(new[]{30,60,300,600,900,1500,3600}[Math.Max(0,duration.SelectedIndex)]);
            previousTick=DateTime.Now;timer.Start();Paint();
        };
        View.Children.Add(SettingsSurface.Surface(timed,false));
        var favorite=new StackPanel();favorite.Children.Add(Label("Save the current confirmed mode for quick access on this connection."));
        var favoriteActions=new WrapPanel();favorite.Children.Add(favoriteStatus);
        var saveFavorite=Add(favoriteActions,"Save current mode",async()=>{var current=await Run(null);if(current!=null && current.Available){savedMode=current.Mode;savedKey=current.Key;favoriteStatus.Text="Saved "+new[]{"Off","ANC","Ambient"}[current.Mode]+" for this connection.";}});
        saveFavorite.Style=SettingsSurface.QuietButtonStyle;saveFavorite.Margin=new Thickness(0,4,18,0);
        Add(favoriteActions,"Use saved mode",async()=>{var current=read();if(!savedMode.HasValue || current==null || current.Key!=savedKey){activity.Text="Save a mode on the current connection first.";return;}Cancel("Using the saved mode.");await Run(savedMode.Value);});
        favorite.Children.Add(favoriteActions);View.Children.Add(SettingsSurface.Disclosure("Favorite mode","Save a mode for this connection",favorite));
        var daily=new StackPanel();daily.Children.Add(Label("Daily rules run during this app session, including tray mode. Missed actions during sleep or disconnection are skipped. Check compatibility before arming."));
        firstMode.Margin=secondMode.Margin=new Thickness(10,0,0,10);
        var first=SettingsSurface.ScheduleRow("First change",firstTime,firstMode);
        var second=SettingsSurface.ScheduleRow("Second change",secondTime,secondMode);
        days.Width=Double.NaN;days.HorizontalAlignment=HorizontalAlignment.Stretch;
        daily.Children.Add(days);daily.Children.Add(first);daily.Children.Add(second);schedule.Margin=new Thickness(0,14,0,8);daily.Children.Add(schedule);
        firstMode.SelectedIndex=1;secondMode.SelectedIndex=2;
        schedule.Checked+=async(s,e)=>{
            if(painting)return;
            TimeSpan a,b;
            if(!TimeSpan.TryParseExact(firstTime.Text,"hh\\:mm",CultureInfo.InvariantCulture,out a) || !TimeSpan.TryParseExact(secondTime.Text,"hh\\:mm",CultureInfo.InvariantCulture,out b) || a==b){Cancel("Use two different times in 24-hour HH:mm format.");return;}
            var confirmed=await Run(null);
            if(confirmed==null || !confirmed.Available){Cancel("The schedule needs confirmed headphone controls.");return;}
            key=confirmed.Key;start=a;end=b;startMode=firstMode.SelectedIndex;endMode=secondMode.SelectedIndex;startDay=endDay=DateTime.MinValue;
            previousTick=DateTime.Now;timer.Start();Paint();
        };
        schedule.Unchecked+=(s,e)=>{if(!painting){if(!hasRestore)timer.Stop();Paint();}};
        foreach(var field in new[]{firstTime,secondTime})field.TextChanged+=(s,e)=>{if(!painting && schedule.IsChecked==true)Cancel("Schedule canceled. Enable it again to use the edited times.");};
        foreach(var field in new[]{firstMode,secondMode})field.SelectionChanged+=(s,e)=>{if(!painting && schedule.IsChecked==true)Cancel("Schedule canceled. Enable it again to use the edited modes.");};
        days.SelectionChanged+=(s,e)=>{if(!painting && schedule.IsChecked==true)Cancel("Schedule canceled. Enable it again to use the selected days.");};
        View.Children.Add(SettingsSurface.Disclosure("Daily schedule","Two changes, on the days you choose",daily));
        View.Children.Add(SettingsSurface.Disclosure("Activity","Confirmed changes from this session",history));
        View.Children.Add(Label("Timers, favorites and schedules belong to this app session. Keep ecifircas running in the tray."));
        timer.Tick+=async(s,e)=>await Tick(DateTime.Now,DateTime.UtcNow);Paint();
    }
    async Task StopTimer(){
        if(busy || !hasRestore)return;
        var confirmed=await Run(null);
        if(confirmed==null || !confirmed.Available || confirmed.Key!=key || confirmed.Mode!=activeTemporaryMode){Cancel("Timer stopped. The current mode was retained because it changed or could not be confirmed.");return;}
        int original=restoreMode;restoreAt=DateTime.MinValue;
        var restored=await Run(original);
        if(schedule.IsChecked!=true)timer.Stop();
        activity.Text=restored!=null && restored.Available && restored.Mode==original ? "Timer stopped. Returned to "+new[]{"Off","ANC","Ambient"}[original]+"." : "Timer stopped. The previous mode could not be confirmed.";Paint();
    }
    static StackPanel ModeContent(int mode){
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        string[] paths={"M12 2V11M6 5A8 8 0 1 0 18 5","M5 9V15M9 5V19M13 2V22M17 6V18M21 10V14","M9 18C9 14 5 14 5 9A7 7 0 0 1 19 9C19 13 15 14 15 17A3 3 0 0 1 9 18M10 9A2 2 0 0 1 14 9C14 11 11 11 11 14"};
        row.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse(paths[mode]),Stroke=DesktopTheme.B("Text"),StrokeThickness=1.4,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Width=17,Height=17,Stretch=Stretch.Uniform,Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center});
        row.Children.Add(new TextBlock{Text=new[]{"Off","ANC","Ambient"}[mode],VerticalAlignment=VerticalAlignment.Center,FontSize=12});return row;
    }
    internal static bool Crossed(DateTime previous,DateTime now,TimeSpan time){
        if(now<=previous || now-previous>TimeSpan.FromMinutes(2))return false;
        DateTime due=now.Date+time;
        return due>previous && due<=now;
    }
    async Task Tick(DateTime local,DateTime utc){
        if(busy || disposed)return;
        var current=read();
        if(current==null || current.Key!=key || !current.Available){Cancel("Timed actions canceled because the confirmed connection is unavailable.");return;}
        if(hasRestore && current.Mode!=activeTemporaryMode){Cancel("Timed restore canceled because the headphone mode changed.");return;}
        int? due=null;
        if(hasRestore && utc>=restoreAt){
            var confirmed=await Run(null);
            if(confirmed==null || !confirmed.Available || confirmed.Key!=key || confirmed.Mode!=activeTemporaryMode){Cancel("The previous mode was not restored because the current connection or mode could not be confirmed.");return;}
            due=restoreMode;restoreAt=DateTime.MinValue;
        }
        bool weekend=local.DayOfWeek==DayOfWeek.Saturday || local.DayOfWeek==DayOfWeek.Sunday;
        if(schedule.IsChecked==true && (days.SelectedIndex==0 || (days.SelectedIndex==1 && !weekend) || (days.SelectedIndex==2 && weekend))){
            if(startDay!=local.Date && Crossed(previousTick,local,start)){due=startMode;startDay=local.Date;}
            if(endDay!=local.Date && Crossed(previousTick,local,end)){due=endMode;endDay=local.Date;}
        }
        previousTick=local;
        if(due.HasValue){restoreAt=DateTime.MinValue;var confirmed=await Run(due);if(confirmed==null || !confirmed.Available)Cancel("The timed mode change was not confirmed. Check headphone controls before rearming.");}
        if(!hasRestore && schedule.IsChecked!=true)timer.Stop();Paint();
    }
    async Task<NoiseSnapshot> Run(int? mode){
        if(busy || disposed)return null;
        busy=true;status.Text=mode.HasValue ? "Requesting "+new[]{"Off","ANC","Ambient"}[mode.Value]+"…" : "Checking the headphone control connection…";Paint();
        try{
            var result=await exchange(mode);
            if(disposed)return null;
            status.Text=result!=null && result.Available ? "Controls confirmed on this connection. Last confirmed mode: "+new[]{"Off","ANC","Ambient"}[Math.Max(0,Math.Min(2,result.Mode))]+"." : result==null ? "Headphone controls did not return a result." : result.Error ?? "Headphone controls are unavailable on this connection.";
            if(mode.HasValue && result!=null && result.Available && result.Mode==mode.Value){
                if(changes.Count>=8)changes.Dequeue();changes.Enqueue(DateTime.Now.ToString("HH:mm:ss")+"  "+new[]{"Off","ANC","Ambient"}[result.Mode]+" confirmed");history.Text=String.Join("\n",changes.ToArray());
            }
            return result;
        }catch(Exception error){if(!(error is InvalidOperationException || error is System.IO.IOException || error is UnauthorizedAccessException || error is TimeoutException))throw;status.Text="Could not confirm headphone controls. Try Check compatibility again.";return null;}
        finally{busy=false;Paint();}
    }
    void Cancel(string message){restoreAt=DateTime.MinValue;painting=true;try{schedule.IsChecked=false;}finally{painting=false;}timer.Stop();activity.Text=message;Paint();}
    void Paint(){
        var current=read();bool available=current!=null && current.Available;
        if(available && status.Text=="Check compatibility to connect your headphone controls.")status.Text="Last confirmed mode on this connection.";
        foreach(var button in modes)if(button!=null)button.IsEnabled=!busy && available;
        temporary.IsEnabled=!busy && available;duration.IsEnabled=!busy;
        temporaryMode.IsEnabled=!busy && !hasRestore;
        foreach(var preset in durationButtons)preset.IsEnabled=!busy && !hasRestore;
        dial.IsEnabled=!busy && !hasRestore;
        if(current!=null && available)modeTitle.Text=new[]{"Noise control off","Noise cancelling","Ambient sound"}[Math.Max(0,Math.Min(2,current.Mode))];
        else modeTitle.Text="Headphone modes";
        for(int i=0;i<modes.Length;i++)if(modes[i]!=null){bool selected=available && current.Mode==i;modes[i].FontWeight=selected ? FontWeights.SemiBold : FontWeights.Normal;}
        UpdateModeHighlight(false);
        temporary.Content=hasRestore ? "Stop timer" : "Start timer";
        if(hasRestore)activity.Text="Returning to "+new[]{"Off","ANC","Ambient"}[restoreMode]+" in "+Math.Max(0,(int)(restoreAt-DateTime.UtcNow).TotalSeconds)+" seconds.";
        else if(schedule.IsChecked==true)activity.Text="Daily schedule armed for this connection: "+firstTime.Text+" and "+secondTime.Text+". Keep ecifircas in the tray.";
    }
    void UpdateModeHighlight(bool immediate){var current=read();bool known=current!=null && current.Available;modeHighlight.Visibility=known ? Visibility.Visible : Visibility.Hidden;if(!known || modeTrack.ActualWidth<=0)return;modeHighlight.Width=Math.Max(0,modeTrack.ActualWidth/3-8);double target=Math.Max(0,Math.Min(2,current.Mode))*modeTrack.ActualWidth/3+4;var transform=DesktopMotion.Translation(modeHighlight);if(immediate || !View.IsVisible || DesktopMotion.KeyboardInput())DesktopMotion.Snap(transform,TranslateTransform.XProperty,target);else DesktopMotion.To(transform,TranslateTransform.XProperty,target);}
    static ComboBox Modes(){return new ComboBox{ItemsSource=new[]{"Off","ANC","Ambient"},SelectedIndex=0,Width=140,Margin=new Thickness(10,0,0,10)};}
    static TextBlock Label(string text){return new TextBlock{Text=text,Foreground=DesktopTheme.B("Muted"),TextWrapping=TextWrapping.Wrap,FontSize=12,LineHeight=19,Margin=new Thickness(0,8,0,14)};}
    static Button Add(Panel row,string name,Func<Task> action){var button=new Button{Content=name,Margin=new Thickness(0,10,8,0),Padding=new Thickness(12,8,12,8)};button.Click+=async(s,e)=>await action();row.Children.Add(button);return button;}
    public void Dispose(){disposed=true;timer.Stop();dial.Detach();}
}

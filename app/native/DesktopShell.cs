using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

internal sealed class DesktopShell {
    internal static bool Demo;
    internal static bool SuppressTabRepeat(Key key,bool repeat){return key==Key.Tab && repeat;}
    readonly Window window;
    readonly List<FrameworkElement> pages=new List<FrameworkElement>();
    static readonly DependencyProperty DisclosureWired=DependencyProperty.RegisterAttached("DisclosureWired",typeof(bool),typeof(DesktopShell),new PropertyMetadata(false));
    FrameworkElement selected;
    NoiseControlPanel noisePanel;
    TroubleshootingPanel troubleshooting;
    AppearanceThemesPanel themesPanel;
    SidebarSelectionMotion sidebarMotion;
    internal DesktopShell(Window window){
        this.window=window;DesktopMotion.Register(window);window.Title=Demo ? "ecifircas · preview" : "ecifircas";
        var undo=(Button)window.FindName("UndoPlayback");var undoContent=new StackPanel{Orientation=Orientation.Horizontal};
        undoContent.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse("M6 3L2 7L6 11M2 7H10A5 5 0 0 1 10 17H8"),Stroke=DesktopTheme.B("Text"),StrokeThickness=1.4,Width=18,Height=18,Margin=new Thickness(0,0,6,0),StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});undoContent.Children.Add(new TextBlock{Text="Undo",VerticalAlignment=VerticalAlignment.Center});undo.Content=undoContent;System.Windows.Automation.AutomationProperties.SetName(undo,"Undo last playback change");
        Density(window,window.Height);
        window.SizeChanged+=(s,e)=>{if(e.HeightChanged)Density(window,e.NewSize.Height);};
        ((FrameworkElement)window.FindName("Header")).MouseLeftButtonDown+=(s,e)=>{if(e.ClickCount==2)Maximize();else if(e.ChangedButton==MouseButton.Left && !(e.OriginalSource is System.Windows.Controls.Primitives.ButtonBase))try{window.DragMove();}catch(InvalidOperationException){}};
        ((Button)window.FindName("WindowClose")).Click+=(s,e)=>window.Close();
        ((Button)window.FindName("WindowMinimize")).Click+=(s,e)=>window.WindowState=WindowState.Minimized;
        ((Button)window.FindName("WindowMaximize")).Click+=(s,e)=>Maximize();
        ((Button)window.FindName("CopyAudioPath")).Click+=(s,e)=>{
            var button=(Button)s;
            try{Clipboard.SetText("ecifircas playback summary\r\n"+((TextBlock)window.FindName("AudioPathStatus")).Text+"\r\nCodec: "+((TextBlock)window.FindName("CurrentCodec")).Text+"\r\nOutput sample rate: "+((TextBlock)window.FindName("CurrentFormat")).Text+"\r\nMeasured codec payload: "+((TextBlock)window.FindName("MeasuredRate")).Text+" kbps\r\nOriginal media-file format is not exposed by Windows loopback.");button.Content="Copied";}
            catch(System.Runtime.InteropServices.ExternalException){button.Content="Clipboard busy · try again";}
        };
        window.StateChanged+=(s,e)=>{
            bool maximized=window.WindowState==WindowState.Maximized;
            ((System.Windows.Shapes.Path)window.FindName("MaximizeGlyph")).Data=Geometry.Parse(maximized ? "M5 2H12V9M2 5H9V12H2Z" : "M2 2H12V12H2Z");
            ((Button)window.FindName("WindowMaximize")).ToolTip=maximized ? "Restore" : "Maximize";
            System.Windows.Automation.AutomationProperties.SetName((Button)window.FindName("WindowMaximize"),maximized ? "Restore window" : "Maximize window");
        };
        sidebarMotion=new SidebarSelectionMotion(window);
        string[] ids={"Audio","Equalizer","Devices","Stability","Appearance","Automation","Support","Noise"};
        string[] glyphs={"M2 12H6L9 4L14 20L18 12H22","M4 3V21M12 3V21M20 3V21M1 8H7M9 16H15M17 10H23","M8 3L18 12L8 21V3L18 12L4 20M4 4L18 12","M2 12H6L9 4L14 20L18 12H22","M12 2A10 10 0 1 0 12 22ZM12 2V22","M3 5H21V19H3ZM6 9H8M11 9H13M16 9H18M7 15H17","M12 17V17.1M9 8A3 3 0 1 1 14 10C12 11 12 12 12 13M22 12A10 10 0 1 1 2 12A10 10 0 1 1 22 12"};
        glyphs[2]="M10 13A4 4 0 0 0 16 13L20 9A4 4 0 0 0 14 3L12 5M14 11A4 4 0 0 0 8 11L4 15A4 4 0 0 0 10 21L12 19";
        glyphs[3]="M14 5L19 3L21 8L18 11L14 10L8 16L8 20L4 21L2 17L5 14L8 14L14 8Z";
        glyphs[4]="M12 8A4 4 0 1 0 12 16A4 4 0 1 0 12 8M12 2V4M12 20V22M2 12H4M20 12H22M5 5L6.5 6.5M17.5 17.5L19 19M5 19L6.5 17.5M17.5 6.5L19 5";
        Array.Resize(ref glyphs,ids.Length);glyphs[7]="M5 13V10A7 7 0 0 1 19 10V13M5 12H3V20H7V12ZM19 12H21V20H17V12Z";
        for(int i=0;i<ids.Length;i++){
            string id=ids[i];
            var page=(FrameworkElement)window.FindName("Section"+id);pages.Add(page);
            var button=(RadioButton)window.FindName("Category"+id);
            string title=(string)button.Content;
            var row=new DockPanel{LastChildFill=true};
            var icon=new System.Windows.Shapes.Path{Data=Geometry.Parse(glyphs[i]),Stroke=DesktopTheme.B("Muted"),StrokeThickness=1.8,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};
            row.Children.Add(new Viewbox{Width=16,Height=16,Child=new Canvas{Width=24,Height=24,Children={icon}},Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false});
            row.Children.Add(new TextBlock{Text=title,FontSize=12,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});button.Content=row;
            System.Windows.Automation.AutomationProperties.SetName(button,title);
            button.Checked+=(s,e)=>{Category(page);sidebarMotion.Select(button,false);icon.Stroke=DesktopTheme.B("Accent");};
            button.Unchecked+=(s,e)=>{icon.Stroke=DesktopTheme.B("Muted");};
            if(button.IsChecked==true)icon.Stroke=DesktopTheme.B("Accent");
        }
        selected=pages[0];
        window.Resources["PlaybackCheckActive"]=new Func<bool>(()=>troubleshooting!=null && troubleshooting.Recording);
        window.Closed+=(s,e)=>{if(noisePanel!=null)noisePanel.Dispose();if(troubleshooting!=null)troubleshooting.Dispose();if(themesPanel!=null)themesPanel.Dispose();};
        WireSettingsSearch(ids);
        var themesButton=window.FindName("ThemesOpen") as Button;if(themesButton!=null)themesButton.Click+=(s,e)=>OpenThemes();
        var theme=Choices(new[]{"Light","Dark","System"},index=>DesktopTheme.Apply(new[]{"Light","Dark","System"}[index],true,true));
        ((Border)window.FindName("ThemeHost")).Child=theme;
        SetChoice(theme,DesktopTheme.Mode=="Dark" ? 1 : DesktopTheme.Mode=="System" ? 2 : 0);
        var motion=Choices(new[]{"Full motion","Reduced"},index=>DesktopTheme.SetReduced(index==1));
        ((Border)window.FindName("MotionHost")).Child=motion;SetChoice(motion,DesktopMotion.Reduced ? 1 : 0);
        window.PreviewKeyDown+=(s,e)=>{if(e.Handled)return;if(e.Key==Key.Tab){DesktopMotion.Stop();if(SuppressTabRepeat(e.Key,e.IsRepeat)){e.Handled=true;return;}}if(e.Key==Key.Escape && !OpenPicker(window) && ((FrameworkElement)window.FindName("SettingsPage")).IsHitTestVisible){((Button)window.FindName("PlaybackTab")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));e.Handled=true;}};
        var languages=new AppLanguages(window,(ComboBox)window.FindName("LanguagePicker"));
        window.Loaded+=(s,e)=>{
            AttachDisclosures(window);
            #if LOCAL_PREVIEW
            ((TextBlock)window.FindName("Version")).Text="Local preview · no driver setup";
#else
            ((TextBlock)window.FindName("Version")).Text=ReleaseVersion.Value+" / test-signed drivers";
#endif
            if(Demo)((TextBlock)window.FindName("BuildMode")).Text="Interactive preview · no device changes";
        };
    }
    void OpenThemes(){
        var host=(Border)window.FindName("ThemesPageHost");var home=(FrameworkElement)window.FindName("AppearanceHome");
        if(themesPanel==null){themesPanel=new AppearanceThemesPanel(window,()=>DesktopMotion.Navigate(home,host,KeyboardInput()));host.Child=themesPanel.View;}
        DesktopMotion.Navigate(host,home,KeyboardInput());
    }
    void Maximize(){window.WindowState=window.WindowState==WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;}
    void WireSettingsSearch(string[] ids){
        var input=window.FindName("SettingsSearch") as TextBox;
        if(input==null)return;
        var clear=(Button)window.FindName("ClearSettingsSearch");
        var empty=(TextBlock)window.FindName("SettingsSearchEmpty");
        string[] topics={"audio encoding codec ldac aac sbc aptx lhdc format bit pcm depth sample rate buffering latency telephony microphone guard path","equalizer eq filter bass treble gain q preamp apo graph sliders","connection headphones devices adapter bluetooth usb native pairing setup","troubleshooting playback stability cutouts jitter lag recovery diagnostics trial report reliable settings backup import export glitch history","appearance theme themes palette color accent tint custom dark light language motion animation","shortcuts keyboard hotkeys startup tray routing fallback output automatic","support updates version download"};
        input.TextChanged+=(s,e)=>{
            string query=input.Text.Trim();
            var placeholder=window.FindName("SettingsSearchHint") as FrameworkElement;if(placeholder!=null)placeholder.Visibility=query.Length==0 ? Visibility.Visible : Visibility.Collapsed;
            string[] words=query.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
            RadioButton first=null;bool selectedMatches=false;
            for(int i=0;i<ids.Length;i++){
                var category=(RadioButton)window.FindName("Category"+ids[i]);
                string title=System.Windows.Automation.AutomationProperties.GetName(category);
                string terms=title+" "+(i<topics.Length ? topics[i] : "noise control anc ambient off temporary schedule headphones compatibility");bool match=true;
                foreach(string word in words)if(terms.IndexOf(word,StringComparison.CurrentCultureIgnoreCase)<0){match=false;break;}
                category.Visibility=match ? Visibility.Visible : Visibility.Collapsed;
                if(match){if(first==null)first=category;selectedMatches|=category.IsChecked==true;}
            }
            clear.Visibility=words.Length==0 ? Visibility.Collapsed : Visibility.Visible;
            empty.Visibility=first==null ? Visibility.Visible : Visibility.Collapsed;sidebarMotion.Refresh();
            if(!selectedMatches && first!=null)first.IsChecked=true;
        };
        clear.Click+=(s,e)=>{input.Clear();input.Focus();};
        window.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Escape && input.IsKeyboardFocusWithin && input.Text.Length>0){input.Clear();e.Handled=true;return;}
            if(Keyboard.Modifiers!=ModifierKeys.Control)return;
            if(e.Key==Key.OemComma || e.Key==Key.F){Navigate(window,true);if(e.Key==Key.F){input.Focus();input.SelectAll();}e.Handled=true;}
        };
    }
    static bool OpenPicker(DependencyObject root){
        var picker=root as ComboBox;if(picker!=null && picker.IsDropDownOpen)return true;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)if(OpenPicker(VisualTreeHelper.GetChild(root,i)))return true;
        return false;
    }
    internal static void Density(Window target,double height){
        bool compact=height<780;
        ((FrameworkElement)target.FindName("PlaybackContent")).Margin=compact ? new Thickness(32,16,32,12) : new Thickness(32,25,32,20);
        ((FrameworkElement)target.FindName("ConnectionHeading")).Margin=new Thickness(0,0,0,compact ? 16 : 23);
        var metrics=(Border)target.FindName("MetricsCard");metrics.Padding=new Thickness(20,compact ? 14 : 18,20,compact ? 14 : 18);metrics.Margin=new Thickness(0,0,0,compact ? 16 : 24);
        target.Resources["FormatPadding"]=compact ? new Thickness(0,0,0,0) : new Thickness(18);
        target.Resources["ChoicePadding"]=new Thickness(8,compact ? 10 : 13,8,compact ? 10 : 13);
    }
    void Category(FrameworkElement page){
        if(page==(FrameworkElement)window.FindName("SectionNoise") && noisePanel==null){
            noisePanel=new NoiseControlPanel(
                ()=>{var read=window.Resources["NoiseSnapshot"] as Func<NoiseSnapshot>;return read==null ? new NoiseSnapshot() : read();},
                mode=>{var send=window.Resources["NoiseExchange"] as Func<int?,System.Threading.Tasks.Task<NoiseSnapshot>>;return send==null ? System.Threading.Tasks.Task.FromResult(new NoiseSnapshot{Error="Headphone controls are unavailable in this build."}) : send(mode);});
            ((Border)window.FindName("NoiseControlHost")).Child=noisePanel.View;
        }
        if(page==(FrameworkElement)window.FindName("SectionStability") && troubleshooting==null){
            troubleshooting=new TroubleshootingPanel(window,
                ()=>{var read=window.Resources["PlaybackHealth"] as Func<PlaybackHealth>;return read==null ? new PlaybackHealth() : read();},
                ()=>{var read=window.Resources["PlaybackPreferences"] as Func<PlaybackPreferences>;return read==null ? new PlaybackPreferences() : read();},
                value=>{var save=window.Resources["TroubleshootingApply"] as Func<PlaybackPreferences,System.Threading.Tasks.Task<bool>>;return save==null ? System.Threading.Tasks.Task.FromResult(false) : save(value);});
            ((Border)window.FindName("TroubleshootingHost")).Child=troubleshooting.View;
        }
        if(page==(FrameworkElement)window.FindName("SectionEqualizer")){
            var host=(Border)window.FindName("EqualizerHost");
            if(host.Child==null){host.Child=new EqualizerEditor(window).View;var translate=window.Resources["TranslateSubtree"] as Action<DependencyObject>;if(translate!=null)translate(host.Child);}
        }
        if(selected==page)return;
        var previous=selected;selected=page;
        if(previous!=null)DesktopMotion.Navigate(page,previous,KeyboardInput());else page.Visibility=Visibility.Visible;
        window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>AttachDisclosures(page)));
    }
    internal static bool KeyboardInput(){return DesktopMotion.KeyboardInput();}
    internal static void Navigate(Window window,bool settings){
        var incoming=(FrameworkElement)window.FindName(settings ? "SettingsPage" : "PlaybackPage");
        var outgoing=(FrameworkElement)window.FindName(settings ? "PlaybackPage" : "SettingsPage");
        if(incoming.Visibility!=Visibility.Visible)incoming.Opacity=0;
        DesktopMotion.Navigate(incoming,outgoing,KeyboardInput());
        ((Button)window.FindName("PlaybackTab")).Visibility=settings ? Visibility.Visible : Visibility.Collapsed;
        ((Button)window.FindName("SettingsTab")).Background=DesktopTheme.B(settings ? "Selected" : "Surface");
        window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>AttachDisclosures(incoming)));
        var view=((Button)window.FindName("SettingsTab")).Content as Viewbox;
        if(view!=null){var icon=view.Child as FrameworkElement;if(icon!=null){var rotate=icon.RenderTransform as RotateTransform;if(rotate==null || rotate.IsFrozen){rotate=new RotateTransform(0,12,12);icon.RenderTransform=rotate;}if(KeyboardInput())DesktopMotion.Snap(rotate,RotateTransform.AngleProperty,settings ? 90 : 0);else DesktopMotion.To(rotate,RotateTransform.AngleProperty,settings ? 90 : 0);}}
    }
    static Border Choices(string[] names,Action<int> action){
        var grid=new Grid();var fields=new RadioButton[names.Length];
        var highlight=new Border{Background=DesktopTheme.B("Surface"),CornerRadius=new CornerRadius(8),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,2,0,2),IsHitTestVisible=false};
        Grid.SetColumnSpan(highlight,names.Length);grid.Children.Add(highlight);
        for(int i=0;i<names.Length;i++){
            grid.ColumnDefinitions.Add(new ColumnDefinition());int index=i;
            fields[i]=new RadioButton{Content=names[i],GroupName=Guid.NewGuid().ToString(),Padding=new Thickness(9,11,9,11),HorizontalContentAlignment=HorizontalAlignment.Center,Style=PlaybackPanel.ChoiceStyle};
            fields[i].GroupName="design-"+grid.GetHashCode();Grid.SetColumn(fields[i],i);grid.Children.Add(fields[i]);fields[i].Checked+=(s,e)=>{if(!Equals(grid.Tag,true))action(index);};
            System.Windows.Automation.AutomationProperties.SetName(fields[i],names[i]);
        }
        new SelectionMotion(grid,highlight,fields);
        return new Border{Child=grid,Background=DesktopTheme.B("Raised"),CornerRadius=new CornerRadius(10),Padding=new Thickness(3)};
    }
    static void SetChoice(Border surface,int index){var grid=(Grid)surface.Child;grid.Tag=true;try{int n=0;foreach(UIElement child in grid.Children){var field=child as RadioButton;if(field!=null){if(n==index)field.IsChecked=true;n++;}}}finally{grid.Tag=false;}}
    internal static void AttachDisclosures(DependencyObject root){
        var expander=root as Expander;
        if(expander!=null && !(bool)expander.GetValue(DisclosureWired)){
            expander.ApplyTemplate();
            var body=expander.Template.FindName("body",expander) as FrameworkElement;
            if(body!=null){
                expander.SetValue(DisclosureWired,true);DisclosureVisibility.Bind(expander,body);Reveal(expander,true);
                expander.Expanded+=(s,e)=>{if(ReferenceEquals(e.Source,expander)){Reveal(expander,false);AttachDisclosures(expander);}};
                expander.Collapsed+=(s,e)=>{if(ReferenceEquals(e.Source,expander))Reveal(expander,false);};
                expander.SizeChanged+=(s,e)=>{if(e.WidthChanged && expander.IsExpanded)Reveal(expander,true);};
            }
        }
        int count=VisualTreeHelper.GetChildrenCount(root);for(int i=0;i<count;i++)AttachDisclosures(VisualTreeHelper.GetChild(root,i));
    }
    static void Reveal(Expander expander,bool initial){
        var body=expander.Template.FindName("body",expander) as FrameworkElement;
        if(body==null)return;
        var toggle=expander.Template.FindName("toggle",expander) as ToggleButton;
        if(toggle!=null){toggle.ApplyTemplate();var arrow=toggle.Template.FindName("arrow",toggle) as FrameworkElement;if(arrow!=null){var rotation=arrow.RenderTransform as RotateTransform;if(rotation==null || rotation.IsFrozen){rotation=new RotateTransform();arrow.RenderTransform=rotation;}if(initial || KeyboardInput())DesktopMotion.Snap(rotation,RotateTransform.AngleProperty,expander.IsExpanded ? 180 : 0);else DesktopMotion.To(rotation,RotateTransform.AngleProperty,expander.IsExpanded ? 180 : 0);}}
        double current=double.IsNaN(body.Height) ? body.ActualHeight : body.Height;
        body.Height=current;body.ClipToBounds=true;body.IsEnabled=expander.IsExpanded;
        double height=0;
        var content=expander.Content as FrameworkElement;
        if(expander.IsExpanded && content!=null){content.Measure(new Size(Math.Max(120,expander.ActualWidth-12),double.PositiveInfinity));height=content.DesiredSize.Height;}
        if(initial || KeyboardInput() || !DesktopMotion.Enabled){DesktopMotion.Snap(body,FrameworkElement.HeightProperty,height);DesktopMotion.Snap(body,UIElement.OpacityProperty,expander.IsExpanded ? 1 : 0);}
        else {DesktopMotion.To(body,FrameworkElement.HeightProperty,height);DesktopMotion.To(body,UIElement.OpacityProperty,expander.IsExpanded ? 1 : 0);}
    }
}

// Keep closing content visible until its spring reaches zero, then remove it
// from layout. An initially closed panel never measures its hidden children.
internal sealed class DisclosureVisibility : System.Windows.Data.IMultiValueConverter {
    static readonly DisclosureVisibility instance=new DisclosureVisibility();
    internal static void Bind(Expander expander,FrameworkElement body){
        var binding=new System.Windows.Data.MultiBinding{Mode=System.Windows.Data.BindingMode.OneWay,Converter=instance};
        binding.Bindings.Add(new System.Windows.Data.Binding("IsExpanded"){Source=expander});
        binding.Bindings.Add(new System.Windows.Data.Binding("Height"){Source=body});
        System.Windows.Data.BindingOperations.SetBinding(body,UIElement.VisibilityProperty,binding);
    }
    public object Convert(object[] values,Type targetType,object parameter,System.Globalization.CultureInfo culture){
        if(values.Length>0 && values[0] is bool && (bool)values[0])return Visibility.Visible;
        if(values.Length<2 || !(values[1] is double))return Visibility.Collapsed;
        double height=(double)values[1];
        return double.IsNaN(height) || height<=0 ? Visibility.Collapsed : Visibility.Visible;
    }
    public object[] ConvertBack(object value,Type[] targetTypes,object parameter,System.Globalization.CultureInfo culture){throw new NotSupportedException();}
}

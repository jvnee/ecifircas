using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

internal sealed class ThemeColorPopover : IDisposable {
    readonly Popup popup;
    readonly Border sample=new Border{Width=34,Height=34,CornerRadius=new CornerRadius(10),Margin=new Thickness(0,0,12,0)};
    readonly TextBox hex=new TextBox{MaxLength=7,Width=112,FontFamily=new FontFamily("Consolas"),FontSize=13};
    readonly TextBlock hint=new TextBlock{FontSize=11,Foreground=DesktopTheme.B("Muted"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,0)};
    readonly Slider[] channels=new Slider[3];readonly TextBox[] values=new TextBox[3];
    readonly ThemeSpectrum spectrum=new ThemeSpectrum();readonly Slider hue=new Slider{Minimum=0,Maximum=360,SmallChange=1,Height=26};
    readonly Window owner;readonly FrameworkElement anchor;readonly Action<Color> accept;
    Color current;bool painting;
    internal FrameworkElement View {get{return (FrameworkElement)popup.Child;}}
    internal ThemeColorPopover(Window owner,FrameworkElement anchor,Color initial,Action<Color> accept){
        this.owner=owner;this.anchor=anchor;this.accept=accept;
        var content=new StackPanel();content.Children.Add(SettingsSurface.Title("Choose a color",19));content.Children.Add(new TextBlock{Text="Changes apply when you choose Use color.",FontSize=11,Foreground=DesktopTheme.B("Muted"),Margin=new Thickness(0,7,0,16)});
        var palette=new WrapPanel{Margin=new Thickness(0,2,0,12)};
        string[] swatches={"#FFFFFF","#A9ADB7","#686D78","#30343D","#16191F","#DB625B","#D58A49","#E5B947","#89A25B","#4F9569","#4C9B95","#4C90B2","#4571D3","#7060C4","#9A62B7","#BD689E","#B87880","#99785D","#CBBBA2","#8FABA5","#A8BDD0","#BEB1D5","#D3B2C1","#D7CDBD"};
        foreach(string value in swatches){Color c;ThemeColors.Parse(value,out c);var button=new Button{Content=new Border{Background=new SolidColorBrush(c),Width=25,Height=25,CornerRadius=new CornerRadius(7)},Padding=new Thickness(3),Margin=new Thickness(0,0,5,6),ToolTip=value};System.Windows.Automation.AutomationProperties.SetName(button,"Color "+value);button.Click+=(s,e)=>Set(c);palette.Children.Add(button);}
        var spectrumPage=new StackPanel();spectrumPage.Children.Add(spectrum);hue.Style=SliderStyle;hue.Background=HueBrush();hue.Margin=new Thickness(0,10,0,12);System.Windows.Automation.AutomationProperties.SetName(hue,"Hue");spectrumPage.Children.Add(hue);
        spectrum.Picked+=(h,s,v)=>FromSpectrum(h,s,v);hue.ValueChanged+=(s,e)=>{if(!painting)FromSpectrum(hue.Value,spectrum.Saturation,spectrum.Brightness);};
        var rgb=new StackPanel();
        for(int i=0;i<3;i++){int channel=i;var row=new Grid{Margin=new Thickness(0,6,0,8)};row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(20)});row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(58)});row.Children.Add(new TextBlock{Text=new[]{"R","G","B"}[i],VerticalAlignment=VerticalAlignment.Center});
            channels[i]=new Slider{Minimum=0,Maximum=255,TickFrequency=1,IsSnapToTickEnabled=true,SmallChange=1,Style=SliderStyle,Margin=new Thickness(5,0,12,0),Height=28};values[i]=new TextBox{MaxLength=3,Padding=new Thickness(7,5,7,5),HorizontalContentAlignment=HorizontalAlignment.Center};Grid.SetColumn(channels[i],1);Grid.SetColumn(values[i],2);row.Children.Add(channels[i]);row.Children.Add(values[i]);rgb.Children.Add(row);
            System.Windows.Automation.AutomationProperties.SetName(channels[i],new[]{"Red","Green","Blue"}[i]);System.Windows.Automation.AutomationProperties.SetName(values[i],new[]{"Red value","Green value","Blue value"}[i]);
            channels[i].ValueChanged+=(s,e)=>{if(!painting)Set(Color.FromRgb((byte)channels[0].Value,(byte)channels[1].Value,(byte)channels[2].Value));};
            values[i].LostKeyboardFocus+=(s,e)=>CommitChannel(channel);values[i].KeyDown+=(s,e)=>{if(e.Key==Key.Enter){CommitChannel(channel);e.Handled=true;}};
        }
        content.Children.Add(SettingsSurface.Pages(new[]{"Palette","Spectrum","RGB"},new FrameworkElement[]{palette,spectrumPage,rgb}));
        var colorRow=new DockPanel{Margin=new Thickness(0,8,0,14)};colorRow.Children.Add(sample);DockPanel.SetDock(sample,Dock.Left);var hexLabel=new StackPanel();hexLabel.Children.Add(new TextBlock{Text="HEX",FontSize=10,Foreground=DesktopTheme.B("Muted"),Margin=new Thickness(0,0,0,5)});hexLabel.Children.Add(hex);colorRow.Children.Add(hexLabel);content.Children.Add(colorRow);
        System.Windows.Automation.AutomationProperties.SetName(hex,"Hex RGB color");hex.LostKeyboardFocus+=(s,e)=>CommitHex();hex.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){CommitHex();e.Handled=true;}};
        var actions=new WrapPanel();var use=new Button{Content="Use color",Padding=new Thickness(13,8,13,8)};SettingsSurface.Primary(use);use.Click+=(s,e)=>{if(!CommitHex())return;accept(current);Dispose();};var cancel=new Button{Content="Cancel",Padding=new Thickness(13,8,13,8)};cancel.Click+=(s,e)=>Dispose();actions.Children.Add(use);actions.Children.Add(cancel);content.Children.Add(actions);content.Children.Add(hint);
        popup=new Popup{PlacementTarget=anchor,Placement=PlacementMode.Bottom,VerticalOffset=8,AllowsTransparency=true,StaysOpen=false,Child=new Border{Child=content,Width=350,Padding=new Thickness(20),Background=DesktopTheme.B("Surface"),BorderBrush=DesktopTheme.B("Border"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(18),Resources=owner.Resources}};
        System.Windows.Documents.TextElement.SetForeground(popup.Child,DesktopTheme.B("Text"));
        System.Windows.Documents.TextElement.SetFontFamily(popup.Child,new FontFamily("Segoe UI"));
        popup.Closed+=(s,e)=>{owner.Closed-=OwnerClosed;if(anchor.IsVisible)anchor.Focus();};owner.Closed+=OwnerClosed;
        popup.Child.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){Dispose();e.Handled=true;}};Set(initial);
    }
    internal void Open(){popup.IsOpen=true;popup.Dispatcher.BeginInvoke(new Action(()=>{if(popup.IsOpen)hex.Focus();}));}
    void OwnerClosed(object sender,EventArgs e){Dispose();}
    void CommitChannel(int index){if(painting)return;byte value;if(!Byte.TryParse(values[index].Text,NumberStyles.None,CultureInfo.InvariantCulture,out value)){hint.Text="RGB values run from 0 to 255.";Set(current);return;}channels[index].Value=value;Set(Color.FromRgb((byte)channels[0].Value,(byte)channels[1].Value,(byte)channels[2].Value));}
    bool CommitHex(){if(painting)return true;Color color;if(!ThemeColors.Parse(hex.Text,out color)){hint.Text="Use six RGB digits, for example #4571D3.";return false;}Set(color);return true;}
    void FromSpectrum(double h,double s,double v){Set(ThemeColors.Hsv(h,s,v));painting=true;try{hue.Value=h;spectrum.Set(h,s,v);}finally{painting=false;}}
    internal void Set(Color color){painting=true;try{current=color;sample.Background=new SolidColorBrush(color);hex.Text=ThemeColors.Hex(color);double h,s,v;ThemeColors.Hsv(color,out h,out s,out v);hue.Value=h;spectrum.Set(h,s,v);byte[] bytes={color.R,color.G,color.B};for(int i=0;i<3;i++){if(channels[i]==null)continue;channels[i].Value=bytes[i];values[i].Text=bytes[i].ToString(CultureInfo.InvariantCulture);Color start=Color.FromRgb(i==0 ? (byte)0 : color.R,i==1 ? (byte)0 : color.G,i==2 ? (byte)0 : color.B),end=Color.FromRgb(i==0 ? (byte)255 : color.R,i==1 ? (byte)255 : color.G,i==2 ? (byte)255 : color.B);channels[i].Background=new LinearGradientBrush(start,end,0);}}finally{painting=false;}}
    static Brush HueBrush(){var brush=new LinearGradientBrush{StartPoint=new Point(0,.5),EndPoint=new Point(1,.5)};for(int i=0;i<=6;i++)brush.GradientStops.Add(new GradientStop(ThemeColors.Hsv(i*60,1,1),i/6.0));brush.Freeze();return brush;}
    internal static readonly Style SliderStyle=(Style)System.Windows.Markup.XamlReader.Parse(@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'><Grid Background='Transparent' Margin='7,0'><Border Height='7' VerticalAlignment='Center' Background='{TemplateBinding Background}' CornerRadius='3'/><Track x:Name='PART_Track'><Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton><Track.Thumb><Thumb Width='15' Height='20'><Thumb.Template><ControlTemplate TargetType='Thumb'><Border CornerRadius='7' Background='{DynamicResource Surface}' BorderBrush='{DynamicResource Muted}' BorderThickness='1'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb><Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton></Track></Grid></ControlTemplate></Setter.Value></Setter></Style>");
    public void Dispose(){popup.IsOpen=false;owner.Closed-=OwnerClosed;}
}
internal sealed class ThemeSpectrum : FrameworkElement {
    internal event Action<double,double,double> Picked;
    internal double Hue,Saturation=1,Brightness=1;
    static readonly Brush white=new LinearGradientBrush(Colors.White,Colors.Transparent,0),black=new LinearGradientBrush(Colors.Transparent,Colors.Black,90);
    internal ThemeSpectrum(){Height=155;Focusable=true;Cursor=Cursors.Cross;System.Windows.Automation.AutomationProperties.SetName(this,"Saturation and brightness");ToolTip="Drag to choose a color. Arrow keys adjust saturation and brightness.";}
    internal void Set(double h,double s,double v){Hue=h;Saturation=s;Brightness=v;InvalidateVisual();}
    protected override void OnRender(DrawingContext dc){var bounds=new Rect(0,0,ActualWidth,ActualHeight);dc.PushClip(new RectangleGeometry(bounds,10,10));dc.DrawRectangle(new SolidColorBrush(ThemeColors.Hsv(Hue,1,1)),null,bounds);dc.DrawRectangle(white,null,bounds);dc.DrawRectangle(black,null,bounds);Point at=new Point(Saturation*ActualWidth,(1-Brightness)*ActualHeight);dc.DrawEllipse(null,new Pen(Brushes.White,2.5),at,6,6);dc.DrawEllipse(null,new Pen(Brushes.Black,.8),at,7.5,7.5);dc.Pop();}
    void Pick(Point p){Saturation=Math.Max(0,Math.Min(1,p.X/Math.Max(1,ActualWidth)));Brightness=1-Math.Max(0,Math.Min(1,p.Y/Math.Max(1,ActualHeight)));if(Picked!=null)Picked(Hue,Saturation,Brightness);InvalidateVisual();}
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){Focus();CaptureMouse();Pick(e.GetPosition(this));e.Handled=true;}
    protected override void OnMouseMove(MouseEventArgs e){if(IsMouseCaptured && e.LeftButton==MouseButtonState.Pressed){Pick(e.GetPosition(this));e.Handled=true;}}
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){ReleaseMouseCapture();e.Handled=true;}
    protected override void OnKeyDown(KeyEventArgs e){double s=Saturation,v=Brightness;if(e.Key==Key.Left)s-=.01;else if(e.Key==Key.Right)s+=.01;else if(e.Key==Key.Up)v+=.01;else if(e.Key==Key.Down)v-=.01;else{base.OnKeyDown(e);return;}Saturation=Math.Max(0,Math.Min(1,s));Brightness=Math.Max(0,Math.Min(1,v));if(Picked!=null)Picked(Hue,Saturation,Brightness);InvalidateVisual();e.Handled=true;}
}

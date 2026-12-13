using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

// Shared settings presentation. Playback and transport decisions stay in their existing owners.
internal static class SettingsSurface {
    internal static readonly Style QuietButtonStyle=(Style)XamlReader.Parse(@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Setter Property='Foreground' Value='{DynamicResource Muted}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border Background='Transparent' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Left' VerticalAlignment='Center'/></Border></ControlTemplate></Setter.Value></Setter></Style>");
    internal static readonly Style ModeStyle=(Style)XamlReader.Parse(@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border Background='Transparent' CornerRadius='9' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.4'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>");
    internal static readonly Style PresetStyle=(Style)XamlReader.Parse(@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='RadioButton'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'><Border x:Name='pill' Background='{DynamicResource ControlSurface}' BorderBrush='Transparent' BorderThickness='1' CornerRadius='8' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='pill' Property='Background' Value='{DynamicResource Hover}'/></Trigger><Trigger Property='IsChecked' Value='True'><Setter TargetName='pill' Property='Background' Value='{DynamicResource Selected}'/><Setter TargetName='pill' Property='BorderBrush' Value='{DynamicResource Muted}'/><Setter Property='FontWeight' Value='SemiBold'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='pill' Property='BorderBrush' Value='{DynamicResource Text}'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>");
    internal static StackPanel Pages(string[] names,FrameworkElement[] pages){
        var layout=new StackPanel();var track=new Grid();var buttons=new RadioButton[names.Length];
        var highlight=new Border{Background=DesktopTheme.B("Surface"),CornerRadius=new CornerRadius(9),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,2,0,2),IsHitTestVisible=false};
        Grid.SetColumnSpan(highlight,names.Length);track.Children.Add(highlight);
        for(int i=0;i<names.Length;i++){
            track.ColumnDefinitions.Add(new ColumnDefinition());int index=i;
            buttons[i]=new RadioButton{Content=names[i],GroupName="settings-pages-"+track.GetHashCode(),Style=PlaybackPanel.ChoiceStyle,Padding=new Thickness(7,10,7,10),FontSize=12};
            Grid.SetColumn(buttons[i],i);track.Children.Add(buttons[i]);
            buttons[i].Checked+=(s,e)=>{for(int n=0;n<pages.Length;n++){bool selected=n==index;pages[n].Visibility=selected ? Visibility.Visible : Visibility.Collapsed;pages[n].IsEnabled=selected;}if(!DesktopMotion.KeyboardInput() && pages[index].IsLoaded){DesktopMotion.Snap(pages[index],UIElement.OpacityProperty,.8);DesktopMotion.To(pages[index],UIElement.OpacityProperty,1);}};
        }
        new SelectionMotion(track,highlight,buttons);
        layout.Children.Add(new Border{Child=track,Background=DesktopTheme.B("Raised"),CornerRadius=new CornerRadius(12),Padding=new Thickness(3),Margin=new Thickness(0,0,0,20)});
        foreach(var page in pages)layout.Children.Add(page);buttons[0].IsChecked=true;return layout;
    }
    internal static TextBlock Title(string text,double size){return new TextBlock{Text=text,FontSize=size,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap};}
    internal static TextBlock Eyebrow(string text){return new TextBlock{Text=text,FontSize=10,Foreground=DesktopTheme.B("Muted"),Margin=new Thickness(0,0,0,8)};}
    internal static void Primary(Button button){button.Tag="Primary";button.Foreground=DesktopTheme.B("OnInk");}
    internal static Border Surface(UIElement content,bool outlined){var card=new Border{Child=content,BorderThickness=new Thickness(outlined ? 1 : 0),Padding=new Thickness(22),Margin=new Thickness(0,0,0,16),SnapsToDevicePixels=true};card.SetResourceReference(Border.BackgroundProperty,"CardSurface");card.SetResourceReference(Border.BorderBrushProperty,"CardEdge");card.SetResourceReference(Border.CornerRadiusProperty,"CardRadius");card.SetResourceReference(UIElement.EffectProperty,"CardShadow");if(!outlined)card.SetResourceReference(Border.BorderThicknessProperty,"CardStroke");return card;}
    internal static Grid ScheduleRow(string caption,TextBox time,ComboBox mode){
        var row=new Grid{Margin=new Thickness(0,6,0,4)};row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        row.Children.Add(new TextBlock{Text=caption,VerticalAlignment=VerticalAlignment.Center,FontSize=12,Margin=new Thickness(0,0,12,10)});
        Grid.SetColumn(time,1);Grid.SetColumn(mode,2);row.Children.Add(time);row.Children.Add(mode);return row;
    }
    internal static Expander Disclosure(string title,string description,UIElement content){
        var header=new StackPanel();header.Children.Add(Title(title,14));header.Children.Add(new TextBlock{Text=description,FontSize=11,Foreground=DesktopTheme.B("Muted"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,0)});
        var body=new Border{Child=content,Padding=new Thickness(18,0,18,18)};
        var field=new Expander{Header=header,Content=body,Margin=new Thickness(0,0,0,10),HorizontalContentAlignment=HorizontalAlignment.Stretch,Template=DisclosureTemplate};
        Action<bool> paint=immediate=>{
            field.ApplyTemplate();var toggle=field.Template.FindName("toggle",field) as ToggleButton;
            if(toggle==null)return;toggle.ApplyTemplate();var arrow=toggle.Template.FindName("arrow",toggle) as FrameworkElement;if(arrow==null)return;
            var angle=arrow.RenderTransform as RotateTransform;
            if(angle==null || angle.IsFrozen){angle=new RotateTransform();arrow.RenderTransform=angle;}
            double target=field.IsExpanded ? 180 : 0;
            if(immediate || DesktopMotion.KeyboardInput() || !field.IsVisible){DesktopMotion.Snap(angle,RotateTransform.AngleProperty,target);DesktopMotion.Snap(body,UIElement.OpacityProperty,1);}
            else{DesktopMotion.To(angle,RotateTransform.AngleProperty,target);if(field.IsExpanded){DesktopMotion.Snap(body,UIElement.OpacityProperty,.7);DesktopMotion.To(body,UIElement.OpacityProperty,1);}}
        };
        field.Expanded+=(s,e)=>{if(ReferenceEquals(e.Source,field))paint(false);};field.Collapsed+=(s,e)=>{if(ReferenceEquals(e.Source,field))paint(false);};field.Loaded+=(s,e)=>paint(true);
        return field;
    }
    static readonly ControlTemplate DisclosureTemplate=(ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Expander'>
 <Border Background='{DynamicResource CardSurface}' BorderBrush='{DynamicResource CardEdge}' BorderThickness='1' CornerRadius='{DynamicResource CardRadius}'><StackPanel>
  <ToggleButton x:Name='toggle' Content='{TemplateBinding Header}' IsChecked='{Binding IsExpanded,RelativeSource={RelativeSource TemplatedParent},Mode=TwoWay}' Background='Transparent' Foreground='{DynamicResource Text}' BorderThickness='0' HorizontalContentAlignment='Stretch' Padding='18,16' Margin='0'>
   <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}' CornerRadius='14'><Grid><Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='28'/></Grid.ColumnDefinitions><ContentPresenter VerticalAlignment='Center'/><Path x:Name='arrow' Grid.Column='1' Data='M 0 0 L 4 4 L 8 0' Stroke='{DynamicResource Muted}' StrokeThickness='1.4' Width='8' Height='4' Stretch='Fill' RenderTransformOrigin='.5,.5' HorizontalAlignment='Right' VerticalAlignment='Center'><Path.RenderTransform><RotateTransform/></Path.RenderTransform></Path></Grid></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter Property='Background' Value='{DynamicResource Hover}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template>
  </ToggleButton>
  <ContentPresenter x:Name='details' Visibility='Collapsed' ContentSource='Content'/>
 </StackPanel></Border><ControlTemplate.Triggers><Trigger Property='IsExpanded' Value='True'><Setter TargetName='details' Property='Visibility' Value='Visible'/></Trigger></ControlTemplate.Triggers>
</ControlTemplate>");
}

// Slider semantics provide keyboard and accessibility support, with a radial pointer surface.
internal sealed class SettingsDurationDial : Slider {
    internal static readonly DependencyProperty DisplayStepProperty=DependencyProperty.Register("DisplayStep",typeof(double),typeof(SettingsDurationDial),new FrameworkPropertyMetadata(0.0,FrameworkPropertyMetadataOptions.AffectsRender));
    static Brush accent {get{return DesktopTheme.B(DesktopTheme.PaletteId=="classic" ? "Text" : "Accent");}}
    Pen onMajor,onMinor,offMajor,offMinor;
    static readonly string[] labels={"30","1","5","10","15","25","1"};
    FormattedText numberText,unitText;int labelIndex=-1;double labelDpi;
    static readonly Point[] tickInner=TickPoints(true),tickOuter=TickPoints(false);
    static Point[] TickPoints(bool inner){var points=new Point[55];for(int i=0;i<points.Length;i++)points[i]=At(135+i*5,inner ? i%9==0 ? 67 : 70 : 74);return points;}
    internal SettingsDurationDial(){
        Minimum=0;Maximum=6;TickFrequency=1;IsSnapToTickEnabled=true;SmallChange=1;LargeChange=1;Width=174;Height=174;Focusable=true;
        Template=new ControlTemplate(typeof(Slider)){VisualTree=new FrameworkElementFactory(typeof(Grid))};
        System.Windows.Automation.AutomationProperties.SetName(this,"Temporary mode duration");ToolTip="Drag around the dial, use the duration buttons, or press the arrow keys.";
        ValueChanged+=(s,e)=>{double target=Value;if(IsMouseCaptured || DesktopMotion.KeyboardInput() || !IsVisible)DesktopMotion.Snap(this,DisplayStepProperty,target);else DesktopMotion.To(this,DisplayStepProperty,target);};
        IsEnabledChanged+=(s,e)=>InvalidateVisual();
        DesktopTheme.Changed+=ThemeChanged;Unloaded+=(s,e)=>{DesktopTheme.Changed-=ThemeChanged;DesktopMotion.Snap(this,DisplayStepProperty,Value);};Loaded+=(s,e)=>{DesktopTheme.Changed-=ThemeChanged;DesktopTheme.Changed+=ThemeChanged;DesktopMotion.Snap(this,DisplayStepProperty,Value);};
    }
    internal void Detach(){DesktopTheme.Changed-=ThemeChanged;DesktopMotion.Snap(this,DisplayStepProperty,Value);}
    void ThemeChanged(){onMajor=onMinor=offMajor=offMinor=null;labelIndex=-1;InvalidateVisual();}
    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e){if(!IsEnabled)return;Focus();CaptureMouse();Pick(e.GetPosition(this));e.Handled=true;}
    protected override void OnPreviewMouseMove(MouseEventArgs e){if(IsMouseCaptured && e.LeftButton==MouseButtonState.Pressed){Pick(e.GetPosition(this));e.Handled=true;}}
    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e){if(IsMouseCaptured){ReleaseMouseCapture();e.Handled=true;}}
    void Pick(Point p){double angle=Math.Atan2(p.Y-87,p.X-87)*180/Math.PI-135;if(angle<0)angle+=360;if(angle>270)angle=angle>315 ? 0 : 270;if((p.X-87)*(p.X-87)+(p.Y-87)*(p.Y-87)<1024)return;Value=Math.Round(angle/45);}
    static Point At(double degrees,double radius){double angle=degrees*Math.PI/180;return new Point(87+Math.Cos(angle)*radius,87+Math.Sin(angle)*radius);}
    protected override void OnRender(DrawingContext dc){
        base.OnRender(dc);dc.PushOpacity(IsEnabled ? 1 : .5);
        dc.DrawEllipse(ThemeMaterials.Control ?? DesktopTheme.B("Raised"),new Pen(DesktopTheme.B("Border"),1),new Point(87,87),77,77);
        dc.DrawEllipse(ThemeMaterials.Face ?? DesktopTheme.B("Surface"),new Pen(DesktopTheme.B("Border"),.6),new Point(87,87),64,64);
        double selected=(double)GetValue(DisplayStepProperty);
        if(onMajor==null){onMajor=new Pen(accent,2);onMinor=new Pen(accent,1);offMajor=new Pen(DesktopTheme.B("Border"),2);offMinor=new Pen(DesktopTheme.B("Border"),1);}
        for(int i=0;i<tickInner.Length;i++){bool on=i<=selected*9;dc.DrawLine(on ? i%9==0 ? onMajor : onMinor : i%9==0 ? offMajor : offMinor,tickInner[i],tickOuter[i]);}
        Point point=At(135+selected*45,56);dc.DrawEllipse(accent,null,point,4,4);
        int index=(int)Value;
        double dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;if(labelIndex!=index || labelDpi!=dpi){labelIndex=index;labelDpi=dpi;numberText=Text(labels[index],32,DesktopTheme.B("Text"),dpi);unitText=Text(index==0 ? "seconds" : index==6 ? "hour" : "minute"+(index==1 ? "" : "s"),11,DesktopTheme.B("Muted"),dpi);}
        dc.DrawText(numberText,new Point((174-numberText.Width)/2,64));dc.DrawText(unitText,new Point((174-unitText.Width)/2,104));
        if(IsKeyboardFocused)dc.DrawEllipse(null,new Pen(accent,1.5),new Point(87,87),82,82);dc.Pop();
    }
    static FormattedText Text(string value,double size,Brush brush,double dpi){return new FormattedText(value,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,brush,dpi);}
}

internal sealed class SidebarSelectionMotion {
    readonly Grid host;readonly Border highlight;RadioButton selected;
    internal SidebarSelectionMotion(Window owner){
        host=owner.FindName("SettingsNavigation") as Grid;highlight=owner.FindName("SettingsSelection") as Border;
        if(host==null || highlight==null)return;
        selected=owner.FindName("CategoryAudio") as RadioButton;
        host.Loaded+=(s,e)=>Move(true);host.SizeChanged+=(s,e)=>Move(true);host.IsVisibleChanged+=(s,e)=>{if(host.IsVisible)Refresh();};
    }
    internal void Select(RadioButton field,bool immediate){selected=field;Move(immediate);if(immediate || DesktopMotion.KeyboardInput() || !field.IsVisible)return;var content=field.Content as DockPanel;if(content==null || content.Children.Count==0)return;var icon=content.Children[0] as FrameworkElement;if(icon==null)return;var scale=icon.RenderTransform as ScaleTransform;if(scale==null || scale.IsFrozen){scale=new ScaleTransform(1,1);icon.RenderTransform=scale;icon.RenderTransformOrigin=new Point(.5,.5);}DesktopMotion.Impulse(scale,ScaleTransform.ScaleXProperty,1.8);DesktopMotion.Impulse(scale,ScaleTransform.ScaleYProperty,1.8);}
    internal void Refresh(){if(host!=null)host.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>Move(true)));}
    void Move(bool immediate){if(host==null || highlight==null || selected==null)return;if(selected.Visibility!=Visibility.Visible || selected.ActualHeight<=0){highlight.Visibility=Visibility.Hidden;return;}var point=selected.TranslatePoint(new Point(0,0),host);highlight.Visibility=Visibility.Visible;var position=DesktopMotion.Translation(highlight);if(immediate || DesktopMotion.KeyboardInput()){DesktopMotion.Snap(position,TranslateTransform.YProperty,point.Y);DesktopMotion.Snap(highlight,FrameworkElement.HeightProperty,selected.ActualHeight);}else{DesktopMotion.To(position,TranslateTransform.YProperty,point.Y);DesktopMotion.To(highlight,FrameworkElement.HeightProperty,selected.ActualHeight);}}
}

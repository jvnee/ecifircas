using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

internal sealed class EqualizerSliders {
    static readonly Style FaderStyle=(Style)System.Windows.Markup.XamlReader.Parse(@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>
 <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'>
  <Grid Width='40' Background='Transparent'>
   <Border Width='4' Background='{DynamicResource Border}' CornerRadius='2' Margin='0,8'/>
   <Border Height='1' Background='{DynamicResource Muted}' Width='16' VerticalAlignment='Center'/>
   <TickBar Placement='Left' Minimum='-18' Maximum='18' TickFrequency='3' Fill='{DynamicResource Muted}' Width='6' HorizontalAlignment='Left' Margin='6,8,0,8' Opacity='.5' IsHitTestVisible='False'/>
   <Track x:Name='PART_Track' Orientation='Vertical' Minimum='{TemplateBinding Minimum}' Maximum='{TemplateBinding Maximum}' Value='{TemplateBinding Value}'>
    <Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
    <Track.Thumb><Thumb Width='26' Height='16'><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='{DynamicResource Accent}' BorderBrush='{DynamicResource Border}' BorderThickness='1' CornerRadius='6'><Border Height='2' Width='10' Background='{DynamicResource AccentText}' CornerRadius='1' VerticalAlignment='Center'/></Border></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
    <Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
   </Track>
  </Grid><ControlTemplate.Triggers><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.35'/></Trigger></ControlTemplate.Triggers>
 </ControlTemplate></Setter.Value></Setter>
</Style>");
    internal readonly ScrollViewer View;
    readonly StackPanel row=new StackPanel{Orientation=Orientation.Horizontal};
    readonly List<Slider> sliders=new List<Slider>();
    readonly List<TextBlock> labels=new List<TextBlock>();
    readonly List<TextBox> values=new List<TextBox>();
    readonly List<Border> cards=new List<Border>();
    internal Action<int,double> Edit;
    internal Action<int> Select;
    internal Action EndEdit;
    bool painting;
    bool snap;
    internal bool Snap {
        get{return snap;}
        set{snap=value;foreach(var slider in sliders){slider.TickFrequency=.5;slider.IsSnapToTickEnabled=value;}}
    }

    internal EqualizerSliders(){
        View=new ScrollViewer{Content=row,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(0,8,0,12)};
        View.Resources[typeof(ScrollBar)]=System.Windows.Markup.XamlReader.Parse(@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>
 <Setter Property='Height' Value='10'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
  <Track x:Name='PART_Track' Orientation='Horizontal' Minimum='{TemplateBinding Minimum}' Maximum='{TemplateBinding Maximum}' Value='{TemplateBinding Value}' ViewportSize='{TemplateBinding ViewportSize}' Margin='0,3'>
   <Track.DecreaseRepeatButton><RepeatButton Command='{x:Static ScrollBar.PageLeftCommand}' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
   <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='{DynamicResource Muted}' CornerRadius='3' Opacity='.45'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
   <Track.IncreaseRepeatButton><RepeatButton Command='{x:Static ScrollBar.PageRightCommand}' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
  </Track>
 </ControlTemplate></Setter.Value></Setter>
</Style>");
        View.PreviewMouseUp+=(s,e)=>{if(EndEdit!=null)EndEdit();};
        View.PreviewKeyUp+=(s,e)=>{if(EndEdit!=null)EndEdit();};
    }

    internal void Paint(EqPreset preset,int selected=-1){
        painting=true;
        try{
            if(sliders.Count!=preset.Bands.Count){
                row.Children.Clear();sliders.Clear();labels.Clear();values.Clear();cards.Clear();
                for(int i=0;i<preset.Bands.Count;i++)AddBand(i);
            }
            for(int i=0;i<sliders.Count;i++){
                var band=preset.Bands[i];
                bool hasGain=band.Kind!="HPQ" && band.Kind!="LPQ";
                sliders[i].Value=band.Gain;
                sliders[i].IsEnabled=band.Enabled && hasGain;
                labels[i].Text=Frequency(band.Frequency);
                if(!values[i].IsKeyboardFocusWithin)values[i].Text=hasGain ? band.Gain.ToString("+0.0;-0.0;0.0",CultureInfo.InvariantCulture) : "Cut";
                values[i].IsEnabled=hasGain;
                cards[i].SetResourceReference(Border.BorderBrushProperty,i==selected ? "Muted" : "Border");
                sliders[i].ToolTip=band.Frequency.ToString("0.#",CultureInfo.InvariantCulture)+" Hz · "+band.Kind+" · Q "+band.Q.ToString("0.##",CultureInfo.InvariantCulture);
                System.Windows.Automation.AutomationProperties.SetName(sliders[i],"Filter "+(i+1)+", "+band.Frequency.ToString("0.#",CultureInfo.InvariantCulture)+" Hz gain in decibels");
            }
        }finally{painting=false;}
    }

    static string Frequency(double hz){return hz>=1000 ? (hz/1000).ToString("0.#",CultureInfo.InvariantCulture)+"k" : hz.ToString("0.#",CultureInfo.InvariantCulture);}

    void AddBand(int index){
        var column=new StackPanel{Width=58,Margin=new Thickness(4,12,4,12)};
        var label=new TextBlock{HorizontalAlignment=HorizontalAlignment.Center,FontSize=12,Height=20,Margin=new Thickness(0,0,0,12)};
        label.SetResourceReference(TextBlock.ForegroundProperty,"Text");
        var slider=new Slider{Style=FaderStyle,Minimum=-18,Maximum=18,SmallChange=.5,LargeChange=3,TickFrequency=3,IsSnapToTickEnabled=false,Orientation=Orientation.Vertical,Height=164,Width=40,HorizontalAlignment=HorizontalAlignment.Center,IsMoveToPointEnabled=true};
        slider.TickFrequency=.5;slider.IsSnapToTickEnabled=snap;
        slider.SetResourceReference(Slider.ForegroundProperty,"Text");
        var value=new TextBox{HorizontalContentAlignment=HorizontalAlignment.Center,FontSize=11,Margin=new Thickness(0,14,0,0),Padding=new Thickness(2,6,2,6),ToolTip="Gain in dB, from -18 to +18. Press Enter to apply."};
        value.SetResourceReference(TextBox.ForegroundProperty,"Text");
        value.SetResourceReference(TextBox.BackgroundProperty,"Raised");
        value.SetResourceReference(TextBox.BorderBrushProperty,"Border");
        System.Windows.Automation.AutomationProperties.SetName(value,"Filter "+(index+1)+" gain in decibels");
        Action commit=()=>{
            if(painting)return;
            double number;
            if(double.TryParse(value.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out number) && !double.IsNaN(number) && !double.IsInfinity(number) && number>=-18 && number<=18){slider.Value=Math.Round(number*10)/10;if(EndEdit!=null)EndEdit();value.ToolTip="Gain in dB, from -18 to +18. Press Enter to apply.";}
            else{value.Text=slider.Value.ToString("+0.0;-0.0;0.0",CultureInfo.InvariantCulture);value.ToolTip="Enter a gain from -18 to +18 dB.";}
        };
        value.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){commit();e.Handled=true;}else if(e.Key==Key.Escape){value.Text=slider.Value.ToString("+0.0;-0.0;0.0",CultureInfo.InvariantCulture);e.Handled=true;}};
        value.LostKeyboardFocus+=(s,e)=>commit();
        slider.ValueChanged+=(s,e)=>{if(!painting && Edit!=null)Edit(index,Math.Round(e.NewValue*10)/10);};
        slider.AddHandler(Thumb.DragCompletedEvent,new DragCompletedEventHandler((s,e)=>{if(EndEdit!=null)EndEdit();}));
        slider.MouseDoubleClick+=(s,e)=>{slider.Value=0;if(EndEdit!=null)EndEdit();e.Handled=true;};
        var unit=new TextBlock{Text="dB",FontSize=10,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,5,0,0)};
        unit.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
        column.Children.Add(label);column.Children.Add(slider);column.Children.Add(value);column.Children.Add(unit);
        var card=new Border{Child=column,CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1),Margin=new Thickness(0,2,6,2)};
        card.SetResourceReference(Border.BackgroundProperty,"Surface");
        card.PreviewMouseDown+=(s,e)=>{if(Select!=null)Select(index);};
        row.Children.Add(card);cards.Add(card);
        sliders.Add(slider);labels.Add(label);values.Add(value);
    }
}

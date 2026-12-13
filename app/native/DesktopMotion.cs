using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

internal sealed class ScalarSpring {
    internal double Value,Velocity,Target;
    internal ScalarSpring(double value){Value=Target=value;}
    internal void Advance(double seconds){
        if(seconds<=0)return;
        double omega=22,offset=Value-Target,decay=Math.Exp(-omega*seconds),bend=Velocity+omega*offset;
        Value=Target+(offset+bend*seconds)*decay;
        Velocity=(Velocity-omega*bend*seconds)*decay;
    }
    internal bool Settled {get{return Math.Abs(Value-Target)<.0005 && Math.Abs(Velocity)<.005;}}
}

// One display callback for active transitions only. Retargeting retains position and velocity.
internal static class DesktopMotion {
    sealed class Track {internal DependencyObject Owner;internal DependencyProperty Property;internal ScalarSpring Spring;}
    static readonly List<Track> tracks=new List<Track>();
    static readonly Stopwatch clock=Stopwatch.StartNew();
    static double last;
    static bool hooked,registered;
    internal static bool Reduced;
    internal static Window Host;
    internal static bool Enabled {get{return !Reduced && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;}}
    internal static bool KeyboardInput(){return InputManager.Current.MostRecentInputDevice is KeyboardDevice;}
    internal static int ActiveCount {get{return tracks.Count;}}
    internal static void Snap(DependencyObject owner,DependencyProperty property,double target){
        tracks.RemoveAll(x=>ReferenceEquals(x.Owner,owner) && x.Property==property);owner.SetValue(property,target);StopWhenIdle();
    }
    internal static void To(DependencyObject owner,DependencyProperty property,double target){
        Track track=tracks.Find(x=>ReferenceEquals(x.Owner,owner) && x.Property==property);
        if(!Enabled){Snap(owner,property,target);return;}
        if(track==null){double value=(double)owner.GetValue(property);if(Math.Abs(value-target)<.0005)return;track=new Track{Owner=owner,Property=property,Spring=new ScalarSpring(value)};tracks.Add(track);}
        track.Spring.Target=target;Start();
    }
    internal static void Impulse(DependencyObject owner,DependencyProperty property,double velocity){
        if(!Enabled)return;
        Track track=tracks.Find(x=>ReferenceEquals(x.Owner,owner) && x.Property==property);
        if(track==null){track=new Track{Owner=owner,Property=property,Spring=new ScalarSpring((double)owner.GetValue(property))};tracks.Add(track);}
        track.Spring.Velocity+=velocity;Start();
    }
    static void Start(){if(hooked)return;last=clock.Elapsed.TotalSeconds;CompositionTarget.Rendering+=Frame;hooked=true;}
    static void Frame(object sender,EventArgs args){
        double now=clock.Elapsed.TotalSeconds,dt=Math.Min(.1,Math.Max(0,now-last));last=now;
        for(int i=tracks.Count-1;i>=0;i--){var track=tracks[i];track.Spring.Advance(dt);if(track.Spring.Settled){track.Spring.Value=track.Spring.Target;track.Spring.Velocity=0;tracks.RemoveAt(i);}track.Owner.SetValue(track.Property,track.Spring.Value);}
        StopWhenIdle();
    }
    static void StopWhenIdle(){if(tracks.Count==0 && hooked){CompositionTarget.Rendering-=Frame;hooked=false;}}
    internal static void Stop(){foreach(var track in tracks)track.Owner.SetValue(track.Property,track.Spring.Target);tracks.Clear();StopWhenIdle();}
    internal static void Navigate(FrameworkElement incoming,FrameworkElement outgoing,bool immediate){
        if(incoming.Visibility==Visibility.Visible && incoming.IsEnabled && outgoing.Visibility==Visibility.Collapsed){if(immediate)Snap(incoming,UIElement.OpacityProperty,1);return;}
        // Only one page paints at a time: overlapping text is unreadable during a crossfade.
        outgoing.Visibility=Visibility.Collapsed;incoming.Visibility=Visibility.Visible;
        incoming.IsHitTestVisible=true;outgoing.IsHitTestVisible=false;
        incoming.IsEnabled=true;outgoing.IsEnabled=false;
        var next=Translation(incoming);var old=Translation(outgoing);
        if(immediate || !Enabled){Snap(incoming,UIElement.OpacityProperty,1);Snap(outgoing,UIElement.OpacityProperty,0);Snap(next,TranslateTransform.XProperty,0);Snap(old,TranslateTransform.XProperty,0);outgoing.Visibility=Visibility.Collapsed;return;}
        Snap(outgoing,UIElement.OpacityProperty,0);Snap(old,TranslateTransform.XProperty,0);Snap(next,TranslateTransform.XProperty,0);
        Snap(incoming,UIElement.OpacityProperty,.78);To(incoming,UIElement.OpacityProperty,1);
    }
    internal static TranslateTransform Translation(FrameworkElement element){var value=element.RenderTransform as TranslateTransform;if(value==null || value.IsFrozen){value=new TranslateTransform();element.RenderTransform=value;}return value;}
    internal static void Register(Window window){
        Host=window;if(registered)return;registered=true;
        EventManager.RegisterClassHandler(typeof(ButtonBase),Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler(Press),true);
        EventManager.RegisterClassHandler(typeof(ButtonBase),Mouse.PreviewMouseUpEvent,new MouseButtonEventHandler(Release),true);
        EventManager.RegisterClassHandler(typeof(ButtonBase),Mouse.MouseLeaveEvent,new MouseEventHandler(Leave),true);
        EventManager.RegisterClassHandler(typeof(ButtonBase),UIElement.LostMouseCaptureEvent,new MouseEventHandler(Leave),true);
        EventManager.RegisterClassHandler(typeof(CheckBox),FrameworkElement.LoadedEvent,new RoutedEventHandler(SwitchLoaded),true);
        EventManager.RegisterClassHandler(typeof(CheckBox),ToggleButton.CheckedEvent,new RoutedEventHandler(SwitchChanged),true);
        EventManager.RegisterClassHandler(typeof(CheckBox),ToggleButton.UncheckedEvent,new RoutedEventHandler(SwitchChanged),true);
    }
    static void SwitchLoaded(object sender,RoutedEventArgs args){Switch(sender,true);}
    static void SwitchChanged(object sender,RoutedEventArgs args){Switch(sender,false);}
    static void Switch(object sender,bool immediate){
        var field=sender as CheckBox;if(field==null || !field.IsLoaded || Window.GetWindow(field)!=Host)return;
        var thumb=field.Template.FindName("thumb",field) as FrameworkElement;if(thumb==null)return;
        thumb.HorizontalAlignment=HorizontalAlignment.Left;
        var track=VisualTreeHelper.GetParent(thumb) as FrameworkElement;
        double travel=track==null ? 0 : Math.Max(0,track.ActualWidth-thumb.ActualWidth-thumb.Margin.Left-thumb.Margin.Right);
        var transform=Translation(thumb);double target=field.IsChecked==true ? travel : 0;
        if(immediate || !field.IsEnabled || KeyboardInput())Snap(transform,TranslateTransform.XProperty,target);else To(transform,TranslateTransform.XProperty,target);
    }
    static void Press(object sender,MouseButtonEventArgs args){if(args.ChangedButton==MouseButton.Left)Scale(sender,.975);}
    static void Release(object sender,MouseButtonEventArgs args){Scale(sender,1);}
    static void Leave(object sender,MouseEventArgs args){Scale(sender,1);}
    static void Scale(object value,double scale){
        var element=value as FrameworkElement;if(element==null || Window.GetWindow(element)!=Host || (!element.IsEnabled && scale!=1))return;
        var transform=element.RenderTransform as ScaleTransform;
        if(transform==null || transform.IsFrozen){transform=new ScaleTransform(1,1);element.RenderTransform=transform;element.RenderTransformOrigin=new Point(.5,.5);}
        To(transform,ScaleTransform.ScaleXProperty,scale);To(transform,ScaleTransform.ScaleYProperty,scale);
    }
}

internal sealed class SelectionMotion {
    readonly Grid host;
    readonly Border highlight;
    readonly RadioButton[] buttons;
    int selected;
    internal SelectionMotion(Grid host,Border highlight,RadioButton[] buttons){
        this.host=host;this.highlight=highlight;this.buttons=buttons;
        for(int i=0;i<buttons.Length;i++){int index=i;buttons[i].Checked+=(s,e)=>Move(index,false);}
        host.SizeChanged+=(s,e)=>Move(selected,true);
        host.Loaded+=(s,e)=>{for(int i=0;i<buttons.Length;i++)if(buttons[i].IsChecked==true){selected=i;break;}Move(selected,true);};
    }
    void Move(int index,bool immediate){
        selected=index;if(host.ActualWidth<=0)return;
        highlight.Width=Math.Max(0,host.ActualWidth/buttons.Length-4);
        var position=DesktopMotion.Translation(highlight);
        if(immediate || DesktopMotion.KeyboardInput())DesktopMotion.Snap(position,TranslateTransform.XProperty,index*host.ActualWidth/buttons.Length+2);
        else DesktopMotion.To(position,TranslateTransform.XProperty,index*host.ActualWidth/buttons.Length+2);
        if(!immediate && DesktopMotion.Enabled && !DesktopMotion.KeyboardInput() && buttons[index].Content is FrameworkElement){
            var content=(FrameworkElement)buttons[index].Content;
            var scale=content.RenderTransform as ScaleTransform;
            if(scale==null || scale.IsFrozen){scale=new ScaleTransform(1,1);content.RenderTransform=scale;content.RenderTransformOrigin=new Point(.5,.5);}
            DesktopMotion.Impulse(scale,ScaleTransform.ScaleXProperty,1.5);DesktopMotion.Impulse(scale,ScaleTransform.ScaleYProperty,1.5);
        }
    }
}

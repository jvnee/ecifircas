using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

internal static class NoiseControlMotion {
    internal static void Attach(RadioButton field,System.Windows.Shapes.Path icon,int mode){
        var scale=new ScaleTransform(1,1,12,12);var rotation=new RotateTransform(0,12,12);
        var transforms=new TransformGroup();transforms.Children.Add(scale);transforms.Children.Add(rotation);icon.RenderTransform=transforms;
        Action<bool> paint=selected=>{
            double opacity=selected ? 1 : .72;
            bool animate=field.IsVisible && field.IsLoaded && !DesktopShell.KeyboardInput() && DesktopMotion.Enabled;
            if(!animate){DesktopMotion.Snap(icon,UIElement.OpacityProperty,opacity);DesktopMotion.Snap(scale,ScaleTransform.ScaleXProperty,1);DesktopMotion.Snap(scale,ScaleTransform.ScaleYProperty,1);DesktopMotion.Snap(rotation,RotateTransform.AngleProperty,0);return;}
            DesktopMotion.To(icon,UIElement.OpacityProperty,opacity);
            if(selected){DesktopMotion.Impulse(scale,ScaleTransform.ScaleXProperty,4);DesktopMotion.Impulse(scale,ScaleTransform.ScaleYProperty,4);if(mode>0)DesktopMotion.Impulse(rotation,RotateTransform.AngleProperty,mode==2 ? 540 : -220);}
        };
        field.Checked+=(s,e)=>paint(true);field.Unchecked+=(s,e)=>paint(false);field.Loaded+=(s,e)=>paint(field.IsChecked==true);
    }
}

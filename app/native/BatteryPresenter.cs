using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

internal static class BatteryPresenter {
    internal static Color ColorFor(int? percent){return percent.HasValue ? percent.Value<=20 ? Color.FromRgb(234,76,78) : percent.Value<=35 ? Color.FromRgb(228,173,48) : Color.FromRgb(56,180,109) : DesktopTheme.TextColor;}
    internal static void Paint(Border fill,TextBlock label,int? percent,double maximum){
        int? value=percent.HasValue ? (int?)Math.Max(0,Math.Min(100,percent.Value)) : null;
        Color color=ColorFor(value);var existing=fill.Background as SolidColorBrush;
        if(existing==null || existing.Color!=color)fill.Background=new SolidColorBrush(color);
        label.Foreground=Brushes.Black;
        double target=(value??0)*maximum/100;
        if(!DesktopMotion.Enabled || !fill.IsVisible)DesktopMotion.Snap(fill,FrameworkElement.WidthProperty,target);else DesktopMotion.To(fill,FrameworkElement.WidthProperty,target);
        label.Text=value.HasValue ? value.Value.ToString() : "-";
    }
}

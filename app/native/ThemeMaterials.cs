using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

// Visual materials stay in the desktop layer. No window transparency or audio changes are required.
internal static class ThemeMaterials {
    internal static Brush Face {get;private set;}
    internal static Brush Control {get;private set;}
    internal static bool Known(string value){return value=="original" || value=="glass" || value=="soft" || value=="matte" || value=="paper" || value=="alloy";}
    internal static string Effective(string requested){return Effective(requested,SystemParameters.HighContrast);}
    internal static string Effective(string requested,bool highContrast){return highContrast ? "original" : Known(requested) ? requested : "original";}
    internal static void Attach(Window window){
        Action update=()=>Apply(window);DesktopTheme.Changed+=update;window.Closed+=(s,e)=>DesktopTheme.Changed-=update;
        window.SetResourceReference(Window.BackgroundProperty,"MaterialBackdrop");Apply(window);
    }
    internal static void Apply(Window window){
        string style=Effective(DesktopTheme.Material);bool dark=DesktopTheme.Dark;
        Color[] c=DesktopTheme.Colors(dark,DesktopTheme.PaletteId,DesktopTheme.AccentHex,DesktopTheme.TintHex);
        Brush face=DesktopTheme.B("Surface"),edge=DesktopTheme.B("Border"),control=DesktopTheme.B("Raised"),backdrop=DesktopTheme.B("Window");Effect shadow=null;
        if(style=="glass"){
            face=Gradient(Alpha(c[1],dark ? 237 : 226),Alpha(c[1],dark ? 221 : 195),new Point(0,0),new Point(1,1));
            edge=Gradient(Alpha(Colors.White,dark ? 100 : 255),Alpha(c[6],125),new Point(0,0),new Point(1,1));
            control=Gradient(Alpha(c[1],220),Alpha(c[2],210),new Point(0,0),new Point(0,1));
            backdrop=GlassBackdrop(c,dark);
            if((RenderCapability.Tier>>16)>0)shadow=Shadow(dark ? .18 : .09,14,3);
        }else if(style=="soft"){
            face=Gradient(ThemeColors.Mix(c[1],Colors.White,dark ? .035 : .0),ThemeColors.Mix(c[1],c[2],.35),new Point(0,0),new Point(0,1));
            control=Gradient(ThemeColors.Mix(c[2],Colors.Black,dark ? .08 : .035),ThemeColors.Mix(c[1],c[2],.45),new Point(0,0),new Point(0,1));
            edge=Gradient(Alpha(Colors.White,dark ? 35 : 230),Alpha(c[6],180),new Point(0,0),new Point(1,1));
            backdrop=Gradient(c[0],ThemeColors.Mix(c[0],c[2],.30),new Point(0,0),new Point(1,1));
            if((RenderCapability.Tier>>16)>0)shadow=Shadow(dark ? .20 : .08,10,3);
        }
        if(style=="matte"){
            face=new SolidColorBrush(ThemeColors.Mix(c[1],c[2],.24));control=new SolidColorBrush(ThemeColors.Mix(c[2],c[0],.18));edge=new SolidColorBrush(c[6]);
        }else if(style=="paper"){
            face=Texture(c,dark,false);control=Gradient(ThemeColors.Mix(c[2],c[0],.25),c[1],new Point(0,0),new Point(0,1));edge=new SolidColorBrush(c[6]);
            backdrop=new SolidColorBrush(ThemeColors.Mix(c[0],Color.FromRgb(177,158,126),dark ? .025 : .045));
        }else if(style=="alloy"){
            face=Texture(c,dark,true);control=Gradient(ThemeColors.Mix(c[2],Colors.Black,.025),c[1],new Point(0,0),new Point(0,1));
            edge=Gradient(Alpha(Colors.White,dark ? 95 : 255),Alpha(c[6],230),new Point(0,0),new Point(0,1));backdrop=Gradient(c[0],c[2],new Point(0,0),new Point(1,1));if((RenderCapability.Tier>>16)>0)shadow=Shadow(dark ? .20 : .10,6,2);
        }
        foreach(var brush in new[]{face,edge,control,backdrop})if(brush.CanFreeze)brush.Freeze();
        Face=face;Control=control;window.Resources["CardSurface"]=face;window.Resources["CardEdge"]=edge;window.Resources["ControlSurface"]=control;window.Resources["CardRadius"]=new CornerRadius(style=="glass" ? 25 : style=="soft" ? 22 : style=="paper" ? 7 : style=="matte" || style=="alloy" ? 12 : 20);window.Resources["CardStroke"]=new Thickness(style=="original" ? 0 : 1);window.Resources["CardShadow"]=shadow;window.Resources["MaterialBackdrop"]=backdrop;
    }
    internal static Brush Sample(string style,Color[] c,bool dark){if(style=="glass")return Gradient(Alpha(c[1],225),Alpha(c[10],65),new Point(0,0),new Point(1,1));if(style=="soft")return Gradient(c[1],c[2],new Point(0,0),new Point(0,1));if(style=="paper" || style=="alloy")return Texture(c,dark,style=="alloy");if(style=="matte")return new SolidColorBrush(ThemeColors.Mix(c[1],c[2],.24));return new SolidColorBrush(c[1]);}
    static Brush Texture(Color[] c,bool dark,bool metal){
        if(metal){
            var sheen=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(0,1)};sheen.GradientStops.Add(new GradientStop(ThemeColors.Mix(c[1],c[2],.60),0));sheen.GradientStops.Add(new GradientStop(c[1],.33));sheen.GradientStops.Add(new GradientStop(ThemeColors.Mix(c[1],c[2],.24),.63));sheen.GradientStops.Add(new GradientStop(c[2],1));sheen.Freeze();return sheen;
        }
        var drawing=new DrawingGroup();using(var dc=drawing.Open()){
            dc.DrawRectangle(new SolidColorBrush(ThemeColors.Mix(c[1],Color.FromRgb(179,158,120),dark ? .025 : .045)),null,new Rect(0,0,48,48));
            var ink=new SolidColorBrush(Alpha(dark ? Colors.White : Colors.Black,9));ink.Freeze();var pen=new Pen(ink,.35);pen.Freeze();
            for(int i=0;i<40;i++){double x=(i*17)%47,y=(i*29)%47;dc.DrawLine(pen,new Point(x,y),new Point(Math.Min(48,x+1+i%4),y+.4));}
        }drawing.Freeze();var brush=new DrawingBrush(drawing){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,48,48),ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,48,48),Stretch=Stretch.Fill};brush.Freeze();return brush;
    }
    static Color Alpha(Color c,int value){return Color.FromArgb((byte)value,c.R,c.G,c.B);}
    static Brush Gradient(Color start,Color end,Point from,Point to){var brush=new LinearGradientBrush(start,end,0){StartPoint=from,EndPoint=to};brush.Freeze();return brush;}
    static Effect Shadow(double opacity,double blur,double depth){var effect=new DropShadowEffect{Color=Colors.Black,Opacity=opacity,BlurRadius=blur,ShadowDepth=depth,Direction=270,RenderingBias=RenderingBias.Performance};effect.Freeze();return effect;}
    static Brush GlassBackdrop(Color[] c,bool dark){
        var group=new DrawingGroup();using(var dc=group.Open()){
            dc.DrawRectangle(new SolidColorBrush(c[0]),null,new Rect(0,0,1,1));
            var glow=new RadialGradientBrush(Alpha(c[10],dark ? 60 : 38),Alpha(c[10],0));glow.Freeze();dc.DrawEllipse(glow,null,new Point(.92,.15),.62,.55);
            Color tint;ThemeColors.Parse(DesktopTheme.TintHex,out tint);var second=new RadialGradientBrush(Alpha(tint,dark ? 43 : 60),Alpha(tint,0));second.Freeze();dc.DrawEllipse(second,null,new Point(.18,.80),.60,.60);
        }group.Freeze();var brush=new DrawingBrush(group){Viewbox=new Rect(0,0,1,1),ViewboxUnits=BrushMappingMode.Absolute,Stretch=Stretch.Fill};brush.Freeze();return brush;
    }
}

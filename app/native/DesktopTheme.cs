using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Data;
using Microsoft.Win32;

internal static class DesktopTheme {
    static DesktopTheme(){
        BrandMotion.MotionEnabled=()=>DesktopMotion.Enabled;
        BrandMotion.TextColor=()=>TextColor;
        Changed+=BrandMotion.NotifyPaletteChanged;
        MotionChanged+=BrandMotion.NotifyMotionChanged;
    }
    static readonly string[] roles={"Window","Surface","Raised","Selected","Text","Muted","Border","Ink","OnInk","Hover","Accent","AccentSoft","AccentText"};
    static readonly string[] light={"#F6F6F5","#FFFFFF","#EFEFEE","#E2E2E0","#181819","#6C6C70","#DEDEDE","#29292B","#FFFFFF","#E9E9E7"};
    static readonly string[] dark={"#141416","#1D1D20","#26262A","#3A3A40","#F2F2F0","#A5A5AC","#36363B","#E2E2E3","#171719","#303035"};
    static readonly Dictionary<string,SolidColorBrush> brushes=new Dictionary<string,SolidColorBrush>();
    sealed class ConstantOpacity {public double Value {get{return 1;}}}
    static readonly ConstantOpacity opacity=new ConstantOpacity();
    internal static event Action Changed;
    internal static event Action MotionChanged;
    internal static bool Dark;
    internal static string Mode="Light";
    internal static string PaletteId="classic",AccentHex="#4571D3",TintHex="#8B929F",Material="original";
    internal static Color TextColor {get{return B("Text").Color;}}
    internal static SolidColorBrush B(string role){
        if(brushes.Count==0)for(int i=0;i<roles.Length;i++){
            var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(i<10 ? light[i] : i==10 ? "#4571D3" : i==11 ? "#E8EDFA" : "#FFFFFF"));
            // Resource dictionaries may freeze shared brushes. A constant binding
            // keeps the live palette mutable without a permanent animation clock.
            BindingOperations.SetBinding(brush,SolidColorBrush.OpacityProperty,new Binding("Value"){Source=opacity,Mode=BindingMode.OneWay});
            brushes[roles[i]]=brush;
        }
        return brushes[role];
    }
    internal static void Attach(Window window){
        foreach(string role in roles)window.Resources[role]=B(role);
        try{using(var key=(Registry.CurrentUser.OpenSubKey(@"Software\ecifircas\Appearance") ?? Registry.CurrentUser.OpenSubKey(@"Software\ecifircas\DesignLab"))){if(key!=null){string saved=key.GetValue("Theme") as string;if(saved=="Light" || saved=="Dark" || saved=="System")Mode=saved;DesktopMotion.Reduced=Equals(key.GetValue("ReducedMotion"),1);string skin=key.GetValue("Palette") as string,a=key.GetValue("Accent") as string,t=key.GetValue("Tint") as string;string material=key.GetValue("Material") as string;if(ThemeMaterials.Known(material))Material=material;Color ignored;if((ThemeCatalog.Known(skin) || skin=="custom") && ThemeColors.Parse(a,out ignored) && ThemeColors.Parse(t,out ignored)){PaletteId=skin;AccentHex=a.ToUpperInvariant();TintHex=t.ToUpperInvariant();}}}}catch(Exception){}
        Apply(Mode,false,false);ThemeMaterials.Attach(window);
        UserPreferenceChangedEventHandler listener=(s,e)=>{if(Mode=="System")window.Dispatcher.BeginInvoke(new Action(()=>Apply("System",true,false)));};
        SystemEvents.UserPreferenceChanged+=listener;
        window.Closed+=(s,e)=>{SystemEvents.UserPreferenceChanged-=listener;DesktopMotion.Stop();};
    }
    internal static void Apply(string mode,bool animate,bool persist){
        Mode=mode;Dark=mode=="Dark" || mode=="System" && SystemDark();
        Color[] values=Colors(Dark,PaletteId,AccentHex,TintHex);
        for(int i=0;i<roles.Length;i++){
            var brush=B(roles[i]);var current=brush.Color;var target=values[i];
            brush.BeginAnimation(SolidColorBrush.ColorProperty,null);brush.Color=target;
            if(animate && DesktopMotion.Enabled)brush.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(current,target,TimeSpan.FromMilliseconds(240)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
        }
        if(persist)Save();if(Changed!=null)Changed();
    }
    internal static void SetMaterial(string value,bool persist){if(!ThemeMaterials.Known(value))throw new ArgumentException("Use a known visual style.");Material=value;Apply(Mode,true,persist);}
    internal static void SetPalette(string id,string accent,string tint,bool persist){
        Color a,t;if((!ThemeCatalog.Known(id) && id!="custom") || !ThemeColors.Parse(accent,out a) || !ThemeColors.Parse(tint,out t))throw new ArgumentException("Use a known palette and RGB colors.");
        PaletteId=id;AccentHex=ThemeColors.Hex(a);TintHex=ThemeColors.Hex(t);Apply(Mode,true,persist);
    }
    internal static Color[] Colors(bool darkMode,string id,string accentHex,string tintHex){
        var source=darkMode ? dark : light;var colors=new Color[13];for(int i=0;i<10;i++)colors[i]=(Color)ColorConverter.ConvertFromString(source[i]);
        Color tint,accent;if(!ThemeColors.Parse(tintHex,out tint))tint=ColorsFallback();if(!ThemeColors.Parse(accentHex,out accent))accent=(Color)ColorConverter.ConvertFromString("#4571D3");
        if(id!="classic"){
            Color white=System.Windows.Media.Colors.White,black=System.Windows.Media.Colors.Black;
            colors[0]=ThemeColors.Mix(darkMode ? black : white,tint,darkMode ? .12 : .075);
            colors[1]=ThemeColors.Mix(darkMode ? black : white,tint,darkMode ? .18 : .015);
            colors[2]=ThemeColors.Mix(darkMode ? black : white,tint,darkMode ? .24 : .12);
            colors[3]=ThemeColors.Mix(colors[2],accent,darkMode ? .19 : .14);
            colors[6]=ThemeColors.Mix(colors[0],darkMode ? white : black,darkMode ? .18 : .15);
            colors[9]=ThemeColors.Mix(colors[2],accent,darkMode ? .12 : .09);
        }
        colors[5]=ThemeColors.Legible(colors[5],colors[2],4.5);colors[10]=ThemeColors.Legible(accent,colors[2],3);colors[11]=ThemeColors.Mix(colors[1],colors[10],darkMode ? .18 : .10);colors[12]=ThemeColors.Contrast(System.Windows.Media.Colors.White,colors[10])>=4.5 ? System.Windows.Media.Colors.White : System.Windows.Media.Colors.Black;return colors;
    }
    static Color ColorsFallback(){return Color.FromRgb(139,146,159);}
    internal static void SetReduced(bool reduced){DesktopMotion.Reduced=reduced;if(reduced){DesktopMotion.Stop();Apply(Mode,false,false);}if(MotionChanged!=null)MotionChanged();Save();}
    static void Save(){try{using(var key=Registry.CurrentUser.CreateSubKey(@"Software\ecifircas\Appearance")){key.SetValue("Theme",Mode);key.SetValue("Material",Material);key.SetValue("Palette",PaletteId);key.SetValue("Accent",AccentHex);key.SetValue("Tint",TintHex);key.SetValue("ReducedMotion",DesktopMotion.Reduced?1:0);}}catch(Exception){}}
    static bool SystemDark(){try{using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))return key!=null && Equals(key.GetValue("AppsUseLightTheme"),0);}catch(Exception){return false;}}
}

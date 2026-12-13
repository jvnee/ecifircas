using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Media;
using Microsoft.Win32;

internal sealed class ThemePalette {
    internal readonly string Id,Name,Tint,Accent;
    internal ThemePalette(string id,string name,string tint,string accent){Id=id;Name=name;Tint=tint;Accent=accent;}
}
internal static class ThemeCatalog {
    internal static readonly ThemePalette[] BuiltIn={
        new ThemePalette("classic","Original","#8B929F","#4571D3"),
        new ThemePalette("porcelain","Porcelain","#A8BBD0","#4269B1"),
        new ThemePalette("linen","Linen","#B9A78A","#926635"),
        new ThemePalette("fern","Fern","#91A99A","#437957"),
        new ThemePalette("iris","Iris","#ABA0C6","#7A59AA"),
        new ThemePalette("rose","Rose","#C2A0A6","#A64E68"),
        new ThemePalette("ocean","Ocean","#8BAFB5","#337D91"),
        new ThemePalette("graphite","Graphite","#87909D","#60758F")
    };
    internal static bool Known(string id){foreach(var item in BuiltIn)if(item.Id==id)return true;return false;}
    const string Path=@"Software\ecifircas\Appearance\Palettes";
    internal static bool ValidName(string value){if(String.IsNullOrWhiteSpace(value) || value.Length>24)return false;foreach(char c in value)if(Char.IsControl(c) || c=='|')return false;return true;}
    internal static string Encode(ThemePalette value){Color ignored;if(!ValidName(value.Name) || !ThemeColors.Parse(value.Accent,out ignored) || !ThemeColors.Parse(value.Tint,out ignored))throw new FormatException("Use a name of up to 24 characters and RGB colors.");return value.Name+"|"+value.Tint+"|"+value.Accent;}
    internal static ThemePalette Decode(string id,string value){Guid key;if(!Guid.TryParseExact(id,"N",out key) || value==null || value.Length>60)return null;var fields=value.Split('|');Color ignored;if(fields.Length!=3 || !ValidName(fields[0]) || !ThemeColors.Parse(fields[1],out ignored) || !ThemeColors.Parse(fields[2],out ignored))return null;return new ThemePalette(id,fields[0],fields[1],fields[2]);}
    internal static List<ThemePalette> Read(){var result=new List<ThemePalette>();try{using(var key=Registry.CurrentUser.OpenSubKey(Path)){if(key!=null)foreach(string name in key.GetValueNames()){if(result.Count==8)break;var value=Decode(name,key.GetValue(name) as string);if(value!=null)result.Add(value);}}}catch(System.Security.SecurityException){}catch(UnauthorizedAccessException){}catch(System.IO.IOException){}return result;}
    internal static void Save(ThemePalette value){string encoded=Encode(value);Guid id;if(!Guid.TryParseExact(value.Id,"N",out id))throw new FormatException("Invalid preset identifier.");using(var key=Registry.CurrentUser.CreateSubKey(Path)){if(key.GetValue(value.Id)==null && key.ValueCount>=8)throw new InvalidOperationException("Keep up to eight custom palettes. Remove one before saving another.");key.SetValue(value.Id,encoded,RegistryValueKind.String);}}
    internal static void Remove(ThemePalette value){Guid id;if(!Guid.TryParseExact(value.Id,"N",out id))return;using(var key=Registry.CurrentUser.OpenSubKey(Path,true))if(key!=null)key.DeleteValue(value.Id,false);}
}
internal static class ThemeColors {
    internal static bool Parse(string value,out Color color){color=Colors.Black;if(value==null || value.Length!=7 || value[0]!='#')return false;uint rgb;if(!UInt32.TryParse(value.Substring(1),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out rgb))return false;color=Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);return true;}
    internal static string Hex(Color c){return "#"+c.R.ToString("X2")+c.G.ToString("X2")+c.B.ToString("X2");}
    internal static Color Mix(Color a,Color b,double amount){return Color.FromRgb((byte)Math.Round(a.R+(b.R-a.R)*amount),(byte)Math.Round(a.G+(b.G-a.G)*amount),(byte)Math.Round(a.B+(b.B-a.B)*amount));}
    static double Channel(byte value){double v=value/255.0;return v<=.04045 ? v/12.92 : Math.Pow((v+.055)/1.055,2.4);}
    static double Luma(Color c){return .2126*Channel(c.R)+.7152*Channel(c.G)+.0722*Channel(c.B);}
    internal static double Contrast(Color a,Color b){double x=Luma(a),y=Luma(b);return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);}
    internal static Color Legible(Color accent,Color surface,double minimum){Color end=Luma(surface)>.4 ? Colors.Black : Colors.White;for(int i=0;i<=100;i++){Color c=Mix(accent,end,i/100.0);if(Contrast(c,surface)>=minimum)return c;}return end;}
    internal static Color Hsv(double hue,double saturation,double value){double h=(hue%360+360)%360/60,c=value*saturation,x=c*(1-Math.Abs(h%2-1)),m=value-c;double r=0,g=0,b=0;if(h<1){r=c;g=x;}else if(h<2){r=x;g=c;}else if(h<3){g=c;b=x;}else if(h<4){g=x;b=c;}else if(h<5){r=x;b=c;}else{r=c;b=x;}return Color.FromRgb((byte)Math.Round((r+m)*255),(byte)Math.Round((g+m)*255),(byte)Math.Round((b+m)*255));}
    internal static void Hsv(Color c,out double hue,out double saturation,out double value){double r=c.R/255.0,g=c.G/255.0,b=c.B/255.0,max=Math.Max(r,Math.Max(g,b)),min=Math.Min(r,Math.Min(g,b)),delta=max-min;value=max;saturation=max==0 ? 0 : delta/max;if(delta==0)hue=0;else if(max==r)hue=60*((g-b)/delta%6);else if(max==g)hue=60*((b-r)/delta+2);else hue=60*((r-g)/delta+4);if(hue<0)hue+=360;}
}

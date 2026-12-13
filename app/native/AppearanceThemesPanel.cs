using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

internal sealed class AppearanceThemesPanel : IDisposable {
    internal readonly StackPanel View=new StackPanel();
    readonly Window owner;
    readonly UniformGrid cards=new UniformGrid{Columns=2};
    readonly UniformGrid materials=new UniformGrid{Columns=3};
    readonly StackPanel saved=new StackPanel();
    readonly TextBox name=new TextBox{MaxLength=24,MinWidth=90,Margin=new Thickness(0,0,10,0)};
    readonly TextBlock note=new TextBlock{FontSize=12,Foreground=DesktopTheme.B("Muted"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,0)};
    readonly Button accent=new Button(),tint=new Button();
    List<ThemePalette> custom;
    ThemeColorPopover picker;
    bool disposed;
    internal AppearanceThemesPanel(Window owner,Action back){
        this.owner=owner;custom=ThemeCatalog.Read();
        var backButton=new Button{Content="‹  Appearance",HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(10,7,10,7),Margin=new Thickness(0,0,0,17)};backButton.Click+=(s,e)=>{ClosePicker();back();};View.Children.Add(backButton);
        View.Children.Add(SettingsSurface.Title("Themes and colors",25));View.Children.Add(Help("Surface styles and color palettes."));
        var modeHost=owner.FindName("ThemeHost") as Border;
        if(modeHost!=null){
            var modeBody=modeHost.Parent as StackPanel;var modeCard=modeBody==null ? null : modeBody.Parent as Border;var parent=modeCard==null ? null : modeCard.Parent as Panel;
            if(modeCard!=null && parent!=null){parent.Children.Remove(modeCard);modeCard.Visibility=Visibility.Visible;modeCard.Margin=new Thickness(0,0,0,16);View.Children.Add(modeCard);}
            if(modeHost.Child==null)modeHost.Child=ModeChoices();
        }
        var finishes=new StackPanel();finishes.Children.Add(SettingsSurface.Eyebrow("VISUAL STYLE"));finishes.Children.Add(materials);View.Children.Add(SettingsSurface.Surface(finishes,false));
        var presets=new StackPanel();presets.Children.Add(SettingsSurface.Eyebrow("BUILT-IN PALETTES"));presets.Children.Add(cards);View.Children.Add(SettingsSurface.Surface(presets,false));
        var edit=new StackPanel();edit.Children.Add(SettingsSurface.Title("Your palette",18));edit.Children.Add(Help("Surface tints follow Light and Dark mode. Control colors adapt to stay visible."));
        accent.Style=tint.Style=ThemeButtonStyle;accent.HorizontalContentAlignment=tint.HorizontalContentAlignment=HorizontalAlignment.Stretch;accent.HorizontalAlignment=tint.HorizontalAlignment=HorizontalAlignment.Stretch;accent.Margin=new Thickness(0,0,0,9);tint.Margin=new Thickness(0,0,0,15);
        edit.Children.Add(accent);edit.Children.Add(tint);accent.Click+=(s,e)=>Pick(accent,true);tint.Click+=(s,e)=>Pick(tint,false);
        edit.Children.Add(new TextBlock{Text="Palette name",FontSize=11,Foreground=DesktopTheme.B("Muted"),Margin=new Thickness(0,0,0,7)});name.Height=40;
        var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});System.Windows.Automation.AutomationProperties.SetName(name,"Custom palette name");name.ToolTip="Name your palette, up to 24 characters";row.Children.Add(name);
        var save=new Button{Content="Save palette",Margin=new Thickness(0),Padding=new Thickness(12,8,12,8)};Grid.SetColumn(save,1);row.Children.Add(save);edit.Children.Add(row);edit.Children.Add(note);
        save.Click+=(s,e)=>{
            string label=name.Text.Trim();if(!ThemeCatalog.ValidName(label)){note.Text="Give the palette a name of up to 24 characters.";return;}
            ThemePalette previous=custom.Find(x=>String.Equals(x.Name,label,StringComparison.OrdinalIgnoreCase));var value=new ThemePalette(previous==null ? Guid.NewGuid().ToString("N") : previous.Id,label,DesktopTheme.TintHex,DesktopTheme.AccentHex);
            try{ThemeCatalog.Save(value);custom=ThemeCatalog.Read();Paint();note.Text="Saved on this PC.";}catch(Exception error){if(!(error is UnauthorizedAccessException || error is System.Security.SecurityException || error is System.IO.IOException || error is InvalidOperationException))throw;note.Text=error is InvalidOperationException ? error.Message : "Could not save the palette on this PC.";}
        };
        View.Children.Add(SettingsSurface.Surface(edit,true));View.Children.Add(SettingsSurface.Disclosure("Saved palettes","Up to eight custom palettes, stored on this PC",saved));
        var reset=new Button{Content="Reset colors",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,4,0,0)};reset.Click+=(s,e)=>{var first=ThemeCatalog.BuiltIn[0];DesktopTheme.SetPalette(first.Id,first.Accent,first.Tint,true);note.Text="Original colors restored. Your saved palettes are retained.";};View.Children.Add(reset);
        DesktopTheme.Changed+=Paint;Paint();
    }
    static Border ModeChoices(){
        bool initializing=true;var grid=new Grid();var fields=new RadioButton[3];var selected=new Border{Background=DesktopTheme.B("Surface"),CornerRadius=new CornerRadius(9),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,2,0,2),IsHitTestVisible=false};Grid.SetColumnSpan(selected,3);grid.Children.Add(selected);string[] titles={"Light","Dark","System"};
        for(int i=0;i<3;i++){int index=i;grid.ColumnDefinitions.Add(new ColumnDefinition());fields[i]=new RadioButton{Content=titles[i],GroupName="theme-mode-"+grid.GetHashCode(),Style=PlaybackPanel.ChoiceStyle,Padding=new Thickness(9,11,9,11)};Grid.SetColumn(fields[i],i);grid.Children.Add(fields[i]);fields[i].Checked+=(s,e)=>{if(!initializing)DesktopTheme.Apply(titles[index],true,true);};}
        new SelectionMotion(grid,selected,fields);for(int i=0;i<3;i++)if(DesktopTheme.Mode==titles[i])fields[i].IsChecked=true;initializing=false;return new Border{Child=grid,Background=DesktopTheme.B("Raised"),CornerRadius=new CornerRadius(12),Padding=new Thickness(3)};
    }
    void Pick(Button anchor,bool isAccent){ClosePicker();Color initial;ThemeColors.Parse(isAccent ? DesktopTheme.AccentHex : DesktopTheme.TintHex,out initial);picker=new ThemeColorPopover(owner,anchor,initial,color=>{DesktopTheme.SetPalette("custom",isAccent ? ThemeColors.Hex(color) : DesktopTheme.AccentHex,isAccent ? DesktopTheme.TintHex : ThemeColors.Hex(color),true);note.Text="Color applied. Save the palette to keep a named copy.";});picker.Open();}
    void ClosePicker(){if(picker!=null){picker.Dispose();picker=null;}}
    void Paint(){
        if(disposed)return;materials.Children.Clear();
        string[] styles={"original","glass","soft","matte","paper","alloy"},names={"Original","Glass","Soft","Matte","Paper","Alloy"},captions={"Flat surfaces","Layered glass","Raised controls","Low sheen","Fine-grain texture","Satin metal"};
        for(int i=0;i<styles.Length;i++){string style=styles[i];var colors=DesktopTheme.Colors(DesktopTheme.Dark,DesktopTheme.PaletteId,DesktopTheme.AccentHex,DesktopTheme.TintHex);var body=new StackPanel();
            var face=new Border{Background=ThemeMaterials.Sample(style,colors,DesktopTheme.Dark),BorderBrush=new SolidColorBrush(colors[6]),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(style=="original" ? 9 : 17),Height=60,Padding=new Thickness(10),Margin=new Thickness(0,0,0,9)};
            var demo=new StackPanel{VerticalAlignment=VerticalAlignment.Center};demo.Children.Add(new Border{Background=new SolidColorBrush(colors[10]),CornerRadius=new CornerRadius(4),Width=26,Height=5,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,9)});demo.Children.Add(new Border{Background=new SolidColorBrush(colors[2]),BorderBrush=new SolidColorBrush(colors[6]),BorderThickness=new Thickness(style=="glass" ? 1 : 0),CornerRadius=new CornerRadius(style=="soft" ? 9 : 5),Height=12});face.Child=demo;body.Children.Add(face);
            body.Children.Add(new TextBlock{Text=names[i],FontSize=12,FontWeight=FontWeights.SemiBold});body.Children.Add(new TextBlock{Text=captions[i],FontSize=10,Foreground=DesktopTheme.B("Muted"),Margin=new Thickness(0,5,0,0)});
            var button=new Button{Content=body,Style=ThemeButtonStyle,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(11),Margin=new Thickness(0,0,8,8),BorderBrush=DesktopTheme.B(DesktopTheme.Material==style ? "Accent" : "Border")};System.Windows.Automation.AutomationProperties.SetName(button,names[i]+" visual style");button.Click+=(s,e)=>DesktopTheme.SetMaterial(style,true);materials.Children.Add(button);}
        cards.Children.Clear();
        foreach(var palette in ThemeCatalog.BuiltIn){var choice=palette;var colors=DesktopTheme.Colors(DesktopTheme.Dark,palette.Id,palette.Accent,palette.Tint);var body=new StackPanel();body.Children.Add(Preview(colors));body.Children.Add(new TextBlock{Text=palette.Name,FontSize=12,FontWeight=FontWeights.Medium,Margin=new Thickness(0,10,0,0)});
            var button=new Button{Style=ThemeButtonStyle,Content=body,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(12),Margin=new Thickness(0,0,10,10),BorderBrush=DesktopTheme.B(DesktopTheme.PaletteId==palette.Id ? "Accent" : "Border")};System.Windows.Automation.AutomationProperties.SetName(button,palette.Name+" palette");button.Click+=(s,e)=>{DesktopTheme.SetPalette(choice.Id,choice.Accent,choice.Tint,true);};cards.Children.Add(button);
        }
        accent.Content=ColorRow("Accent",DesktopTheme.AccentHex);tint.Content=ColorRow("Surface tint",DesktopTheme.TintHex);saved.Children.Clear();
        if(custom.Count==0)saved.Children.Add(Help("Saved palettes will appear here."));
        foreach(var palette in custom){var choice=palette;var row=new Grid{Margin=new Thickness(0,10,0,0)};row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});var use=new Button{Style=ThemeButtonStyle,Content=ColorRow(palette.Name,palette.Accent),HorizontalContentAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(0,0,8,0)};use.Click+=(s,e)=>{DesktopTheme.SetPalette("custom",choice.Accent,choice.Tint,true);name.Text=choice.Name;};row.Children.Add(use);
            var remove=new Button{Content="Remove",FontSize=11,Padding=new Thickness(9,7,9,7),Margin=new Thickness(0)};Grid.SetColumn(remove,1);remove.Click+=(s,e)=>{try{ThemeCatalog.Remove(choice);custom=ThemeCatalog.Read();Paint();note.Text="Saved palette removed. Current colors are retained.";}catch(Exception error){if(!(error is UnauthorizedAccessException || error is System.Security.SecurityException || error is System.IO.IOException))throw;note.Text="Could not remove the saved palette.";}};row.Children.Add(remove);saved.Children.Add(row);
        }
    }
    internal static Grid ColorRow(string label,string hex){Color color;ThemeColors.Parse(hex,out color);var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(30)});row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});row.Children.Add(new Border{Width=19,Height=19,CornerRadius=new CornerRadius(6),Background=new SolidColorBrush(color),BorderBrush=DesktopTheme.B("Border"),BorderThickness=new Thickness(1),HorizontalAlignment=HorizontalAlignment.Left});var title=new TextBlock{Text=label,VerticalAlignment=VerticalAlignment.Center,FontSize=12};Grid.SetColumn(title,1);row.Children.Add(title);var code=new TextBlock{Text=hex,FontFamily=new FontFamily("Consolas"),FontSize=11,Foreground=DesktopTheme.B("Muted"),Margin=new Thickness(12,0,0,0),VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(code,2);row.Children.Add(code);return row;}
    internal static Border Preview(Color[] c){var mini=new Grid{Height=62,Background=new SolidColorBrush(c[0])};mini.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(28)});mini.ColumnDefinitions.Add(new ColumnDefinition());var rail=new StackPanel{Margin=new Thickness(6)};for(int i=0;i<4;i++)rail.Children.Add(new Border{Height=4,Margin=new Thickness(0,0,0,5),CornerRadius=new CornerRadius(2),Background=new SolidColorBrush(i==1 ? c[10] : c[6])});mini.Children.Add(rail);var body=new StackPanel{Margin=new Thickness(5,8,8,6)};Grid.SetColumn(body,1);body.Children.Add(new Border{Height=18,CornerRadius=new CornerRadius(5),Background=new SolidColorBrush(c[1]),Margin=new Thickness(0,0,0,5)});var bar=new Grid{Height=15,Background=new SolidColorBrush(c[2])};bar.ColumnDefinitions.Add(new ColumnDefinition());bar.ColumnDefinitions.Add(new ColumnDefinition());bar.ColumnDefinitions.Add(new ColumnDefinition());bar.Children.Add(new Border{CornerRadius=new CornerRadius(3),Background=new SolidColorBrush(c[10]),Margin=new Thickness(2)});body.Children.Add(bar);mini.Children.Add(body);return new Border{Child=mini,CornerRadius=new CornerRadius(9),BorderBrush=new SolidColorBrush(c[6]),BorderThickness=new Thickness(1),ClipToBounds=true};}
    static readonly Style ThemeButtonStyle=(Style)System.Windows.Markup.XamlReader.Parse(@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Background' Value='{DynamicResource ControlSurface}'/><Setter Property='BorderBrush' Value='{DynamicResource Border}'/><Setter Property='Padding' Value='13,10'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='tile' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='12' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='tile' Property='Background' Value='{DynamicResource Hover}'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='tile' Property='BorderBrush' Value='{DynamicResource Text}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>");
    static TextBlock Help(string text){return new TextBlock{Text=text,FontSize=12,Foreground=DesktopTheme.B("Muted"),LineHeight=19,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,18)};}
    public void Dispose(){disposed=true;DesktopTheme.Changed-=Paint;ClosePicker();}
}

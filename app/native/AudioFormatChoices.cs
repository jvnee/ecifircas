using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// Adapts the existing preference picker without adding a second source of truth.
internal static class AudioFormatChoices {
    internal static FrameworkElement Build(ComboBox source,string[] labels,string[] names){
        var root=new StackPanel();source.Visibility=Visibility.Collapsed;source.IsTabStop=false;root.Children.Add(source);
        var grid=new Grid();var fields=new RadioButton[labels.Length];bool painting=false;string group="format-"+Guid.NewGuid().ToString("N");
        var selection=new Border{CornerRadius=new CornerRadius(7),Background=DesktopTheme.B("Surface"),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,2,0,2),IsHitTestVisible=false};
        Grid.SetColumnSpan(selection,labels.Length);grid.Children.Add(selection);
        for(int i=0;i<labels.Length;i++){
            grid.ColumnDefinitions.Add(new ColumnDefinition());int index=i;
            var field=new RadioButton{Content=labels[i],GroupName=group,Style=PlaybackPanel.ChoiceStyle,FontSize=12,Padding=new Thickness(2,10,2,10),Margin=new Thickness(2),HorizontalContentAlignment=HorizontalAlignment.Center};
            field.ToolTip=names[i];System.Windows.Automation.AutomationProperties.SetName(field,names[i]);
            field.Checked+=(s,e)=>{if(!painting)source.SelectedIndex=index;};fields[i]=field;Grid.SetColumn(field,i);grid.Children.Add(field);
        }
        Action sync=()=>{painting=true;try{if(source.SelectedIndex>=0 && source.SelectedIndex<fields.Length)fields[source.SelectedIndex].IsChecked=true;grid.IsEnabled=source.IsEnabled;var allowed=source.Tag as int[];for(int i=0;i<fields.Length;i++)fields[i].IsEnabled=allowed==null || Array.IndexOf(allowed,i)>=0;}finally{painting=false;}};
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(FrameworkElement.TagProperty,typeof(ComboBox)).AddValueChanged(source,(s,e)=>sync());
        source.SelectionChanged+=(s,e)=>sync();source.IsEnabledChanged+=(s,e)=>sync();sync();
        new SelectionMotion(grid,selection,fields);
        root.Children.Add(new Border{Child=grid,Padding=new Thickness(3),Background=DesktopTheme.B("Raised"),CornerRadius=new CornerRadius(10)});
        return root;
    }
}

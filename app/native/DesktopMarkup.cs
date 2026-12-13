using System;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;

// Release builds carry compiled markup. Source-based tooling retains its XML path.
internal static class DesktopMarkup {
    internal static Window Load(Assembly assembly,string name){
        string identity=assembly.GetName().Name;
        if(Array.IndexOf(assembly.GetManifestResourceNames(),identity+".g.resources")>=0)
            return (Window)Application.LoadComponent(new Uri("/"+identity+";component/"+name.ToLowerInvariant(),UriKind.Relative));
        using(var markup=assembly.GetManifestResourceStream(name))return (Window)XamlReader.Load(markup);
    }
}

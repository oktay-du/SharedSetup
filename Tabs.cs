using System.Diagnostics;
namespace SharedSetup;
static class Tabs
{
    internal static ProcessStartInfo Prepare(ProcessStartInfo terminal,string label){
        var wt=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft","WindowsApps","wt.exe");
        if(!File.Exists(wt))return terminal;
        var tab=new ProcessStartInfo(wt){UseShellExecute=true};
        foreach(string value in new[]{"-w","new","new-tab","--title",label,"--suppressApplicationTitle",terminal.FileName}.Concat(terminal.ArgumentList)){
            Safe.Check(!value.Contains(';') && !value.Contains('\n') && !value.Contains('\r'),"Invalid terminal argument");
            tab.ArgumentList.Add(value);
        }
        return tab;
    }
    internal static void Open(ProcessStartInfo login,string label){
        using var child=Process.Start(Prepare(login,label));
    }
}

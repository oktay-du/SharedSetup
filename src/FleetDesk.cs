using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace SharedSetup;
static class FleetDesk
{
    internal static string Miner(){
        try{
            var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".mining-suite");
            var live=Path.Combine(folder,"live.json");
            var config=Path.Combine(folder,"control.json");
            if(!File.Exists(live)||!File.Exists(config))return "–";
            using var state=JsonDocument.Parse(File.ReadAllBytes(config));
            using var json=JsonDocument.Parse(File.ReadAllBytes(live));
            var d=json.RootElement;
            var age=Network.Now-d.GetProperty("at").GetDouble();
            if(age< -1||age>=12||string.IsNullOrEmpty(d.GetProperty("id").GetString())||
                state.RootElement.GetProperty("id").GetString()!=d.GetProperty("id").GetString())return "?";
            return d.GetProperty("active").GetArrayLength().ToString();
        }catch(Exception){return "?";}
    }
    internal static void Open(string which,string type){
        var config=Network.Config();
        bool here=config.Local==which;
        Safe.Check(here||which==config.Peer);
        string dest=here?"":config.Destination;
        if(!here && string.IsNullOrEmpty(dest))dest=File.ReadAllText(Network.FileAt("return-host.txt")).Trim();
        if(!here)Safe.Check(Regex.IsMatch(dest,@"\A[a-zA-Z0-9_][a-zA-Z0-9._-]*@[a-zA-Z0-9][a-zA-Z0-9.-]*\z"),"SSH user@host missing");
        var sys=Environment.SystemDirectory;
        string host=here?"":dest.Split('@')[1];
        string exe=type switch{
            "RDP"=>Path.Combine(sys,"mstsc.exe"),
            "Help"=>"ms-quick-assist:",
            "Settings" when here=>"ms-settings:",
            _ when !here=>Path.Combine(sys,"OpenSSH","ssh.exe"),
            "PowerShell"=>Path.Combine(sys,"WindowsPowerShell","v1.0","powershell.exe"),
            _=>Path.Combine(sys,"cmd.exe")};
        var pi=new ProcessStartInfo(exe){UseShellExecute=true,WorkingDirectory=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)};
        if(type=="RDP"){
            Safe.Check(!here);
            pi.ArgumentList.Add("/v:"+host);
            pi.ArgumentList.Add("/prompt");
        }else if(type!="Help"&&!here){
            foreach(var a in new[]{"-t","-o","StrictHostKeyChecking=yes","-o","ForwardAgent=no","-o","ConnectTimeout=7",dest})
                pi.ArgumentList.Add(a);
            pi.ArgumentList.Add(type switch{
              "CMD"=>"cmd.exe /d",
              "Settings"=>"powershell.exe -NoProfile -NoExit -Command \"Get-ComputerInfo -Property WindowsProductName,WindowsVersion,OsBuildNumber,OsArchitecture,CsTotalPhysicalMemory\"",
              _=>"powershell.exe -NoLogo -NoProfile -NoExit"});
        }
        if(type is "CMD" or "PowerShell" or "Settings" && !exe.StartsWith("ms-",StringComparison.Ordinal)){
            Tabs.Open(pi,which+" - "+type);
            return;
        }
        using var child=Process.Start(pi);
    }
}

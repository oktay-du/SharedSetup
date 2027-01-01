using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace SharedSetup;
partial record FleetHost(string Alias,string Kind,string Address,string User,string Known,string KeyAlias)
{
    internal static FleetHost[] Read(){
        var home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".mining-suite");
        var f=Path.Combine(home,"devices.json");
        if(!File.Exists(f))return [];
        Safe.Root(home);
        Safe.Plain(f);
        Safe.Check(new FileInfo(f).Length<256*1024);
        var configs=new Dictionary<string,Dictionary<string,string>>(StringComparer.OrdinalIgnoreCase);
        var config=Path.Combine(home,"ssh.conf");
        Safe.Plain(config);
        if(File.Exists(config)){
            Safe.Check(new FileInfo(config).Length<=65536);
            Dictionary<string,string>? group=null;
            foreach(string item in File.ReadLines(config)){
                var line=item.Trim();
                if(line==""||line.StartsWith('#'))continue;
                var parts=Regex.Split(line,@"\s+",RegexOptions.None,TimeSpan.FromSeconds(1));
                var key=parts[0].ToLowerInvariant();
                if(key=="host"){
                    group=null;
                    if(parts.Length==2)configs[parts[1]]=group=new();
                }else if(group!=null && key is "user" or "hostname" or "userknownhostsfile" or "hostkeyalias")
                    group[key]=line[parts[0].Length..].Trim().Trim('"');
            }
        }
        var result=new List<FleetHost>();
        using var doc=JsonDocument.Parse(File.ReadAllBytes(f));
        foreach(var device in doc.RootElement.EnumerateObject().Take(60)){
            string alias=device.Name;
            if(device.Value.GetProperty("host").GetString()!=alias||!Regex.IsMatch(alias,@"\A(?:[a-zA-Z0-9_][\w.-]{0,39}@)?[a-zA-Z0-9][a-zA-Z0-9_.-]{0,200}\z"))continue;
            string kind=device.Value.GetProperty("kind").GetString()!;
            if(kind is not ("Windows" or "Linux" or "Legacy Linux"))continue;
            var parts=alias.Split('@');
            var options=configs.GetValueOrDefault(parts[^1])??new();
            string address=options.GetValueOrDefault("hostname",parts[^1]);
            string user=parts.Length==2?parts[0]:options.GetValueOrDefault("user","");
            string known=options.GetValueOrDefault("userknownhostsfile","");
            string keyAlias=options.GetValueOrDefault("hostkeyalias",parts[^1]);
            if(!new[]{address,keyAlias}.All(a=>Regex.IsMatch(a,@"\A[a-zA-Z0-9][a-zA-Z0-9_.-]{0,200}\z"))||
                !Regex.IsMatch(user,@"\A[a-zA-Z0-9_][a-zA-Z0-9._-]{0,63}\z"))continue;
            if(known!="" && (!Path.IsPathFullyQualified(known)||known.Contains('%')||!File.Exists(known)))continue;
            result.Add(new(alias,kind,address,user,known,keyAlias));
        }
        return result.ToArray();
    }
    internal ProcessStartInfo Connection(bool query){
        var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"OpenSSH","ssh.exe")){
            UseShellExecute=!query,RedirectStandardInput=query,RedirectStandardOutput=query,RedirectStandardError=query,CreateNoWindow=query};
        foreach(string arg in new[]{"-F","none","-o","StrictHostKeyChecking=yes","-o","ConnectTimeout=5","-o","ForwardAgent=no","-o","ClearAllForwardings=yes","-o","HostKeyAlias="+KeyAlias})start.ArgumentList.Add(arg);
        if(Known!=""){
            start.ArgumentList.Add("-o");
            start.ArgumentList.Add("UserKnownHostsFile=\""+Known.Replace('\\','/')+"\"");
        }
        if(query){start.ArgumentList.Add("-o");start.ArgumentList.Add("BatchMode=yes");}
        start.ArgumentList.Add(query?"-T":"-t");
        start.ArgumentList.Add(User+"@"+Address);
        return start;
    }
    internal void Terminal(string mode){
        var pi=Connection(false);
        if(Kind=="Windows")pi.ArgumentList.Add(mode=="CMD"?"cmd.exe /d":"powershell.exe -NoLogo -NoProfile -NoExit");
        Tabs.Open(pi,Alias+" - "+(Kind=="Windows"?mode:"SSH"));
    }
    internal async Task<string> Status(){
        var info=Connection(true);
        info.ArgumentList.Add(Kind=="Windows"?"tasklist.exe /FI \"IMAGENAME eq MiningFleet.exe\" /NH":
            "hostname && systemctl is-active mining-fleet-boot.service mining-cpu.service mining-gpu.service mining-gpu-tu116.service; exit 0");
        using var p=Process.Start(info)!;
        p.StandardInput.Close();
        var output=p.StandardOutput.ReadToEndAsync();
        var error=p.StandardError.ReadToEndAsync();
        try{await p.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(9));}
        catch(TimeoutException){try{p.Kill();}catch(InvalidOperationException){}return "○ Timeout";}
        var log=await error;
        if(p.ExitCode!=0)return log.Contains("Permission denied")?"◌ SSH login":log.Contains("key verification")?"◌ SSH key":"○ SSH offline";
        var data=(await output).Trim().Split('\n').Select(x=>x.Trim()).ToArray();
        if(Kind=="Windows")return "● Online · Mining Fleet "+(data.Any(line=>line.StartsWith("MiningFleet.exe",StringComparison.OrdinalIgnoreCase))?"ON":"–");
        if(data.Length<5)return "● Online · ?";
        return "● Online · Boot "+data[^4]+"   CPU "+data[^3]+"\nGPU "+data[^2]+"   TU116 "+data[^1];
    }
}

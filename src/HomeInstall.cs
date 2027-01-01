using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Security.Cryptography;

namespace SharedSetup;
static class HomeInstall
{
    internal static bool IsInstall(string verb)=>verb is "setup" or "setup-start";
    static string PlanHash()=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n",ReleaseItem.All.Select(a=>a.Hash+"|"+a.InstallRoot)))));
    static string Consent=>Network.FileAt("allowed-releases.json");
    internal static bool Allowed(){
        try{
            Safe.Plain(Consent);
            return Network.Read<string[]>("allowed-releases.json") is [var digest,var peer] && digest==PlanHash() && peer==Network.Config().Peer;
        }catch{return false;}
    }
    internal static void Authorize(bool on){
        if(on)Network.Save("allowed-releases.json",new[]{PlanHash(),Network.Config().Peer});
        else{Safe.Plain(Consent);File.Delete(Consent);}
    }
    internal static bool Ready(){
        try{
            var marker=Network.FileAt("component.json");
            var bin=Network.FileAt("SharedSetup.exe");
            return File.Exists(marker)&&File.Exists(bin)&&File.Exists(Network.FileAt("SharedApps.py")) &&
                File.Exists(Network.FileAt("NetworkInventory.ps1")) && File.Exists(Path.Combine(Environment.SystemDirectory,"OpenSSH","ssh.exe"))
                && File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"PowerShell","7","pwsh.exe"));
        }catch{return false;}
    }
    internal static bool Matches(ReleaseItem a,string file)=>File.Exists(file) && Safe.Hash(file)==a.Hash;
    internal static async Task Fetch(ReleaseItem item,string temp){
        using var client=new HttpClient{Timeout=TimeSpan.FromMinutes(9)};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SharedSetup/4.3");
        using var result=await client.GetAsync(item.Url,HttpCompletionOption.ResponseHeadersRead);
        result.EnsureSuccessStatusCode();
        var u=result.RequestMessage!.RequestUri!;
        Safe.Check(u.Scheme=="https"&&u.Host is "github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com","Release origin");
        const int limit=768*1024*1024;
        Safe.Check(result.Content.Headers.ContentLength is >0 and <=limit,"Size");
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(10));
        using var input=await result.Content.ReadAsStreamAsync(timeout.Token);
        using var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        var buffer=new byte[131072];
        int n;
        while((n=await input.ReadAsync(buffer,timeout.Token))!=0){
            Safe.Check(output.Length+n<=limit);
            output.Write(buffer,0,n);
        }
        Safe.Check(output.Length==result.Content.Headers.ContentLength);
    }
    internal static void Validate(string local,Request q){
        Safe.Check(q.Target==local&&q.Expires>=Network.Now&&q.Expires<=Network.Now+1230 && IsInstall(q.Verb));
        Safe.Check(ReleaseItem.All.Any(a=>a.Id==q.App),"Unknown package");
    }
    internal static string Run(Request job){
        var pair=Network.Config();
        Validate(pair.Local,job);
        if(!Ready())return "Network · Abhängigkeiten prüfen";
        if(!Allowed())return "Lokale Freigabe am Ziel fehlt";
        var item=ReleaseItem.All.Single(a=>a.Id==job.App);
        var registration=Path.Combine(Network.Dir,"..","v1",item.Id,"state.json");
        if(File.Exists(registration))return "Bereits installiert · Update separat";
        if(File.Exists(item.InstallRoot)||Directory.Exists(item.InstallRoot)&&Directory.EnumerateFileSystemEntries(item.InstallRoot).Any())return "Ziel belegt · Übernahme im lokalen Setup";
        var work=Directory.CreateTempSubdirectory("SharedSetup-App-").FullName;
        try{
            var file=Path.Combine(work,"setup.exe");
            Fetch(item,file).GetAwaiter().GetResult();
            using var guard=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
            Safe.Check(Safe.Hash(guard)==item.Hash,"SHA-256 mismatch");
            Validate(pair.Local,job);
            Safe.Check(Allowed() && !File.Exists(registration),"Permission or state changed");
            var pi=new ProcessStartInfo(file){UseShellExecute=false,WorkingDirectory=work};
            foreach(var arg in new[]{"--apply","install",item.InstallRoot,"--confirm","--accept","--desktop","--menu","--path"})pi.ArgumentList.Add(arg);
            pi.Environment["SHAREDSETUP_REPORT"]=Path.Combine(work,"setup.log");
            using var child=Process.Start(pi)!;
            child.WaitForExit();
            if(child.ExitCode!=0)return "Setup · Exit "+child.ExitCode;
            var state=Network.Installed(item.Id);
            Safe.Check(state.Bundle.App.Version==item.Version && Safe.Eq.Equals(state.Root,item.InstallRoot));
            Network.CheckFile(state,state.Bundle.App.Entry);
            if(job.Verb=="setup-start"){
                var next=Guid.NewGuid();
                Network.Save(next.ToString("N")+".job",new Request(next,pair.Local,item.Id,"start",Network.Now+1200));
            }
            return "OK · "+item.Version;
        }finally{
            foreach(var name in new[]{"setup.exe","setup.log"}){
                try{File.Delete(Safe.Child(work,name));}catch(IOException){}
            }
            if(!Directory.EnumerateFileSystemEntries(work).Any())Directory.Delete(work,false);
        }
    }
}

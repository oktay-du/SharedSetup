using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;

namespace SharedSetup;

record Product(string Id,string Name,string Version,string Entry,bool Startup,bool Running);
record Software(string Group,string Name,string Version,string Path,string Package,string State);
record Request(Guid Key,string Target,string App,string Verb,long Expires);
record Receipt(Guid Key,string App,string Verb,string Status,long Time);
record Snapshot(string Device,string Mining,long Time,Product[] Products,Software[] Inventory,long Scan,string Activity,Receipt[] Results,Request[] Jobs,bool Ready=false,bool Permitted=false);
record Pair(string Local,string Host,string Peer,string Destination);

static partial class Network
{
    internal static readonly string Dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SharedSetup","Network");
    internal static readonly string[] Ids=["suite","multitunneldl","mining-fleet","dna","llm","phi"];
    internal static readonly string[] Actions=Workbench.Catalog.Select(t=>t.Id).Concat(["setup","setup-start"]).ToArray();
    internal static string FileAt(string name)=>Path.Combine(Dir,name);
    internal static long Now=>DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    internal static T? Read<T>(string name) where T:class {
        var path=FileAt(name);
        if(!File.Exists(path))return null;
        return JsonSerializer.Deserialize<T>(File.ReadAllBytes(path));
    }
    internal static void Save(string name,object value){
        Directory.CreateDirectory(Dir);
        Safe.Save(FileAt(name),value);
    }
    internal static Pair Config(){
        var c=Read<Pair>("pair.json")??throw new IOException("No PC pairing · SharedSetup Network");
        Safe.Check(string.Equals(Environment.MachineName,c.Host,StringComparison.OrdinalIgnoreCase) &&
            (c.Local,c.Peer) is ("MSI","ASUS") or ("ASUS","MSI") or ("Node","Fleet"),"Unexpected PC");
        return c;
    }
    internal static Snapshot? Live(string name){
        if(name=="Fleet")return null;
        var s=Read<Snapshot>(name+".json");
        if(s==null || s.Device!=name || Now-s.Time is < -30 or > 22)return null;
        if(name!=Config().Local && Now-new DateTimeOffset(File.GetLastWriteTimeUtc(FileAt(name+".json"))).ToUnixTimeSeconds()>22)return null;
        return s;
    }
    internal static string Enqueue(string pc,string app,string action){
        var c=Config();
        Safe.Check(Ids.Contains(app)&&Actions.Contains(action),"Unknown operation");
        var nodes=new[]{Live(c.Local),Live(c.Peer)}.OfType<Snapshot>()
            .Where(s=>(HomeInstall.IsInstall(action)?pc==s.Device && s.Ready && s.Permitted:s.Products.Any(x=>x.Id==app) && (pc==s.Device||pc=="Auto"))).ToArray();
        Safe.Check(nodes.Length>0,"Offline / App fehlt");
        if(pc=="Auto")Safe.Check(Workbench.Catalog.Any(op=>op.Id==action&&op.Auto),"Select target");
        using var guard=new Mutex(false,@"Local\SharedSetup-Net-Dispatch");
        try{guard.WaitOne();}catch(AbandonedMutexException){}
        try{
            var pending=Pending();
            int Weight(Snapshot s)=> (s.Activity.Length>0?3:0)+pending.Count(j=>j.Target==s.Device && !s.Results.Any(r=>r.Key==j.Key));
            var selected=nodes.OrderBy(Weight).ThenByDescending(n=>n.Device=="MSI").First();
            Safe.Check(pending.Length<32,"Queue full");
            var q=new Request(Guid.NewGuid(),selected.Device,app,action,Now+(HomeInstall.IsInstall(action)?1200:action is "check" or "verify" or "cpu" or "scan"?1200:150));
            Save(q.Key.ToString("N")+".job",q);
            return selected.Device+" "+q.Key.ToString("N");
        }finally{guard.ReleaseMutex();}
    }
    static Request[] Pending()=>Directory.EnumerateFiles(Dir,"*.job").Select(f=>Read<Request>(Path.GetFileName(f))!).Where(j=>j!=null && j.Expires>=Now).Take(32).ToArray();
    internal static Install Installed(string id){
        Safe.Check(Ids.Contains(id));
        var home=Path.Combine(Dir,"..","v1",id);
        Safe.Check(!File.Exists(Path.Combine(home,"pending.json")),"Setup busy");
        var s=JsonSerializer.Deserialize<Install>(File.ReadAllBytes(Path.Combine(home,"state.json")))!;
        s.Bundle.App.Validate();
        Safe.Check(s.Bundle.App.Id==id);
        Safe.Root(s.Root);
        return s;
    }
    static string Link(string id)=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"SharedSetup-"+id+".lnk");
    static bool Running(string exe){
        foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe))){
            using(p)try{if(Safe.Eq.Equals(p.MainModule?.FileName,exe))return true;}catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
        }
        return false;
    }
    static Product Describe(string id){
        var s=Installed(id);
        var app=s.Bundle.App;
        string path=Safe.Child(s.Root,app.Entry);
        Safe.Check(File.Exists(path));
        bool on=File.Exists(Link(id));
        if(on)Links.Check(Link(id),path);
        return new(id,app.Name,app.Version,path,on,Running(path));
    }
    internal static void CheckFile(Install app,string key){
        Safe.Check(app.Bundle.Files.TryGetValue(key,out var expected) &&
            Safe.Current(Safe.Child(app.Root,key))==expected,"File differs: "+key);
    }
    static string RunCheck(Install s){
        (string file,string flags)=s.Bundle.App.Id switch{
            "suite"=>("AI-Suite-CLI.exe","--runtime-check"),
            "multitunneldl"=>("dist/Windows/multitunneldl-cli.exe","capabilities"),
            "dna"=>("DNA_Launcher.exe","--bootstrap-check"),
            "mining-fleet"=>("MiningFleet.exe","--runtime-info"),
            _=>(s.Bundle.App.Entry,"--cli commands")
        };
        CheckFile(s,file);
        var exe=Safe.Child(s.Root,file);
        var start=new ProcessStartInfo(exe,flags){WorkingDirectory=Path.GetDirectoryName(exe),UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        using var proc=Process.Start(start)!;
        var output=proc.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
        var errors=proc.StandardError.BaseStream.CopyToAsync(Stream.Null);
        if(!proc.WaitForExit(90000)){proc.Kill(true);throw new IOException("Timeout");}
        return proc.ExitCode==0?"OK · CLI":"Exit "+proc.ExitCode;
    }
    internal static string Execute(Request job){
        Safe.Check(job.Expires>=Now && job.Expires<=Now+1230 && job.Target==Config().Local && Ids.Contains(job.App)&&Actions.Contains(job.Verb));
        if(HomeInstall.IsInstall(job.Verb))return HomeInstall.Run(job);
        if(job.Verb=="scan"){
            var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"PowerShell","7","pwsh.exe");
            var start=new ProcessStartInfo(path){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Dir};
            foreach(string item in new[]{"-NoProfile","-NonInteractive","-File",FileAt("NetworkInventory.ps1")})start.ArgumentList.Add(item);
            using var scan=Process.Start(start)!;
            if(!scan.WaitForExit(85000)){scan.Kill(true);throw new IOException("Timeout");}
            Safe.Check(scan.ExitCode==0,"Inventory error");
            return "OK · "+Read<Software[]>("inventory.json")!.Length;
        }
        if(job.Verb=="cpu"){
            var bytes=new byte[1024*1024];
            var timer=Stopwatch.StartNew();
            for(int i=0;i<64;i++)_ = SHA256.HashData(bytes);
            return $"OK · 64 MiB SHA-256 · {timer.ElapsedMilliseconds} ms";
        }
        var state=Installed(job.App);
        var app=state.Bundle.App;
        var exe=Safe.Child(state.Root,app.Entry);
        if(job.Verb=="disable"){
            if(File.Exists(Link(app.Id))){
                Safe.Plain(Link(app.Id));
                Links.Check(Link(app.Id),exe);
                File.Delete(Link(app.Id));
            }
            return "OK · OFF";
        }
        CheckFile(state,app.Entry);
        switch(job.Verb){
            case "enable":
                if(!File.Exists(Link(app.Id))){
                    var tmp=FileAt(job.Key.ToString("N")+".lnk");
                    Links.Write(tmp,exe);
                    Links.Check(tmp,exe);
                    File.Move(tmp,Link(app.Id),false);
                }
                Links.Check(Link(app.Id),exe);
                return "OK · ON";
            case "start":
                if(Running(exe))return "Already running";
                using(var p=Process.Start(new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)}))
                    return p==null?"Error":"PID "+p.Id;
            case "verify":
                int files=0;
                foreach(var key in state.Bundle.Files.Keys){
                    if(Engine.Protect(app,key))continue;
                    CheckFile(state,key);files++;
                }
                return "OK · "+files+" files";
            case "check":return RunCheck(state);
        }
        throw new InvalidDataException();
    }
}

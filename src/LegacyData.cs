namespace SharedSetup;

// A layout match authorizes a data preview only. It never grants ownership of old binaries.
static class LegacyData
{
    static string[][] Layouts(string id)=>id switch {
        "suite"=>[["AI-Suite-WebUI.py","AI-Suite-Original-7861.py"],["AI-Suite.exe","AI-Suite-CLI.exe"]],
        "dna"=>[["DNA_Launcher.exe","DNA.cmd"],["DNA_Launcher.exe","THIRD_PARTY.md"]],
        "mining-fleet"=>[["MiningFleet.exe",".mining-fleet.json"],["MiningFleet.exe","_internal/THIRD_PARTY.md"]],
        "multitunneldl"=>[["dist/Windows/MultiTunnelDL.exe","dist/Windows/multitunneldl-cli.exe"],
            ["Windows/MultiTunnelDL.exe","Windows/web.config"],["MultiTunnelDL.exe","multitunneldl-cli.exe"]],
        "llm"=>[["Start.ps1","llm_autotune_bot/__main__.py"],["LLM Autotune Bot.exe","LICENSE"]],
        "phi"=>[["Start.ps1","bridge.py","Phi Silica RTX.cmd"],["Phi Silica RTX.exe","LICENSE"]],
        _=>[]
    };
    public static string? Match(Profile app,string folder){
        string root=Safe.Root(folder);
        if(!Directory.Exists(root))return null;
        return Layouts(app.Id).Where(row=>row.All(k=>File.Exists(Safe.Child(root,k))))
            .Select(row=>row[0]).FirstOrDefault();
    }
    public static IEnumerable<string> Discover(Profile app){
        var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var names=new[]{app.Default, Path.Combine(local,"Programs",app.Id switch {
            "suite"=>"AI Suite", "dna"=>"DNA-Workbench-Suite", "llm"=>"llm-autotune-bot",
            "phi"=>"phi-silica-rtx-app","mining-fleet"=>"MiningFleet",_=>"MultiTunnelDL"})};
        if(SuiteInstall.Dedicated(app)) names=[..names,SuiteInstall.SharedRoot];
        foreach(var dir in names.Distinct(Safe.Eq)){
            bool found;
            try{found=Match(app,dir)!=null;}catch{continue;}
            if(found) yield return dir;
        }
    }
    public record CopyItem(string From,string To,string Hash,string? Previous,byte[]? Content=null,string? SourceHash=null);
    public record Plan(string Source,string Destination,string Launcher,List<CopyItem> Copies,List<string> Keep,List<string> InPlace,int Equal,List<string>? Notes=null);
    public static Plan Preview(Profile app,Install target,string source,Package? package=null){
        var src=Safe.Root(source);
        var dst=Safe.Root(target.Root);
        var entry=Match(app,src)??throw new InvalidDataException("Unknown legacy layout");
        Safe.Check(!Safe.Eq.Equals(src,dst) && !dst.StartsWith(src+"\\",StringComparison.OrdinalIgnoreCase)
            && !src.StartsWith(dst+"\\",StringComparison.OrdinalIgnoreCase),"Choose separate installations");
        var copy=new List<CopyItem>();var keep=new List<string>();var local=new List<string>();
        var seen=new HashSet<string>(Safe.Eq);
        int equal=0,visited=0;
        long bytes=0;
        void Inspect(string path,string key,int depth){
            Safe.Check(++visited<=20000 && depth<=16,"Profile tree limit exceeded");
            Safe.Relative(key);
            Safe.Plain(path);
            if(Directory.Exists(path)){
                if(Path.GetFileName(key).ToLowerInvariant() is "webview2" or "ebwebview" or "cache" or "sitzungen" or "sessions" or "logs" or "browser" or "downloads"){
                    local.Add(key);return;
                }
                if(Path.GetFileName(key).ToLowerInvariant() is not ("profiles" or "settings" or "config" or "configs" or "userdata" or "localfilters" or ".mining-suite" or "preferences") && depth==0){local.Add(key);return;}
                foreach(var f in Directory.EnumerateFileSystemEntries(path)) Inspect(f,key+"/"+Path.GetFileName(f),depth+1);
                return;
            }
            if(!File.Exists(path))return;
            var leaf=Path.GetFileName(key).ToLowerInvariant();
            if(Path.GetExtension(leaf) is not (".json" or ".ini" or ".yaml" or ".yml" or ".toml" or ".cfg" or ".prefs" or ".xml" or ".conf" or ".jsonl")
                || leaf.Contains("token") || leaf.Contains("credential") || leaf.Contains("secret") || leaf.Contains("approval")
                || leaf.Contains("password") || leaf.Contains("auth.") || leaf.Contains(".deps.") || leaf.Contains(".runtimeconfig.")
                || leaf is "agent-audit.jsonl" or "portable-location.json" or "start-status.json" or "service.json" or "ssh.conf" or "pyproject.toml" or "cargo.toml" || !Engine.Protect(app,key)){local.Add(key);return;}
            if(!seen.Add(key)){keep.Add(key);return;}
            long size=new FileInfo(path).Length;
            if(size>32*1024*1024){local.Add(key);return;}
            Safe.Check((bytes+=size)<=128*1024*1024,"Profile byte limit exceeded");
            string dest=Safe.Child(dst,key);
            string hash=Safe.Hash(path);
            string? before=Safe.Current(dest);
            if(before==hash){equal++;return;}
            if(before!=null && (!target.Bundle.Files.TryGetValue(key,out var expected)||before!=expected)){keep.Add(key);return;}
            copy.Add(new(path,dest,hash,before));
        }
        if(SuiteInstall.Dedicated(app)){
            var notes=new List<string>();
            foreach(var key in SuiteProfiles.Keys){
                var from=Safe.Child(src,key);
                if(!File.Exists(from))continue;
                string dest=Safe.Child(dst,key);
                if(!Engine.Protect(app,key)||new FileInfo(from).Length>1024*1024){local.Add(key);continue;}
                string? before=Safe.Current(dest);
                if(before!=null && (!target.Bundle.Files.TryGetValue(key,out var expected)||before!=expected)){
                    keep.Add(key);continue;
                }
                try{
                    using var stream=File.OpenRead(from);
                    Safe.Check(stream.Length<=1024*1024);
                    var raw=new byte[stream.Length];
                    stream.ReadExactly(raw);
                    var data=SuiteProfiles.ConvertFile(key,raw,package!,src,notes);
                    if(data==null){equal++;continue;}
                    var digest=Safe.Hash(new MemoryStream(data));
                    if(before==digest){equal++;continue;}
                    copy.Add(new(from,dest,digest,before,data,Safe.Hash(new MemoryStream(raw))));
                }catch(Exception error) when(error is System.Text.Json.JsonException or InvalidOperationException or
                    InvalidDataException or ArgumentException or System.Text.DecoderFallbackException or NotSupportedException){
                    local.Add(key);
                }
            }
            notes.AddRange(local.Select(k=>"Review separately, original retained: "+k));
            return new(src,dst,entry,copy,keep,local,equal,notes);
        }
        // Include shipped model preference files without walking a model library.
        if(app.Id=="suite")
            foreach(string k in target.Bundle.Files.Keys.Where(k=>k.StartsWith("models/",StringComparison.OrdinalIgnoreCase) && k.EndsWith(".ini",StringComparison.OrdinalIgnoreCase)))
                Inspect(Safe.Child(src,k),k,0);
        foreach(string rule in app.Preserve.Distinct(Safe.Eq)){
            string key=rule;
            if(app.Id=="multitunneldl"){
                if(rule.StartsWith("Windows/",StringComparison.OrdinalIgnoreCase)||rule.StartsWith("dist/Windows/",StringComparison.OrdinalIgnoreCase))continue;
                string prefix=entry[..(entry.LastIndexOf('/')+1)];
                key="dist/Windows/"+rule;
                Inspect(Safe.Child(src,prefix+rule),key,0);
                if(prefix.Length!=0)Inspect(Safe.Child(src,rule),key,0);
            } else Inspect(Safe.Child(src,rule),key,0);
        }
        return new(src,dst,entry,copy,keep,local,equal);
    }
    // Never descend into an unknown directory during cleanup or follow a reparse point.
    public static bool Empty(string root){
        if(!Directory.Exists(root))return true;
        var dirs=new Stack<string>();dirs.Push(root);
        int count=0;
        while(dirs.TryPop(out var dir)){
            Safe.Root(dir);
            foreach(var item in Directory.EnumerateFileSystemEntries(dir)){
                Safe.Plain(item);
                if(++count>4096 || !Directory.Exists(item))return false;
                dirs.Push(item);
            }
        }
        return true;
    }
    public static void Prune(Install? old,Install? current){
        if(old?.CreatedDirectories==null)return;
        foreach(var rel in old.CreatedDirectories.OrderByDescending(s=>s.Length)){
            try{
                if(current!=null && Safe.Eq.Equals(old.Root,current.Root) && (current.CreatedDirectories??[]).Contains(rel,Safe.Eq))continue;
                var dir=Safe.Child(Safe.Root(old.Root),rel);
                if(Directory.Exists(dir))Directory.Delete(dir,false);
            }catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException){}
        }
    }
    public static string[] Owned(Install? previous,string root,Bundle bundle){
        var owned=new HashSet<string>(Safe.Eq);
        var seen=new HashSet<string>(Safe.Eq);
        var known=new HashSet<string>(previous!=null && Safe.Eq.Equals(root,previous.Root)?previous.CreatedDirectories??[]:[],Safe.Eq);
        foreach(var key in bundle.Files.Keys){
            string rel=key;
            while(rel.LastIndexOf('/') is int i && i>0){
                rel=rel[..i];
                if(!seen.Add(rel))break;
                if(known.Contains(rel)||!Directory.Exists(Safe.Child(root,rel)))owned.Add(rel);
            }
        }
        return owned.ToArray();
    }
}

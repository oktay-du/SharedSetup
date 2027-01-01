using System.Text.Json;
using System.Text.RegularExpressions;

namespace SharedSetup;

// Only the builder supplies these records. The installed folder cannot supply its own allowlist.
record Baseline(string Id, string Version, string Entry, string[] Preserve, Dictionary<string,string> Files,int BuildRevision=0)
{
    public void Validate(Profile target){
        Safe.Check(BuildRevision>=0 && Id==target.Id && System.Version.TryParse(Version,out var prior)
            && (prior<System.Version.Parse(target.Version) || prior==System.Version.Parse(target.Version) && BuildRevision<=target.BuildRevision),"Incompatible baseline");
        Safe.Relative(Entry);
        Safe.Check(Entry.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) && Files.Count>0);
        foreach(string rule in Preserve) Safe.Relative(rule);
        var names=new HashSet<string>(Safe.Eq);
        foreach(var (key,hash) in Files){
            Safe.Relative(key);
            Safe.Check(names.Add(key) && Regex.IsMatch(hash,@"\A[0-9A-F]{64}\z"),"Invalid inventory");
        }
        Safe.Check(names.Contains(Entry),"Missing baseline launcher");
    }

    public static void Generate(string profile,string source,string output){
        var app=JsonSerializer.Deserialize<Profile>(File.ReadAllBytes(profile))!;
        app.Validate();
        string root=Safe.Root(Path.GetFullPath(source));
        string dest=Path.GetFullPath(output);
        Safe.Check(!File.Exists(dest) && !dest.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase));
        var files=new Dictionary<string,string>(Safe.Eq);
        void Walk(string dir){
            foreach(var path in Directory.EnumerateFileSystemEntries(dir).Order(StringComparer.Ordinal)){
                Safe.Plain(path);
                if(Directory.Exists(path)){Walk(path);continue;}
                var name=Path.GetRelativePath(root,path).Replace('\\','/');
                Safe.Relative(name);
                files.Add(name,Safe.Hash(path));
            }
        }
        Walk(root);
        var record=new Baseline(app.Id,app.Version,app.Entry,app.Preserve,files,app.BuildRevision);
        record.Validate(app);
        Safe.Save(dest,record);
    }
    public static Baseline[] Load(string? file,string? pin,Profile app){
        if(file==null && pin==null)return [];
        var raw=File.ReadAllBytes(file!);
        Safe.Check(Safe.Eq.Equals(Safe.Hash(new MemoryStream(raw)),pin),"Baseline digest mismatch");
        using var doc=JsonDocument.Parse(raw);
        var records=doc.RootElement.ValueKind==JsonValueKind.Array?
            JsonSerializer.Deserialize<Baseline[]>(raw)!:[JsonSerializer.Deserialize<Baseline>(raw)!];
        Safe.Check(records.Length is >0 and <=128);
        foreach(var record in records)record.Validate(app);
        return records;
    }
    public static Install Identify(string root,Bundle target){
        var hits=new List<Bundle>();
        var reasons=new List<string>();
        Safe.Check(Directory.Exists(root),"Choose an existing folder");
        foreach(var candidate in target.Baselines??[]){
            candidate.Validate(target.App);
            var app=target.App with {Version=candidate.Version,BuildRevision=candidate.BuildRevision,Entry=candidate.Entry,
                Preserve=candidate.Preserve.Concat(target.App.Preserve).Distinct(Safe.Eq).ToArray()};
            app.Validate();
            string? mismatch=null;
            foreach(var (key,hash) in candidate.Files.OrderByDescending(x=>Safe.Eq.Equals(x.Key,candidate.Entry))){
                if(Engine.Protect(app,key)) continue;
                if(Safe.Current(Safe.Child(root,key))!=hash){mismatch=key;break;}
            }
            if(mismatch==null){
                // Inventories differing only in user-owned defaults are equivalent.
                // Keep the first matched inventory for a deterministic rollback.
                bool equivalent=hits.Any(h=>h.App.Version==app.Version && h.App.BuildRevision==app.BuildRevision && Safe.Eq.Equals(h.App.Entry,app.Entry) &&
                    h.App.Preserve.ToHashSet(Safe.Eq).SetEquals(app.Preserve) &&
                    h.Files.Where(p=>!Engine.Protect(app,p.Key)).OrderBy(p=>p.Key,StringComparer.Ordinal)
                        .SequenceEqual(candidate.Files.Where(p=>!Engine.Protect(app,p.Key)).OrderBy(p=>p.Key,StringComparer.Ordinal)));
                if(!equivalent) hits.Add(new(app,candidate.Files,"legacy"));
            }
            else reasons.Add(candidate.Version+" · "+mismatch);
        }
        Safe.Check(hits.Count==1,hits.Count>1?"Ambiguous inventory":"Unknown installation\n"+string.Join("\n",reasons.Take(6)));
        return new(hits.Single(),root,false,false,false,"");
    }
}

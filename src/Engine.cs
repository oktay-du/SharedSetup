using System.Text.Json;
using Microsoft.Win32;

namespace SharedSetup;

record Install(Bundle Bundle,string Root,bool Desktop,bool Menu,bool PathAdded,string Maintenance,string[]? CreatedDirectories=null);
record Edit(string File,string? Before,string? After,int Slot);
record Journal(Install? Before,Install? After,List<Edit> Edits,string? OldPath,string? NewPath,bool Imported=false,string[]? Profiles=null,bool SuiteSwitch=false);
record Options(string Action,string Target,bool Desktop=true,bool Menu=true,bool Path=true,string? Legacy=null,bool IncludeNetwork=true);
class LegacyLayoutException(string message):IOException(message);
class Engine(Package package)
{
    Profile App=>package.App;
    string HomeDir=>Safe.Root(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SharedSetup","v1",App.Id));
    string Receipt=>HomeDir+@"\state.json";
    string Pending=>HomeDir+@"\pending.json";
    string Previous=>HomeDir+@"\previous.json";
    string Cache=>HomeDir+@"\backup";
    static T? Read<T>(string path) where T:class {
        Safe.Plain(path);
        return File.Exists(path)?JsonSerializer.Deserialize<T>(File.ReadAllBytes(path))??throw new InvalidDataException():null;
    }
    public Install? State=>Read<Install>(Receipt);
    public bool Interrupted=>File.Exists(Pending);
    public bool CanUndo=>File.Exists(Previous);
    internal static string? UserPath(){
        using var env=Registry.CurrentUser.OpenSubKey("Environment");
        return (string?)env?.GetValue("Path",null,RegistryValueOptions.DoNotExpandEnvironmentNames);
    }
    internal static void SetPath(string? value){
        using var k=Registry.CurrentUser.CreateSubKey("Environment");
        if(value==null) k.DeleteValue("Path",false);
        else k.SetValue("Path",value,k.GetValue("Path")==null?RegistryValueKind.ExpandString:k.GetValueKind("Path"));
    }
    static string Link(bool desktop,Profile app)=>Path.Combine(Environment.GetFolderPath(
        desktop?Environment.SpecialFolder.DesktopDirectory:Environment.SpecialFolder.Programs),app.Name+".lnk");
    static string Bin(Install i)=>Path.GetDirectoryName(Safe.Child(i.Root,i.Bundle.App.Entry))!;
    internal static bool Protect(Profile app,string key){
        if(Safe.Eq.Equals(key,app.Entry)) return false;
        if(app.Preserve.Any(p=>Safe.Eq.Equals(key,p)||key.StartsWith(p+"/",StringComparison.OrdinalIgnoreCase))) return true;
        // Only declarative data. Runtime files and executable scripts remain hash-checked.
        string leaf=Path.GetFileName(key).ToLowerInvariant();
        if(leaf is "runtime-approval.json" or "runtime-approval.sha256")return true;
        if(leaf is "pyproject.toml" or "cargo.toml" or "nuget.config" or "rust-toolchain.toml" or "setup.cfg" or "_c_ast.cfg")return false;
        if(leaf.EndsWith(".deps.json")||leaf.EndsWith(".runtimeconfig.json"))return false;
        string ext=Path.GetExtension(leaf);
        if(ext is ".ini" or ".cfg" or ".conf" or ".toml" or ".prefs" or ".sqlite" or ".sqlite3" or ".db" or ".user" or ".env" || leaf==".env")return true;
        if(ext==".config" && !leaf.EndsWith(".exe.config") && !leaf.EndsWith(".dll.config"))return true;
        if(ext is not (".json" or ".yaml" or ".yml" or ".xml" or ".jsonl" or ".bin" or ".dat"))return false;
        return key.Split('/').Any(s=>s.ToLowerInvariant() is "profiles" or "settings" or "userdata" or "config" or "preferences" or "configs") ||
            System.Text.RegularExpressions.Regex.IsMatch(leaf,@"(^|[._-])(config|preferences?|settings?|presets?|profiles?|user|local|devices|providers?|credentials|secrets?|options|history|bookmarks|workspace|session)([._-]|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }
    internal static bool Upgrade(Profile prior,Profile next,bool imported,bool changedEngine,bool identical){
        var from=Version.Parse(prior.Version);
        var to=Version.Parse(next.Version);
        if(to!=from)return to>from;
        return next.Version==prior.Version && (imported && prior.BuildRevision==0 || next.BuildRevision>prior.BuildRevision ||
            next.BuildRevision==prior.BuildRevision && changedEngine && identical);
    }
    public bool SameBuild=>State is {} previous && previous.Bundle.App.Version==App.Version &&
        previous.Bundle.App.BuildRevision==App.BuildRevision && previous.Bundle.Engine==package.Info.Engine && SamePayload(previous);
    bool SamePayload(Install active)=>package.Info.Files.Count==active.Bundle.Files.Count &&
        package.Info.Files.All(p=>active.Bundle.Files.TryGetValue(p.Key,out var value)&&value==p.Value);
    static bool Inside(string child,string parent)=>Safe.Eq.Equals(child,parent)||child.StartsWith(parent+"\\",StringComparison.OrdinalIgnoreCase);
    public string Run(Options o,bool apply)
    {
        using var gate=new Mutex(false,@"Local\SharedSetup-v1-"+Environment.UserName.Replace('\\','_'));
        try { Safe.Check(gate.WaitOne(0),"Busy"); }catch(AbandonedMutexException){}
        try{return Execute(o,apply);}
        finally{gate.ReleaseMutex();}
    }
    string Key=>@"Software\Microsoft\Windows\CurrentVersion\Uninstall\SharedSetup-"+App.Id;
    void Register(Install? i){
        if(i==null) {
            Registry.CurrentUser.DeleteSubKey(Key,false);
            return;
        }
        using var entry=Registry.CurrentUser.CreateSubKey(Key);
        entry.SetValue("DisplayName",i.Bundle.App.Name);
        entry.SetValue("DisplayVersion",i.Bundle.App.Version);
        entry.SetValue("InstallLocation",i.Root);
        entry.SetValue("DisplayIcon",SuiteInstall.Switching(App,i)
            ?Path.Combine(i.Root,i.Bundle.App.Entry):Safe.Child(i.Root,i.Bundle.App.Entry));
        entry.SetValue("UninstallString","\""+i.Maintenance+"\"");
    }
    void Validate(Install? i){
        if(i==null)return;
        i.Bundle.App.Validate();
        Safe.Check(Safe.Eq.Equals(Path.GetDirectoryName(i.Maintenance),HomeDir) &&
            System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(i.Maintenance),@"^[A-F0-9]{64}\.exe$"));
        Safe.Check(i.Bundle.App.Id==App.Id && Safe.Root(i.Root)==i.Root && Directory.Exists(i.Root),"Installation unavailable");
        foreach(var key in i.Bundle.Files.Keys) Safe.Relative(key);
    }
    string Execute(Options o,bool apply)
    {
        Safe.Plain(HomeDir);
        if(Interrupted || o.Action=="rollback"){
            var j=Read<Journal>(Interrupted?Pending:Previous)??throw new InvalidDataException("No backup");
            Safe.Check(o.Action=="rollback","Rollback required");
            SuiteInstall.CheckRollback(App,j);
            if(apply) Restore(j);
            return "Rollback · "+(j.Before?.Root??j.After?.Root);
        }
        var registered=State;
        bool dedicated=SuiteInstall.Dedicated(App);
        bool switching=SuiteInstall.Check(App,registered,o);
        Validate(registered);
        // The previous installation only owns the verified shortcuts and registration.
        var old=switching?null:registered;
        string root=Safe.Root(o.Target);
        Safe.Check(!Inside(root,HomeDir)&&!Inside(HomeDir,root));
        if(o.Action is "install" or "update" or "repair" or "adopt")
            foreach(var dep in App.Components??[])
                if(dep.Required) Safe.Check(Components.Matches(dep,Components.Locate(dep)),dep.Id);
        if(App.Id=="multitunneldl" && o.Action is ("update" or "adopt" or "repair") &&
           package.Info.Files.Keys.Any(k=>k.StartsWith("dist/Windows/",StringComparison.OrdinalIgnoreCase)) &&
           File.Exists(Safe.Child(root,"Windows/web.config")))
            throw new LegacyLayoutException("Legacy Windows/web.config detected. Keep the existing folder and migrate to a clean target with the matching profile launcher.");
        bool imported=old==null && o.Action=="update";
        if(imported) old=Baseline.Identify(root,package.Info);
        bool adopt=o.Action=="adopt";
        bool move=o.Action=="move", remove=o.Action=="uninstall", fresh=o.Action=="install"||adopt;
        Safe.Check(o.Action is "install" or "update" or "repair" or "adopt" or "move" or "uninstall" or "integrate");
        Safe.Check(fresh==(old==null),"Installation identity mismatch");
        if((fresh&&!adopt)||move)
            Safe.Check(dedicated?SuiteInstall.Available(root):LegacyData.Empty(root),"Folder occupied");
        if(old!=null){
            Safe.Check(old.Bundle.App.Name==App.Name,"Name mismatch");
            if(move) Safe.Check(old.Bundle.App.AllowMove && !Inside(root,old.Root)&&!Inside(old.Root,root),"Move blocked");
            else Safe.Check(Safe.Eq.Equals(root,old.Root),"Wrong update target");
            if(o.Action=="update"){
                Safe.Check(Upgrade(old.Bundle.App,App,imported,old.Bundle.Engine!=package.Info.Engine,SamePayload(old)),
                    "Downgrade or unverified same-version replacement");
            }
            if(o.Action=="repair") Safe.Check(App.Version==old.Bundle.App.Version && App.BuildRevision==old.Bundle.App.BuildRevision &&
                package.Info.Files.OrderBy(x=>x.Key).SequenceEqual(old.Bundle.Files.OrderBy(x=>x.Key)),"Different payload");
        }
        var bundle=move||remove||o.Action=="integrate"?old!.Bundle:package.Info with {Baselines=null};
        if(old!=null && o.Action=="update"){
            var preserved=old.Bundle.App.Preserve.Concat(bundle.App.Preserve).Distinct(Safe.Eq).ToArray();
            bundle=bundle with {App=bundle.App with {Preserve=preserved}};
            bundle.App.Validate();
        }
        var prior=new Dictionary<string,string>(old?.Bundle.Files??new(),Safe.Eq);
        var next=remove?new Dictionary<string,string>(Safe.Eq):new Dictionary<string,string>(bundle.Files,Safe.Eq);
        var edits=new List<Edit>();
        var sources=new Dictionary<int,string>();
        var skipped=new List<string>();
        void Change(string path,string? before,string? after,string key){
            if(before==after)return;
            sources.Add(edits.Count,key);
            edits.Add(new(path,before,after,edits.Count));
        }
        foreach(string key in prior.Keys.Union(next.Keys,Safe.Eq)){
            string from=Safe.Child(old?.Root??root,key);
            string dest=Safe.Child(root,key);
            string? have=Safe.Current(from);
            if(old!=null && !remove && Safe.Eq.Equals(key,old.Bundle.App.Entry) && o.Action!="repair")
                Safe.Check(have!=null,"Missing launcher");
            prior.TryGetValue(key,out var expected);
            next.TryGetValue(key,out var want);
            if((old!=null && Protect(old.Bundle.App,key)||Protect(bundle.App,key)) && have!=null){
                Safe.Check(!Safe.Eq.Equals(key,bundle.App.Entry),"Launcher conflicts with data");
                if(move) throw new IOException("Data: "+key);
                skipped.Add(key);
                continue;
            }
            if(adopt){
                Safe.Check(have!=null && (have==want || Protect(bundle.App,key) && !Safe.Eq.Equals(key,bundle.App.Entry)),"Unknown file: "+key);
                continue;
            }
            if(expected==null && have!=null) throw new IOException("Collision: "+key);
            if(have!=expected){
                if(o.Action=="update" && have==null && want==null) continue;
                if(remove){skipped.Add(key);continue;}
                Safe.Check(have==null&&o.Action=="repair","Conflict: "+key);
            }
            if(move){
                Safe.Check(!File.Exists(dest),dest);
                Change(dest,null,have,from);
                Change(from,have,null,key);
            } else Change(dest,have,want,key);
        }
        string? original=UserPath(), updated=original;
        var rawMachine=PathMaintenance.MachineRaw;
        var machine=PathBudget.Machine;
        bool manage=!dedicated && PathMaintenance.Manage(o);
        var systemPlan=dedicated?new PathPlan(rawMachine,[],[]):PathMaintenance.SystemPlan(rawMachine);
        bool owned=old?.PathAdded??false;
        if(owned && (remove||move||!o.Path||!Safe.Eq.Equals(Bin(old!),Path.GetDirectoryName(Safe.Child(root,bundle.App.Entry))))){
            var parts=(original??"").Split(';').ToList();
            if(parts.Any(p=>Safe.Eq.Equals(PathMaintenance.Local(p,false),Bin(old!)))){
                parts.RemoveAll(p=>Safe.Eq.Equals(PathMaintenance.Local(p,false),Bin(old!)));
                updated=string.Join(';',parts);
            }
            owned=false;
        }
        var beforeCleanup=updated;
        var keep=remove?null:Path.GetDirectoryName(Safe.Child(root,bundle.App.Entry));
        var userPlan=dedicated?new PathPlan(beforeCleanup,[],[]):PathMaintenance.UserPlan(beforeCleanup,rawMachine,keep);
        if(manage)updated=userPlan.Value;
        if(!remove) Safe.Check(!skipped.Contains(bundle.App.Entry,Safe.Eq),"Protected launcher");
        if(move){
            void VerifyTree(string dir){
                foreach(var file in Directory.EnumerateFileSystemEntries(dir)){
                    Safe.Plain(file);
                    if(Directory.Exists(file)) VerifyTree(file);
                    else Safe.Check(prior.ContainsKey(Path.GetRelativePath(old!.Root,file).Replace('\\','/')),"External data: "+file);
                }
            }
            VerifyTree(old!.Root);
        }
        var result=remove?null:new Install(bundle,root,o.Desktop,o.Menu,owned,
            move||o.Action=="integrate"?old!.Maintenance:HomeDir+"\\"+Safe.Hash(Package.Self)+".exe");
        if(result!=null && o.Path && owned && !PathBudget.Contains(updated,Bin(result))){
            owned=false;
            result=result with {PathAdded=false};
        }
        if(result!=null && o.Path && !owned){
            var bin=Bin(result);
            Safe.Check(bin.IndexOfAny([';','%'])<0);
            if(!PathBudget.Present(machine,updated,bin)){
                updated=PathBudget.Join(updated,bin);
                int projected=PathBudget.Count(machine,updated);
                Safe.Check(PathBudget.Fits(projected)||projected<PathBudget.Count(machine,original),
                    $"PATH: {projected} / {PathBudget.Limit} (cmd.exe). Choose a shorter location or turn off PATH.");
                Safe.Check(updated.Length<32767);
                result=result with {PathAdded=true};
            }
        }
        if(result!=null)result=result with {CreatedDirectories=LegacyData.Owned(old,root,bundle)};
        LegacyData.Plan? migration=null;
        var transfer=new Dictionary<int,LegacyData.CopyItem>();
        if(o.Legacy!=null){
            Safe.Check(o.Action is "install" or "update" or "repair");
            migration=LegacyData.Preview(App,result!,o.Legacy,package);
            foreach(var c in migration.Copies){
                var existing=edits.FindIndex(e=>Safe.Eq.Equals(e.File,c.To));
                if(existing<0){
                    existing=edits.Count;
                    Change(c.To,c.Previous,c.Hash,c.From);
                }else{
                    Safe.Check(edits[existing].Before==c.Previous);
                    edits[existing]=edits[existing] with {After=c.Hash};
                }
                transfer.Add(existing,c);
            }
        }
        var journal=new Journal(switching?registered:old,result,edits,original,updated,imported,
            migration?.Copies.Select(c=>Path.GetRelativePath(root,c.To).Replace('\\','/')).ToArray(),switching);
        var linkOwner=switching?registered:old;
        string? CheckLink(string link,bool was){
            if(dedicated)SuiteInstall.Separate(link);
            Safe.Root(Path.GetDirectoryName(link)!);
            var hash=Safe.Current(link);
            if(hash!=null){
                Safe.Check(was||imported||adopt,"Shortcut already exists: "+link);
                Links.Check(link,switching?Path.Combine(registered!.Root,registered.Bundle.App.Entry):
                    old==null?Safe.Child(root,App.Entry):Safe.Child(old.Root,old.Bundle.App.Entry));
            }
            return hash;
        }
        if(switching){
            if(registered!.Desktop||o.Desktop)CheckLink(Link(true,App),registered.Desktop);
            if(registered.Menu||o.Menu)CheckLink(Link(false,App),registered.Menu);
        }
        string summary=$"{o.Action} · {old?.Bundle.App.Version} → {result?.Bundle.App.Version}\n{root}\nΔ {edits.Count}   ·   PATH {(updated==original?"=":"Δ")}   ·   {skipped.Count} 🔒\n"+string.Join("\n",skipped.Take(12));
        if(switching)summary+=$"\n{registered!.Root} stays unchanged. AI Suite switches to the new folder. Existing PATH entries remain.\n"+
            (o.Legacy==null?"No profile import.":"Read-only profile source: "+o.Legacy+"\nCopied settings will be written only to the new folder.");
        if(result!=null)summary+=$"\nDesktop {o.Desktop}   ·   Start menu {o.Menu}   ·   PATH {o.Path}\n{Bin(result)}";
        if(result!=null){
            int chars=PathBudget.Count(machine,updated), longest=PathBudget.Longest(root,bundle.Files.Keys);
            summary+=$"\nPATH {chars}/{PathBudget.Limit} · max file path {longest}";
            if(PathBudget.Warn(chars))summary+="\nâš  cmd.exe: limited space for build tools.";
            if(longest>=PathBudget.LegacyFileLimit)summary+="\nâš  Long file paths may affect legacy tools.";
        }
        summary+=$"\nSharedSetup v5 · {App.Id} · {App.Version} (r{App.BuildRevision})";
        if(remove)summary+="\n"+edits.Where(e=>e.Before!=null).Sum(e=>new FileInfo(e.File).Length)+" B\n"+string.Join("\n",edits.Select(e=>e.File));
        if(imported) summary+="\n"+old!.Bundle.App.Version+" · "+prior.Count+" ✓";
        if(o.Action=="update"){
            summary+="\n"+string.Join("\n",edits.Where(e=>!transfer.ContainsKey(e.Slot)).Take(20).Select(e=>(e.After==null?"âˆ’ ":e.Before==null?"+ ":"â†» ")+Path.GetRelativePath(root,e.File)));
        }
        if(migration!=null){
            if(migration.Notes!=null)summary+="\n"+string.Join("\n",migration.Notes);
            summary+=$"\n{migration.Source} → {root}\nProfiles +{transfer.Count} · unchanged {migration.Equal} · conflicts kept {migration.Keep.Count} · left in place {migration.InPlace.Count}";
            summary+="\n"+string.Join("\n",migration.Copies.Select(c=>"+ "+Path.GetRelativePath(root,c.To))
                .Concat(migration.Keep.Select(k=>"= "+k)).Concat(migration.InPlace.Select(k=>"â†³ "+k)));
        }
        bool withNetwork=NetworkComponent.Applies(App.Id,o.Action);
        if(withNetwork)summary+="\n"+NetworkComponent.Preview(package,o.IncludeNetwork);
        if(!remove&&!dedicated){
            summary+="\n"+systemPlan.Describe("System · admin")+"\n"+userPlan.Describe(manage?"User":"User · audit only");
            if(systemPlan.Changes.Count>0)summary+="\nSystem PATH pending · --repair-system-path --confirm";
            summary+="\n"+BuildInventory.Summary(App.Id);
        }
        if(!apply)return summary;
        Safe.Check(!Inside(Package.Self,root) && (old==null || !Inside(Package.Self,old.Root)),"Run setup outside the app");
        Directory.CreateDirectory(HomeDir);
        string? obsolete=Read<Journal>(Previous)?.Before?.Maintenance;
        Safe.Plain(Cache);
        string stage=HomeDir+"\\stage-"+Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(stage);
        try {
            foreach(var e in edits.Where(e=>e.After!=null)){
                var dest=Path.Combine(stage,e.Slot.ToString());
                if(transfer.TryGetValue(e.Slot,out var copy)){
                    var from=copy.From;
                    Safe.Root(Path.GetDirectoryName(from)!);
                    Safe.Plain(from);
                    if(copy.Content!=null){
                        Safe.Check(Safe.Current(from)==copy.SourceHash,"Settings changed since preview");
                        using var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                        output.Write(copy.Content);
                    }else File.Copy(from,dest);
                }else if(move) File.Copy(sources[e.Slot],dest);
                else package.Extract(sources[e.Slot],dest);
                Safe.Check(Safe.Hash(dest)==e.After);
            }
            foreach(bool desktop in new[]{true,false}){
                bool was=linkOwner!=null&&(desktop?linkOwner.Desktop:linkOwner.Menu);
                bool use=result!=null&&(desktop?result.Desktop:result.Menu);
                if(!was&&!use && !imported)continue;
                string link=Link(desktop,App);
                var hash=CheckLink(link,was);
                if(hash!=null && use && !move && !switching &&
                    (old==null||Safe.Eq.Equals(old.Bundle.App.Entry,bundle.App.Entry)))continue;
                string ln=stage+"\\"+edits.Count+".lnk";
                if(use){Links.Write(ln,Safe.Child(root,bundle.App.Entry));File.Move(ln,Path.ChangeExtension(ln,null));}
                Change(link,hash,use?Safe.Hash(Path.ChangeExtension(ln,null)):null,"");
            }
            foreach(var e in edits.Where(e=>e.Before!=null)){
                using var probe=File.Open(e.File,FileMode.Open,FileAccess.Read,FileShare.None);
                Safe.Check(Safe.Hash(probe)==e.Before,e.File);
            }
            Safe.Check(original==UserPath(),"PATH changed");
            if(manage||updated!=original)Safe.Check(rawMachine==PathMaintenance.MachineRaw&&machine==PathBudget.Machine,"System PATH changed");
            if(result!=null && !File.Exists(result.Maintenance)){
                Safe.Plain(result.Maintenance);
                File.Copy(Package.Self,result.Maintenance);
            }
            if(result!=null) Safe.Check(Safe.Hash(result.Maintenance)==Path.GetFileNameWithoutExtension(result.Maintenance));
            if(dedicated && o.Action=="install")Safe.Check(SuiteInstall.Available(root),"Folder occupied");
            PrepareBackup(edits);
            Safe.Save(Pending,journal);
            try {
                foreach(var e in edits){
                    Safe.Root(Path.GetDirectoryName(e.File)!);
                    Safe.Leaf(Path.GetFileName(e.File));
                    Safe.Check(Safe.Current(e.File)==e.Before,e.File);
                    if(e.After==null)File.Delete(e.File);
                    else {
                        var src=Path.Combine(stage,e.Slot.ToString());
                        if(Safe.Eq.Equals(Path.GetPathRoot(src),Path.GetPathRoot(e.File))){
                            Directory.CreateDirectory(Path.GetDirectoryName(e.File)!);
                            Safe.Check(Safe.Hash(src)==e.After);
                            File.Move(src,e.File,e.Before!=null);
                        }else Replace(src,e.File,e.Before!=null);
                    }
                }
                if(manage||updated!=original){
                    Safe.Check(original==UserPath() && rawMachine==PathMaintenance.MachineRaw,"PATH changed during install");
                    if(manage)Safe.Check(PathMaintenance.UserPlan(beforeCleanup,rawMachine,keep).Value==userPlan.Value,"PATH locations changed");
                    if(updated!=original) SetPath(updated);
                    Safe.Check(UserPath()==updated,"User PATH verification");
                }
                Register(result);
                if(result!=null) Safe.Save(Receipt,result);
                else File.Delete(Receipt);
                using var shared=withNetwork && o.IncludeNetwork?NetworkComponent.Prepare(package,root):null;
                if(manage&&result!=null){
                    var live=UserPath();
                    Safe.Check(live==updated&&rawMachine==PathMaintenance.MachineRaw&&
                        PathBudget.Present(PathBudget.Machine,live,Bin(result))&&
                        File.Exists(Safe.Child(root,bundle.App.Entry)),"PATH or launcher verification failed");
                    var post=PathMaintenance.UserPlan(live,rawMachine);
                    Safe.Check(post.Value==live,"PATH changed during verification");
                    var systemAfter=PathMaintenance.SystemPlan();
                    summary+=$"\n✓ User PATH · {PathBudget.Count(PathBudget.Machine,live)} · ? {post.Review.Count} · System pending {systemAfter.Changes.Count}";
                }
                File.Move(Pending,Previous,true);
                shared?.Commit();
            } catch {Restore(journal);throw;}
            if(dedicated&&result!=null&&migration!=null)
                summary+=SuitePathReport.TryWrite(result)?"\nManuelle-Pfade.txt · "+HomeDir:"\nPath report was not written. Check the installation folder.";
            if(original!=updated)PathMaintenance.Notify();
            if(!switching)LegacyData.Prune(old,result);
            if(obsolete!=null && obsolete!=Package.Self && obsolete!=old?.Maintenance && obsolete!=registered?.Maintenance && obsolete!=result?.Maintenance &&
                Safe.Eq.Equals(Path.GetDirectoryName(obsolete),HomeDir) && Path.GetExtension(obsolete)==".exe" &&
                File.Exists(obsolete) && Safe.Hash(obsolete)==Path.GetFileNameWithoutExtension(obsolete)){
                try {File.Delete(obsolete);} catch(IOException){}
            }
        } finally {Clean(stage);}
        return summary;
    }
    static void Replace(string source,string dest,bool overwrite){
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        var tmp=dest+".ss-"+Guid.NewGuid().ToString("N");
        try {
            File.Copy(source,tmp);
            Safe.Check(Safe.Hash(source)==Safe.Hash(tmp));
            File.Move(tmp,dest,overwrite);
        } finally {if(File.Exists(tmp))File.Delete(tmp);}
    }
    static void Clean(string dir){
        Safe.Root(dir);
        foreach(var f in Directory.GetFiles(dir)){
            Safe.Plain(f);
            Safe.Check(int.TryParse(Path.GetFileName(f),out _));
            File.Delete(f);
        }
        Directory.Delete(dir);
    }
    void PrepareBackup(List<Edit> edits){
        var fresh=HomeDir+"\\copy-"+Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(fresh);
        try{
            foreach(var e in edits.Where(e=>e.Before!=null)){
                string path=Path.Combine(fresh,e.Slot.ToString());
                File.Copy(e.File,path);
                Safe.Check(Safe.Hash(path)==e.Before);
            }
            if(File.Exists(Previous)) File.Delete(Previous);
            if(Directory.Exists(Cache)) Clean(Cache);
            Directory.Move(fresh,Cache);
        } finally {if(Directory.Exists(fresh))Clean(fresh);}
    }
    static bool CanRestore(Install install,string file,string[]? profiles){
        string key=Path.GetRelativePath(install.Root,file).Replace('\\','/');
        Safe.Relative(key);
        return install.Bundle.Files.ContainsKey(key) ||
            profiles!=null && profiles.Contains(key,Safe.Eq) && Protect(install.Bundle.App,key) &&
            (Path.GetExtension(key).ToLowerInvariant() is ".json" or ".ini" or ".yaml" or ".yml" or ".toml" or ".cfg" or ".prefs" or ".xml" or ".conf" or ".jsonl");
    }
    void Restore(Journal journal){
        SuiteInstall.CheckRollback(App,journal);
        Safe.Root(Cache);
        journal.Before?.Bundle.App.Validate();
        journal.After?.Bundle.App.Validate();
        foreach(var e in journal.Edits){
            Safe.Check(new[]{journal.Before,journal.After}.OfType<Install>().Any(s=>
                s.Bundle.App.Id==App.Id && (Inside(e.File,Safe.Root(s.Root)) &&
                CanRestore(s,e.File,journal.Profiles) ||
                Safe.Eq.Equals(e.File,Link(true,s.Bundle.App))||Safe.Eq.Equals(e.File,Link(false,s.Bundle.App)))),e.File);
            Safe.Root(Path.GetDirectoryName(e.File)!);
            Safe.Leaf(Path.GetFileName(e.File));
            var now=Safe.Current(e.File);
            Safe.Check(now==e.Before||now==e.After,e.File);
            if(now!=e.Before && e.Before!=null) Safe.Check(Safe.Hash(Safe.Child(Cache,e.Slot.ToString()))==e.Before);
        }
        if(journal.OldPath!=journal.NewPath)
            Safe.Check(UserPath()==journal.OldPath||UserPath()==journal.NewPath,"PATH changed");
        Safe.Save(Pending,journal);
        foreach(var e in journal.Edits.AsEnumerable().Reverse()){
            if(Safe.Current(e.File)==e.Before)continue;
            if(e.Before==null) File.Delete(e.File);
            else {
                string backup=Path.Combine(Cache,e.Slot.ToString());
                if(Safe.Eq.Equals(Path.GetPathRoot(backup),Path.GetPathRoot(e.File))){
                    Directory.CreateDirectory(Path.GetDirectoryName(e.File)!);
                    try { File.Move(backup,e.File,true); }
                    catch(UnauthorizedAccessException){
                        // Windows may still be closing a just removed file.
                        Thread.Sleep(1200);
                        Safe.Root(Path.GetDirectoryName(e.File)!);
                        Safe.Check(Safe.Current(e.File)==e.After && Safe.Hash(backup)==e.Before,e.File);
                        File.Move(backup,e.File,true);
                    }
                }else Replace(backup,e.File,true);
            }
        }
        if(journal.OldPath!=journal.NewPath){SetPath(journal.OldPath);Safe.Check(UserPath()==journal.OldPath,"PATH rollback");PathMaintenance.Notify();}
        Register(journal.Imported?null:journal.Before);
        LegacyData.Prune(journal.After,journal.Before);
        if(journal.Imported||journal.Before==null) File.Delete(Receipt);
        else Safe.Save(Receipt,journal.Before);
        File.Delete(Previous);
        File.Delete(Pending);
        Clean(Cache);
    }
}

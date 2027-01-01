using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.Json;

namespace SharedSetup;

// A plan never runs installed commands or resolves network drives.
internal sealed record PathPlan(string? Value,List<string> Changes,List<string> Review)
{
    internal string Describe(string scope)=>$"{scope} PATH · Δ {Changes.Count} · ? {Review.Count}"+
        string.Concat(Changes.Concat(Review).Take(12).Select(s=>"\n"+s));
}
internal static class PathMaintenance
{
    const string MachineKey=@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment";
    const string BackupKey=@"SOFTWARE\SharedSetup\PathMaintenance";
    const RegistryValueOptions Raw=RegistryValueOptions.DoNotExpandEnvironmentNames;
    internal static string MachineRaw{
        get{using var key=Registry.LocalMachine.OpenSubKey(MachineKey);return key?.GetValue("Path","",Raw) as string??"";}
    }
    internal static string? Local(string entry,bool system){
        var s=entry.Trim().Trim('"');
        if(s.Length==0||s.Contains('"')||s.Contains(';'))return null;
        if(s.Contains('%')){
            // Never use a user's variables to rewrite a machine entry.
            var win=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            s=s.Replace("%SystemRoot%",win,StringComparison.OrdinalIgnoreCase)
               .Replace("%windir%",win,StringComparison.OrdinalIgnoreCase);
            // Leave custom variables intact, including those absent in this process.
            if(!system && s.StartsWith("%USERPROFILE%\\",StringComparison.OrdinalIgnoreCase))s=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)+s[13..];
            if(!system && s.StartsWith("%LOCALAPPDATA%\\",StringComparison.OrdinalIgnoreCase))s=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)+s[14..];
            if(s.IndexOfAny(['%',';','"'])>=0)return null;
        }
        if(s.Length<3||!char.IsAsciiLetter(s[0])||s[1]!=':'||s[2]!='\\'||s[3..].IndexOfAny([':', '*','?','/'])>=0)return null;
        if(s.Split('\\').Any(x=>x is ".." or "."))return null;
        return Path.TrimEndingDirectorySeparator(s);
    }
    internal static bool Fixed(string path){
        try{var d=new DriveInfo(path[..3]);return d.DriveType==DriveType.Fixed&&d.IsReady;}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException){return false;}
    }
    // False means verified missing, null means inconclusive. Never interpret access denied as missing.
    internal static bool? Inspect(string path){
        if(!Fixed(path))return null;
        try{
            string here=path[..3];
            foreach(string part in path[3..].Split('\\',StringSplitOptions.RemoveEmptyEntries)){
                here=Path.Combine(here,part);
                var attr=File.GetAttributes(here);
                if((attr&FileAttributes.ReparsePoint)!=0)return null;
                if((attr&FileAttributes.Directory)==0)return null;
            }
            return true;
        }catch(Exception e) when(e is FileNotFoundException or DirectoryNotFoundException){return false;}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){return null;}
    }
    static string? Replacement(string path){
        // Only well-known sibling locations with the expected executable. No search of arbitrary directories.
        foreach(var rule in new[]{
            (@"\Common Files\Oracle\Java\javapath",@"\Common Files\Oracle\Java\java8path","java.exe"),
            (@"\Paragon Software\Linux",@"\Paragon Software\LinuxFS for Windows","extmounter.exe")
        }){
            if(!path.EndsWith(rule.Item1,StringComparison.OrdinalIgnoreCase))continue;
            var parent=path[..^rule.Item1.Length];
            if(!Safe.Eq.Equals(parent,Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)) &&
               !Safe.Eq.Equals(parent,Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)))continue;
            var dir=parent+rule.Item2;
            if(Inspect(dir)==true && File.Exists(Path.Combine(dir,rule.Item3)))return dir;
        }
        return null;
    }
    internal static PathPlan Clean(string? source,string? machine,string? keep=null,
                                    Func<string,bool?>? inspect=null,Func<string,string?>? replacement=null){
        bool system=machine==null;
        var changes=new List<string>();
        var review=new List<string>();
        if(string.IsNullOrEmpty(source))return new(source,changes,review);
        if(source.Contains("\"")&&source.Split(';').Any(v=>v.Count(c=>c=='"')%2!=0))
            return new(source,changes,["? Quoted PATH separator"]);
        inspect??=Inspect;
        replacement??=Replacement;
        var seen=new HashSet<string>(Safe.Eq);
        foreach(var v in (machine??"").Split(';'))if(Local(v,true) is string s)seen.Add(s);
        var parts=source.Split(';'); // Keep the first occurrence in search order.
        var all=new HashSet<string>(parts.Select(v=>Local(v,system)).OfType<string>(),Safe.Eq);
        var result=new List<string>();
        foreach(var entry in parts){
            var p=Local(entry,system);
            if(entry.Length==0){changes.Add("− ∅");continue;}
            if(p==null){result.Add(entry);review.Add("? "+entry);continue;}
            if(seen.Contains(p)){changes.Add("− = "+entry);continue;}
            bool? exists=Safe.Eq.Equals(p,keep)?true:inspect(p);
            if(exists==false){
                var alt=replacement(p);
                if(alt!=null&&!seen.Contains(alt)&&!all.Contains(alt)){
                    result.Add(alt);seen.Add(alt);changes.Add(entry+" → "+alt);
                }else changes.Add("− "+entry);
                continue;
            }
            if(exists==null)review.Add("? "+entry);
            seen.Add(p);result.Add(entry);
        }
        return new(string.Join(';',result),changes,review);
    }
    internal static PathPlan UserPlan(string? source,string machine,string? keep=null){
        var plan=Clean(source,machine,keep);
        if(plan.Review.Contains("? Quoted PATH separator"))return plan;
        foreach(var file in new[]{"obsidian.cmd","readest.cmd"}){
            string current=PathBudget.Join(machine,plan.Value);
            var app=BuildInventory.Locations(file).FirstOrDefault(File.Exists);
            if(app==null)continue;
            string folder=Path.GetDirectoryName(app)!;
            if(Inspect(folder)!=true||folder.IndexOfAny([';','%'])>=0||
               BuildInventory.Directories(current).Any(d=>File.Exists(Path.Combine(d,file))||File.Exists(Path.Combine(d,Path.GetFileName(app)))))continue;
            string candidate=PathBudget.Join(plan.Value,folder);
            if(PathBudget.Warn(PathBudget.Count(machine,candidate))){plan.Review.Add("? PATH budget · "+file);continue;}
            plan.Changes.Add("+ "+folder);
            plan=plan with{Value=candidate};
        }
        return plan;
    }
    internal static void RepairUser(bool undo){
        using var gate=new Mutex(false,@"Local\SharedSetup-v1-"+Environment.UserName.Replace('\\','_'));
        try{Safe.Check(gate.WaitOne(0),"PATH busy");}catch(AbandonedMutexException){}
        try{
            string machine=MachineRaw;
            var before=Engine.UserPath();
            using var backup=Registry.CurrentUser.CreateSubKey(BackupKey);
            string? after;
            if(undo){
                var saved=JsonSerializer.Deserialize<string?[]>((string?)backup.GetValue("Previous",null,Raw)??"null");
                Safe.Check(saved is {Length:2}&&before==saved[1],"User PATH changed");
                after=saved![0];
            }else{
                after=UserPlan(before,machine).Value;
                if(after==before)return;
                Safe.Check(after!=null&&after.Length<32767&&after==UserPlan(after,machine).Value,"User PATH verification");
                var json=JsonSerializer.Serialize(new[]{before,after});
                backup.SetValue("Previous",json,RegistryValueKind.String);
                Safe.Check((string?)backup.GetValue("Previous",null,Raw)==json);
            }
            Safe.Check(Engine.UserPath()==before&&MachineRaw==machine,"Concurrent PATH change");
            Engine.SetPath(after);
            Safe.Check(Engine.UserPath()==after,"User PATH verification");
            Notify();
        }finally{gate.ReleaseMutex();}
    }
    internal static PathPlan SystemPlan()=>SystemPlan(MachineRaw);
    internal static PathPlan SystemPlan(string source){
        var plan=Clean(source,null);
        if(string.IsNullOrEmpty(plan.Value)||plan.Review.Contains("? Quoted PATH separator"))return plan;
        var entries=plan.Value.Split(';').ToList();
        string pf=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string version=DependencyBaseline.Rules.Single(x=>x.File=="pwsh.exe").Target;
        // Only fixed system locations. No paths supplied by the app, user profile or tool output.
        foreach(var (folder,file,expected) in new[]{
            (pf+@"\WindowsApps\Microsoft.PowerShell_"+version+"_x64__8wekyb3d8bbwe","pwsh.exe",Version.Parse(version).ToString(3)),
            (pf+@"\7-Zip","7z.exe",DependencyBaseline.Rules.Single(x=>x.File=="7z.exe").Target),
            (pf+@"\Blender Foundation\Blender 5.3","blender.exe","5.3")
        }){
            if(Inspect(folder)!=true)continue;
            var exe=Path.Combine(folder,file);
            try{
                if(!File.Exists(exe)||File.GetAttributes(exe).HasFlag(FileAttributes.ReparsePoint)||
                   DependencyBaseline.CleanVersion(System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).ProductVersion)!=expected)continue;
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception){continue;}
            int existing=entries.FindIndex(v=>Safe.Eq.Equals(Local(v,true),folder));
            int first=entries.FindIndex(v=>Local(v,true) is string d&&Fixed(d)&&File.Exists(Path.Combine(d,file)));
            if(existing>=0&&first==existing)continue;
            if(first>=0){
                string current=Local(entries[first],true)!;
                // Keep unknown custom tools and newer installations ahead of the baseline.
                if(file=="blender.exe")continue;
                if(file=="7z.exe"&&!current.EndsWith(@"\scoop\shims",StringComparison.OrdinalIgnoreCase))continue;
                if(file=="pwsh.exe"&&!Safe.Eq.Equals(current,pf+@"\PowerShell\7")&&!current.EndsWith(@"\Microsoft\WindowsApps",StringComparison.OrdinalIgnoreCase))continue;
                if(Safe.Eq.Equals(current,pf+@"\PowerShell\7")){
                    try{
                        var v=DependencyBaseline.CleanVersion(System.Diagnostics.FileVersionInfo.GetVersionInfo(Path.Combine(current,file)).ProductVersion);
                        if(!Version.TryParse(v,out var active)||active>=Version.Parse(expected))continue;
                    }catch(Exception e)when(e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception){continue;}
                }
            }
            if(existing<0&&PathBudget.Warn(PathBudget.Count(PathBudget.Join(string.Join(';',entries),folder),PathBudget.User))){
                plan.Review.Add("? PATH budget · "+file);continue;
            }
            if(existing>=0)entries.RemoveAt(existing);
            entries.Insert(first<0?entries.Count:first,folder);
            plan.Changes.Add((existing<0?"+ ":"↑ ")+folder);
        }
        return plan with{Value=string.Join(';',entries)};
    }
    internal static bool Manage(Options o)=>o.Path&&o.Action is ("install" or "update" or "repair" or "move" or "integrate" or "adopt");
    internal static bool Admin=>new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
    sealed record Copy(string Before,string After,RegistryValueKind Kind);
    // Keep privileged recovery data out of user-controlled app receipts.
    internal static void RepairSystem(bool undo){
        Safe.Check(Admin,"Administrator required");
        using var gate=new Mutex(false,@"Global\SharedSetup-SystemPath");
        try {Safe.Check(gate.WaitOne(0),"PATH busy");}catch(AbandonedMutexException){}
        try { WriteSystem(undo); }finally{gate.ReleaseMutex();}
    }
    static void WriteSystem(bool undo){
        using var machine=Registry.LocalMachine.OpenSubKey(MachineKey,true)!;
        string ReadPath()=>machine.GetValue("Path",null,Raw) as string??throw new InvalidDataException("System PATH");
        var before=ReadPath();
        var kind=machine.GetValueKind("Path");
        Safe.Check(kind is RegistryValueKind.String or RegistryValueKind.ExpandString);
        using var bk=Registry.LocalMachine.CreateSubKey(BackupKey);
        string after;
        if(undo){
            var saved=JsonSerializer.Deserialize<Copy>((string?)bk.GetValue("Previous",null,Raw)??"null");
            Safe.Check(saved!=null&&saved.After==before&&saved.Kind==kind,"System PATH changed");
            after=saved!.Before;
        }else{
            after=SystemPlan(before).Value!;
            if(before==after)return;
            Safe.Check(!string.IsNullOrWhiteSpace(after)&&after.Length<32767);
            var json=JsonSerializer.Serialize(new Copy(before,after,kind));
            bk.SetValue("Previous",json,RegistryValueKind.String);
            Safe.Check((string?)bk.GetValue("Previous",null,Raw)==json);
        }
        Safe.Check(ReadPath()==before&&machine.GetValueKind("Path")==kind,"System PATH changed");
        if(!undo)Safe.Check(SystemPlan(before).Value==after,"System PATH inputs changed");
        Safe.Check(ReadPath()==before&&machine.GetValueKind("Path")==kind,"Concurrent system PATH change");
        machine.SetValue("Path",after,kind);
        Safe.Check(ReadPath()==after&&machine.GetValueKind("Path")==kind,"System PATH verification");
        if(!undo)Safe.Check(SystemPlan(after).Value==after,"System PATH needs review");
        Notify();
    }
    internal static bool RequestSystem(){
        if(Admin){RepairSystem(false);return true;}
        using var p=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            Package.Self,"--repair-system-path --confirm"){UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory});
        if(p==null)return false;
        p.WaitForExit();return p.ExitCode==0;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr SendMessageTimeout(IntPtr hwnd,uint msg,UIntPtr w,string l,uint flags,uint timeout,out UIntPtr result);
    internal static void Notify()=>SendMessageTimeout((IntPtr)0xffff,0x1a,UIntPtr.Zero,"Environment",2,600,out _);
    internal static string Destination(Package pkg){
        if(SuiteInstall.Dedicated(pkg.App))return pkg.App.Default;
        string root=pkg.App.Default, shorter=PathBudget.Short(pkg.App);
        if(root==shorter || Directory.Exists(root)||Directory.Exists(shorter)||File.Exists(shorter))return root;
        string bin=Path.GetDirectoryName(Path.Combine(root,pkg.App.Entry))!;
        int n=PathBudget.Count(PathBudget.Machine,PathBudget.Join(PathBudget.User,bin));
        return PathBudget.Warn(n)||PathBudget.Longest(root,pkg.Info.Files.Keys)>=PathBudget.LegacyFileLimit?shorter:root;
    }
}

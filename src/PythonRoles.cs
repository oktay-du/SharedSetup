using Microsoft.Win32;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace SharedSetup;

record PythonPlan(string Json,Dictionary<string,string> Compatibility)
{
    internal static string Digest(string text)=>Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    public string Pin=>Digest(Json);
    public static PythonPlan Parse(string json){
        using var doc=JsonDocument.Parse(json);
        var root=doc.RootElement;
        string Read(string role,string field)=>root.GetProperty(role).GetProperty(field).GetString()!;
        return new(json,new(){
            ["Base"]=Read("base","exe"),["AI"]=Read("ai","exe"),["Training"]=Read("training","exe"),
            ["BaseHash"]=Read("base","sha256"),["DllHash"]=Read("base","dll_sha256"),
            ["AIHash"]=Read("ai","sha256"),["TrainingHash"]=Read("training","sha256"),
            ["AIConfigHash"]=Read("ai","cfg_sha256"),["TrainingConfigHash"]=Read("training","cfg_sha256")
        });
    }
}
static class PythonRoles
{
    const string Version="3.14.11", Ai="2.17.0.dev20261228+cu135", Train="2.14.1+cu132";
    internal static string[] Roles(string id)=>id switch {
        "suite"=>["ai","training"],
        "multitunneldl"=>["base","ai","training"],
        "llm" or "phi"=>["base","ai"],
        "dna" or "mining-fleet"=>["base"],
        _=>[]
    };
    internal static bool Trusted(string? sid)=>sid is "S-1-5-18" or "S-1-5-32-544" or
        "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";
    static void CheckPermissions(string path){
        Safe.Plain(path);
        FileSystemSecurity acl=Directory.Exists(path)?new DirectoryInfo(path).GetAccessControl():new FileInfo(path).GetAccessControl();
        Safe.Check(new RawSecurityDescriptor(acl.GetSecurityDescriptorBinaryForm(),0).DiscretionaryAcl!=null,"Missing file ACL");
        Safe.Check(Trusted(acl.GetOwner(typeof(SecurityIdentifier))?.Value),"Unexpected owner: "+path);
        const FileSystemRights modify=FileSystemRights.Write|FileSystemRights.Delete|FileSystemRights.DeleteSubdirectoriesAndFiles|
            FileSystemRights.ChangePermissions|FileSystemRights.TakeOwnership;
        foreach(FileSystemAccessRule rule in acl.GetAccessRules(true,true,typeof(SecurityIdentifier))){
            if(rule.AccessControlType==AccessControlType.Allow && (rule.PropagationFlags&PropagationFlags.InheritOnly)==0 &&
               (rule.FileSystemRights&modify)!=0) Safe.Check(Trusted(rule.IdentityReference.Value),"Writable runtime: "+path);
        }
    }
    static string FileHash(string file){
        CheckPermissions(file);
        return Safe.Hash(file).ToLowerInvariant();
    }
    internal static void Config(string[] lines,string root){
        var cfg=lines.Select(x=>x.Split('=',2)).Where(x=>x.Length==2)
            .ToDictionary(x=>x[0].Trim(),x=>x[1].Trim(),Safe.Eq);
        Safe.Check(Safe.Eq.Equals(cfg["home"],root) && cfg["version"]==Version &&
            Safe.Eq.Equals(cfg["executable"],Path.Combine(root,"python.exe")) &&
            Safe.Eq.Equals(cfg["include-system-site-packages"],"false"),"Unexpected Python environment");
    }
    static void Distribution(string packages,string name,string version){
        var matches=Directory.GetDirectories(packages,name+"-*.dist-info");
        Safe.Check(matches.Length==1 && Safe.Eq.Equals(Path.GetFileName(matches[0]),name+"-"+version+".dist-info"),"Missing or ambiguous "+name+" "+version);
        CheckPermissions(matches[0]);
        string metadata=Safe.Child(matches[0],"METADATA");
        CheckPermissions(metadata);
        var headers=File.ReadLines(metadata).TakeWhile(x=>x.Length>0).Take(256).ToArray();
        Safe.Check(headers.Contains("Version: "+version) && headers.Any(x=>Safe.Eq.Equals(x.Replace('-','_'),"Name: "+name)),name+" metadata mismatch");
        CheckPermissions(Safe.Child(packages,name));
        CheckPermissions(Safe.Child(packages,name+"/__init__.py"));
    }
    internal static void CheckAiPackages(IEnumerable<string> names){
        Safe.Check(!names.Any(x=>x.Replace('-','_').StartsWith("unsloth_zoo",StringComparison.OrdinalIgnoreCase)),
            "Unsloth Zoo belongs in the training environment");
    }
    public static PythonPlan Inspect(){
        Safe.Check(Environment.Is64BitProcess);
        var pf=Safe.Root(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        var root=Safe.Child(pf,"Python314");
        using var lm=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64);
        using var key=lm.OpenSubKey(@"SOFTWARE\Python\PythonCore\3.14\InstallPath");
        Safe.Check(key?.GetValue("",null,RegistryValueOptions.DoNotExpandEnvironmentNames) is string s &&
            Safe.Eq.Equals(Path.TrimEndingDirectorySeparator(s),root),"System Python registry mismatch");
        CheckPermissions(pf);
        CheckPermissions(root);
        var exe=Safe.Child(root,"python.exe");
        var dll=Safe.Child(root,"python314.dll");
        var core=new {exe,sha256=FileHash(exe),dll_sha256=FileHash(dll)};
        foreach(var file in new[]{exe,dll})
            Safe.Check(FileVersionInfo.GetVersionInfo(file).ProductVersion==Version,"Python version mismatch");
        var envs=Safe.Child(pf,"Python314-Setup");
        CheckPermissions(envs);
        (string exe,string sha256,string cfg_sha256) Env(string folder,bool training){
            string dir=Safe.Child(envs,folder);
            foreach(string sub in new[]{"Scripts","Lib","Lib/site-packages"})CheckPermissions(Safe.Child(dir,sub));
            CheckPermissions(dir);
            var cfg=Safe.Child(dir,"pyvenv.cfg");
            var cfgHash=FileHash(cfg);
            Config(File.ReadAllLines(cfg),root);
            var packages=Safe.Child(dir,"Lib/site-packages");
            Distribution(packages,"torch",training?Train:Ai);
            if(training){
                Distribution(packages,"unsloth","2026.12.17");
                Distribution(packages,"unsloth_zoo","2026.12.14");
            }
            else CheckAiPackages(Directory.EnumerateFileSystemEntries(packages).Select(x=>Path.GetFileName(x)));
            var bin=Safe.Child(dir,"Scripts/python.exe");
            return (bin,FileHash(bin),cfgHash);
        }
        var a=Env("KI",false);
        var t=Env("Unsloth-2026.12.17",true);
        return PythonPlan.Parse(JsonSerializer.Serialize(new{schema=3,python=Version,gil=true,jit=true,@base=core,
            ai=new {a.exe,a.sha256,a.cfg_sha256,torch=Ai,cuda="13.5"},
            training=new {t.exe,t.sha256,t.cfg_sha256,torch=Train,cuda="13.2",unsloth="2026.12.17",unsloth_zoo="2026.12.14"}}));
    }
    public static string Status(string id){
        if(Roles(id).Length==0)return "not-required";
        try {
            var store=new MachineStore();
            var value=store.Get(Approval.Key);
            if(value==null)return "missing";
            return value==Inspect().Json?"approved":"invalid";
        }catch{return "invalid";}
    }
    public static object Capabilities(string id)=>new{sharedSetupV3=new{schema=3,appId=id,roles=Roles(id),approval=Status(id),verified=false}};
}

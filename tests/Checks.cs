namespace SharedSetup;

sealed class MemoryRegistry(int failAt=0):IRoleStore
{
    internal Dictionary<string,string> Data=new();
    int writes;
    public string? Get(string name)=>Data.GetValueOrDefault(name);
    public void Put(string name,string? value){
        if(++writes==failAt)throw new IOException("injected");
        if(value==null)Data.Remove(name);else Data[name]=value;
    }
}
static class Checks
{
    static int count;
    static void Check(bool success){
        if(!success)throw new Exception("Test failed "+count);
        count++;
    }
    static void Reject(Action operation){
        try{operation();}catch(Exception e)when(e is InvalidDataException or IOException or ArgumentException or KeyNotFoundException){count++;return;}
        throw new Exception("Expected rejection "+count);
    }
    [STAThread]
    static void Main(){
        PathBudget.SelfTest();
        SuiteChecks.Test(Check,Reject);
        TargetChecks.Test(Check,Reject);
        var fakePlan=PathMaintenance.Clean(@"C:\bin;C:\BIN\;C:\old;C:\offline;\\box\tool;%X%\bin;C:\new;C:\sys;;",
            @"c:\SYS",@"C:\new",d=>d==@"C:\offline"?null:d==@"C:\bin",d=>d==@"C:\old"?@"D:\moved":null);
        Check(fakePlan.Value==@"C:\bin;D:\moved;C:\offline;\\box\tool;%X%\bin;C:\new");
        Check(fakePlan.Changes.Count==5&&fakePlan.Review.Count==3);
        Check(PathMaintenance.Clean(@"C:\a;C:\b;C:\a;C:\b",null,null,_=>true).Value==@"C:\a;C:\b");
        Check(PathMaintenance.Clean(@"X:\old;D:\bin","",null,x=>x==@"D:\bin",_=>@"D:\bin").Value==@"D:\bin");
        Check(PathMaintenance.Clean("\"C:\\bin;here\";C:\\bin","").Changes.Count==0);
        Check(PathMaintenance.Clean(null,null).Value==null);
        Check(PathMaintenance.Local(@"%USERPROFILE%\bin",true)==null);
        Check(PathMaintenance.Local(@"%USERPROFILE%\bin",false)==Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"bin"));
        Check(PathMaintenance.Local(@"\\remote\tool",false)==null);
        Check(!PathMaintenance.Manage(new Options("uninstall","")));
        Check(!PathMaintenance.Manage(new Options("install","",Path:false)));
        foreach(string appId in new[]{"suite","llm","phi","dna","mining-fleet","multitunneldl"}){
            var dependencies=BuildInventory.Scan("",appId);
            Check(dependencies.Any(t=>t.Command=="pwsh.exe"&&t.Reference=="7.7.1"));
            Check(dependencies.Any(t=>t.Command=="python.exe"&&t.Reference=="3.14.11"));
        }
        var rules=DependencyBaseline.Rules;
        Check(rules.Select(r=>r.Id).Distinct(Safe.Eq).Count()==rules.Length);
        Check(rules.All(r=>r.File==null||BuildInventory.Catalog.Any(t=>t.File==r.File)));
        var zipRule=rules.Single(r=>r.File=="7z.exe");
        Check(DependencyBaseline.State(zipRule,"26.06",null)=="Update");
        Check(DependencyBaseline.State(zipRule,"27.01",null)=="Newer");
        Check(DependencyBaseline.State(zipRule,"?",null)=="Review");
        Check(DependencyBaseline.State(rules.Single(r=>r.File=="python.exe"),"3.14.0",null)=="Pinned");
        Check(DependencyBaseline.State(zipRule,"",new("7z.exe","","","example",1,"","",true))=="Local");
        var planned=new DependencyBaseline.Row(zipRule,"26.06","Update",true,"","27.0");
        var command=DependencyBaseline.Arguments(planned);
        Check(command.Contains("--exact")&&command.Contains("26.07")&&!command.Contains("27.0"));
        Reject(()=>DependencyBaseline.Arguments(planned with{Installed="27.0"}));
        Reject(()=>DependencyBaseline.Arguments(planned with{Spec=rules.Single(r=>r.File=="python.exe")}));
        Check(PathMaintenance.Clean(string.Join(';',Enumerable.Repeat(@"C:\long\folder",800)),"",null,_=>true).Value==@"C:\long\folder");
        var plan=PythonPlan.Parse("""
          {"base":{"exe":"Base","sha256":"h1","dll_sha256":"dll"},"ai":{"exe":"AI","sha256":"h2","cfg_sha256":"a"},"training":{"exe":"Training","sha256":"h3","cfg_sha256":"t"}}
          """);
        Check(plan.Compatibility.Count==9 && plan.Compatibility["TrainingConfigHash"]=="t" && plan.Compatibility["DllHash"]=="dll");
        var permissions=new System.Security.AccessControl.RegistrySecurity();
        permissions.SetSecurityDescriptorSddlForm("O:BAD:(A;;KA;;;SY)(A;;KA;;;BA)(A;;KR;;;BU)");
        MachineStore.VerifyAcl(permissions);
        permissions.SetSecurityDescriptorSddlForm("O:BAD:(A;;KA;;;SY)(A;;KW;;;BU)");
        Reject(()=>MachineStore.VerifyAcl(permissions));
        permissions.SetSecurityDescriptorSddlForm("O:BUD:(A;;KR;;;BU)");
        Reject(()=>MachineStore.VerifyAcl(permissions));
        var db=new MemoryRegistry();
        Reject(()=>Approval.Change(db,plan,false,"other"));
        Check(db.Data.Count==0);
        Approval.Change(db,plan,false,plan.Pin);
        Check(db.Data.Count==11 && db.Get(Approval.Key)==plan.Json);
        Approval.Change(db,plan,false,plan.Pin);
        var saved=new Dictionary<string,string>(db.Data);
        Approval.Change(db,plan,true,plan.Pin);
        Check(db.Data.Count==0);
        for(int i=1;i<=11;i++){
            var fail=new MemoryRegistry(i);
            Reject(()=>Approval.Change(fail,plan,false,plan.Pin));
            Check(fail.Data.Count==0);
            var revoke=new MemoryRegistry(i){Data=new(saved)};
            Reject(()=>Approval.Change(revoke,plan,true,plan.Pin));
            Check(saved.Count==revoke.Data.Count && saved.All(x=>revoke.Get(x.Key)==x.Value));
        }
        foreach(var p in plan.Compatibility){
            db=new MemoryRegistry();
            db.Data[p.Key]="different";
            Reject(()=>Approval.Change(db,plan,false,plan.Pin));
            Check(db.Data.Count==1 && db.Get(p.Key)=="different");
            db.Data[p.Key]=p.Value;
            Approval.Change(db,plan,false,plan.Pin);
            Approval.Change(db,plan,true,plan.Pin);
            Check(db.Data.Count==1 && db.Get(p.Key)==p.Value);
        }
        db=new MemoryRegistry();
        db.Data=new(plan.Compatibility);
        Reject(()=>Approval.Change(db,plan,false,plan.Pin));
        Check(db.Data.Count==9 && db.Get(Approval.Key)==null);
        db.Data.Clear();
        db.Data[Approval.Key]="unknown";
        Reject(()=>Approval.Change(db,plan,false,plan.Pin));
        db.Data[Approval.Key]=plan.Json;
        Reject(()=>Approval.Change(db,plan,true,plan.Pin));
        string[] lines=[@"home = C:\core","version = 3.14.11",@"executable = C:\core\python.exe","include-system-site-packages = false"];
        PythonRoles.Config(lines,@"C:\core");
        foreach(string value in new[]{"true","1","false # other"})
            Reject(()=>PythonRoles.Config([..lines[..3],"include-system-site-packages = "+value],@"C:\core"));
        Reject(()=>PythonRoles.Config([..lines,"Home = X"],@"C:\core"));
        Reject(()=>PythonRoles.Config(lines,@"C:\other"));
        PythonRoles.CheckAiPackages(["unsloth","torch"]);
        Reject(()=>PythonRoles.CheckAiPackages(["unsloth_zoo"]));
        Reject(()=>PythonRoles.CheckAiPackages(["Unsloth-Zoo-1.0.dist-info"]));
        Check(PythonRoles.Roles("unrelated").Length==0);
        Check(PythonRoles.Roles("suite").SequenceEqual(new[]{"ai","training"}));
        Check(PythonRoles.Roles("llm").SequenceEqual(new[]{"base","ai"}));
        var app=new Profile("suite","Suite","1.2.3","Demo","Demo.exe",["LICENSE"],[]);
        Check(PathBudget.Short(app with {Folder=@"C:\AI"})==@"C:\AI");
        Check(PathBudget.Short(app).Length<=app.Default.Length);
        Check(PathBudget.Fits(8180)&&!PathBudget.Fits(8181));
        Check(PathBudget.Present(@"C:\Tools\",null,@"c:\tools"));
        Check(!PathBudget.Present(@"C:\Toolset",null,@"c:\tools"));
        Check(PathBudget.Warn(6455)&&!PathBudget.Warn(4426));
        var newer=app with {BuildRevision=1};
        Check(Engine.Upgrade(app,newer,false,false,false));
        Check(!Engine.Upgrade(newer,app,false,true,true));
        Check(Engine.Upgrade(app,app,false,true,true));
        Check(!Engine.Upgrade(app,app,false,true,false));
        Check(!Engine.Upgrade(app,app,false,false,true));
        Check(Engine.Upgrade(app,app,true,false,false));
        Check(!Engine.Upgrade(app,app with {Version="1.0.1"},true,true,true));
        Check(Engine.Upgrade(newer,app with {Version="1.2.4"},false,false,false));
        var inventory=new Baseline(app.Id,app.Version,app.Entry,[],new(){[app.Entry]=new string('A',64)});
        inventory.Validate(newer);
        Reject(()=>(inventory with {BuildRevision=2}).Validate(newer));
        Reject(()=>(inventory with {BuildRevision=-1}).Validate(newer));
        Check(!Engine.Upgrade(newer,app,true,true,true));
        var state=new Install(new Bundle(newer,inventory.Files,"hash"),"fixture",false,false,false,"test.exe");
        var journal=new Journal(state,state with {Bundle=state.Bundle with {App=newer with {BuildRevision=2}}},[],null,null);
        var bytes=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(journal);
        var savedState=System.Text.Json.JsonSerializer.Deserialize<Journal>(bytes)!;
        Check(savedState.Before!.Bundle.App.BuildRevision==1 && savedState.After!.Bundle.App.BuildRevision==2);
        var oldJson=System.Text.Json.JsonSerializer.Serialize(app).Replace(",\"BuildRevision\":0","");
        Check(!oldJson.Contains("BuildRevision") && System.Text.Json.JsonSerializer.Deserialize<Profile>(oldJson)!.BuildRevision==0);
        Reject(()=>(app with {BuildRevision=-1}).Validate());
        Check(Engine.Protect(app,"runtime-approval.sha256") && Engine.Protect(app,"config/runtime-approval.json"));
        Check(!Engine.Protect(app,"Demo.exe"));
        string dir=Directory.CreateTempSubdirectory("ss-link-").FullName;
        string link=Path.Combine(dir,"test.lnk");
        try{
            var target=Path.Combine(dir,"example.exe");
            Links.Write(link,target);
            Links.Check(link,target);
            Reject(()=>Links.Check(link,target+"2"));
        }finally{File.Delete(link);Directory.Delete(dir);}
        string sample=Directory.CreateTempSubdirectory("ss-profiles-").FullName;
        try{
            string a=Directory.CreateDirectory(Path.Combine(sample,"old")).FullName;
            string b=Directory.CreateDirectory(Path.Combine(sample,"fresh")).FullName;
            string nested=Directory.CreateDirectory(Path.Combine(b,"keep","empty")).FullName;
            Check(LegacyData.Empty(b));
            var demo=new Profile("llm","Tester","1.0.0","Tester","LLM Autotune Bot.exe",
                ["LICENSE"],["settings.json","Profiles","runs"]);
            var sampleFiles=new Dictionary<string,string>{{demo.Entry,"TEST"},{"lib/util/demo.dll","TEST"},{"keep/empty/data.dll","TEST"}};
            var current=new Install(new(demo,sampleFiles,"engine"),b,false,false,false,"");
            Reject(()=>LegacyData.Preview(demo,current,a));
            File.WriteAllText(Path.Combine(a,"Start.ps1"),"ignore");
            Directory.CreateDirectory(Path.Combine(a,"llm_autotune_bot"));
            File.WriteAllText(Path.Combine(a,"llm_autotune_bot","__main__.py"),"ignore");
            Check(LegacyData.Match(demo,a)!=null);
            Reject(()=>LegacyData.Preview(demo,current,b));
            var settings=Path.Combine(a,"settings.json");
            File.WriteAllText(settings,"{}");
            var profiles=Directory.CreateDirectory(Path.Combine(a,"Profiles")).FullName;
            foreach(string k in new[]{"profile.json","secret.json","bad.cmd","access-token.json","session.exe","a.db"})
                File.WriteAllText(Path.Combine(profiles,k),"{}");
            var preview=LegacyData.Preview(demo,current,a);
            Check(preview.Copies.Count==2 && preview.InPlace.Count==5 && preview.Keep.Count==0);
            Check(!File.Exists(Path.Combine(b,"settings.json")));
            File.WriteAllText(Path.Combine(b,"settings.json"),"local");
            Check(!LegacyData.Empty(b));
            preview=LegacyData.Preview(demo,current,a);
            Check(preview.Copies.Count==1 && preview.Keep.Count==1);
            sampleFiles["settings.json"]=Safe.Hash(Path.Combine(b,"settings.json"));
            Check(LegacyData.Preview(demo,current,a).Copies.Count==2);
            File.WriteAllText(Path.Combine(b,"settings.json"),"{}");
            Check(LegacyData.Preview(demo,current,a).Equal==1);
            var owned=LegacyData.Owned(null,b,current.Bundle);
            Check(owned.Length==2 && owned.Contains("lib/util") && owned.Contains("lib"));
            var generated=Directory.CreateDirectory(Path.Combine(b,"lib","util")).FullName;
            current=current with {CreatedDirectories=owned};
            File.WriteAllText(Path.Combine(generated,"external.txt"),"keep");
            LegacyData.Prune(current,null);
            Check(File.Exists(Path.Combine(generated,"external.txt")));
            File.Delete(Path.Combine(generated,"external.txt"));
            LegacyData.Prune(current,null);
            Check(!Directory.Exists(generated) && Directory.Exists(nested));
        } finally{
            if(Path.GetDirectoryName(sample)==Path.TrimEndingDirectorySeparator(Path.GetTempPath()) && Path.GetFileName(sample).StartsWith("ss-profiles-"))Directory.Delete(sample,true);
        }
        Console.WriteLine($"{count} checks passed");
    }
}

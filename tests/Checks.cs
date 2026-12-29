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
        Console.WriteLine($"{count} checks passed");
    }
}

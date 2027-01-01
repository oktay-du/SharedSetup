using Microsoft.Win32;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;

namespace SharedSetup;

interface IRoleStore
{
    string? Get(string name);
    void Put(string name,string? value);
}
sealed class MachineStore:IRoleStore
{
    const string Canonical=@"SOFTWARE\App-Verbund\SharedSetup\v3";
    const string Legacy=@"SOFTWARE\MultiTunnelDL\PythonRoles\v1";
    static string PathFor(string name)=>name switch {
        Approval.Key=>Canonical, Approval.Owner=>Canonical+@"\Management", _=>Legacy
    };
    internal static void VerifyAcl(RegistrySecurity acl){
        Safe.Check(new RawSecurityDescriptor(acl.GetSecurityDescriptorBinaryForm(),0).DiscretionaryAcl!=null,"Missing registry ACL");
        Safe.Check(PythonRoles.Trusted(acl.GetOwner(typeof(SecurityIdentifier))?.Value),"Unexpected registry owner");
        const RegistryRights write=RegistryRights.SetValue|RegistryRights.CreateSubKey|RegistryRights.CreateLink|
            RegistryRights.Delete|RegistryRights.ChangePermissions|RegistryRights.TakeOwnership;
        foreach(RegistryAccessRule rule in acl.GetAccessRules(true,true,typeof(SecurityIdentifier))){
            if(rule.AccessControlType!=AccessControlType.Allow || (rule.RegistryRights&write)==0)continue;
            var sid=rule.IdentityReference.Value;
            // CREATOR OWNER is resolved when a child is created. Check each concrete owner separately.
            Safe.Check(sid=="S-1-3-0"||PythonRoles.Trusted(sid),"Untrusted registry writer");
        }
    }
    static void CheckPath(RegistryKey root,string path){
        string prefix="";
        foreach(var part in path.Split('\\')){
            prefix=prefix.Length==0?part:prefix+"\\"+part;
            using var k=root.OpenSubKey(prefix);
            if(k==null)break;
            VerifyAcl(k.GetAccessControl());
        }
    }
    public string? Get(string name){
        using var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64);
        CheckPath(root,PathFor(name));
        using var key=root.OpenSubKey(PathFor(name));
        if(key==null || !key.GetValueNames().Contains(name,Safe.Eq))return null;
        Safe.Check(key.GetValueKind(name)==RegistryValueKind.String,"Wrong registry type");
        return (string)key.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames)!;
    }
    public void Put(string name,string? value){
        using var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64);
        CheckPath(root,PathFor(name));
        using var key=root.CreateSubKey(PathFor(name));
        VerifyAcl(key.GetAccessControl());
        if(value==null)key.DeleteValue(name,false);
        else key.SetValue(name,value,RegistryValueKind.String);
    }
}
static class Approval
{
    internal const string Key="PythonApproval", Owner="ManagedCompatibility";
    internal static void Change(IRoleStore store,PythonPlan plan,bool remove,string pin){
        Safe.Check(pin==plan.Pin,"Plan changed");
        var current=store.Get(Key);
        var owner=store.Get(Owner);
        Safe.Check(current==null||current==plan.Json,"Conflicting approval");
        var values=plan.Compatibility;
        var before=values.Keys.ToDictionary(k=>k,k=>store.Get(k));
        foreach(var pair in before)
            Safe.Check(pair.Value==null||pair.Value==values[pair.Key],"Conflicting legacy value: "+pair.Key);
        var owned=before.Where(x=>x.Value==null).Select(x=>x.Key).ToArray();
        if(owner!=null){
            Safe.Check(owner.StartsWith(pin+":",StringComparison.Ordinal),"Unknown managed state");
            owned=owner[(pin.Length+1)..].Split(',',StringSplitOptions.RemoveEmptyEntries);
            Safe.Check(owned.All(values.ContainsKey) && owned.Distinct().Count()==owned.Length &&
                before.All(x=>x.Value!=null||owned.Contains(x.Key)),"Compatibility ownership mismatch");
        }else Safe.Check(!remove && current==null,"Unmanaged approval");
        Safe.Check(owned.Length>0,"A complete unmanaged compatibility adapter must be disabled by its owner first");
        var undo=new Stack<(string key,string? value)>();
        void Set(string key,string? old,string? next){
            if(old==next)return;
            Safe.Check(store.Get(key)==old,"Registry changed during operation");
            store.Put(key,next);
            undo.Push((key,old));
            Safe.Check(store.Get(key)==next,"Write verification failed");
        }
        try{
            if(!remove)Set(Owner,owner,pin+":"+string.Join(',',owned));
            foreach(string k in owned)Set(k,before[k],remove?null:values[k]);
            if(remove)Safe.Check(owned.All(k=>store.Get(k)==null),"Legacy adapter still active");
            Set(Key,current,remove?null:plan.Json);
            if(remove)Set(Owner,owner,null);
        }catch(Exception first){
            var errors=new List<Exception>{first};
            while(undo.TryPop(out var item)){
                try{store.Put(item.key,item.value);}catch(Exception ex){errors.Add(ex);}
            }
            if(errors.Count>1)throw new AggregateException(errors);
            throw;
        }
    }
    public static int Command(string[] args){
        var store=new MachineStore();
        if(args is ["--python-status",var output]){
            using var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write);
            var active=store.Get(Key);
            JsonSerializer.Serialize(file,new {schema=3,approval=PythonRoles.Status("suite"),
                currentPin=active==null?null:PythonPlan.Digest(active),verified=false});
            return 0;
        }
        if(args is ["--python-plan",var dest]){
            var plan=PythonRoles.Inspect();
            using var doc=JsonDocument.Parse(plan.Json);
            Safe.Check(!File.Exists(dest));
            using var file=new FileStream(dest,FileMode.CreateNew,FileAccess.Write);
            JsonSerializer.Serialize(file,new {plan.Pin,PythonApproval=doc.RootElement,
                approval=PythonRoles.Status("suite"),verified=false,legacy=plan.Compatibility.Keys.ToDictionary(
                    k=>k,k=>store.Get(k) is not string v?"missing":v==plan.Compatibility[k]?"matching":"conflict")});
            return 0;
        }
        Safe.Check(args is ["--python-approve" or "--python-revoke",_, "--confirm"],"Expected action, plan digest and --confirm");
        using var token=WindowsIdentity.GetCurrent();
        Safe.Check(new WindowsPrincipal(token).IsInRole(WindowsBuiltInRole.Administrator),"Administrator required");
        using var gate=new Mutex(false,@"Global\SharedSetup-v3-python");
        try{Safe.Check(gate.WaitOne(0),"Busy");}catch(AbandonedMutexException){}
        try{
            var plan=args[0]=="--python-revoke"?PythonPlan.Parse(store.Get(Key)??throw new InvalidDataException("Missing approval")):PythonRoles.Inspect();
            Change(store,plan,args[0]=="--python-revoke",args[1]);
            return 0;
        }finally{gate.ReleaseMutex();}
    }
}

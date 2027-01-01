using System.Reflection;
using System.Text.Json;

namespace SharedSetup;

internal static class ReleaseCatalog
{
    internal record Contract(string Repository,string Entry,string Cli,string Check,string Mcp,string[] RequiredFiles,string[] OptionalTargets,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? InstallFolder=null);
    static byte[] Load(string name){
        using var stream=typeof(ReleaseCatalog).Assembly.GetManifestResourceStream(name)??throw new InvalidDataException(name);
        using var ms=new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }
    internal static readonly Dictionary<string,Contract> Apps=JsonSerializer.Deserialize<Dictionary<string,Contract>>(Load("SharedSetup.apps.json"))!;
    static readonly TargetFeed.Snapshot Targets=TargetFeed.Parse(Load("SharedSetup.windows.json"),TargetFeed.Embedded());
    public static object Snapshot()=>new{repository="oktay-du/SharedSetup",windows=Targets,apps=Apps};
    public static void Check(Profile profile,Dictionary<string,string> files){
        if(!Apps.TryGetValue(profile.Id,out var spec))return; // third-party products are supported
        if(spec.InstallFolder!=null) Safe.Check(profile.Folder==spec.InstallFolder,"Unexpected program folder for "+profile.Id);
        Safe.Check(profile.Entry==spec.Entry,"Unexpected desktop entry for "+profile.Id);
        foreach(string key in spec.RequiredFiles.Append(spec.Cli).Append(spec.Entry)){
            Safe.Relative(key);
            Safe.Check(files.ContainsKey(key),"Missing required program file: "+key);
        }
        foreach(var target in spec.OptionalTargets)
            Safe.Check(Targets.Versions.ContainsKey(target),"Unknown optional dependency: "+target);
        if(profile.Id=="sharedsetup"){
            Safe.Check(files["catalog/windows.json"]==Safe.Hash(new MemoryStream(Load("SharedSetup.windows.json"))));
            Safe.Check(files["catalog/apps.json"]==Safe.Hash(new MemoryStream(Load("SharedSetup.apps.json"))));
        }
    }
}

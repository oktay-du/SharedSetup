using System.Diagnostics;
using System.Text.Json;
namespace SharedSetup;

record EndPoint(string App,string Label,string Command,string[] Args);
record Operation(string Id,string En,string De,string Tr,string Help,bool Auto=false)
{
    internal string Title(int lang)=>lang switch{1=>De,2=>Tr,_=>En};
}
static class Workbench
{
    internal static readonly Operation[] Catalog=[
        new("check","Startup check","Starttest","Başlatma testi","Launch the registered diagnostic CLI and return its exit status.",true),
        new("verify","Verify files","Dateien prüfen","Dosyaları doğrula","Verify the checksums of packaged program files. Preserved settings stay private.",true),
        new("cpu","CPU test · 64 MiB","CPU-Test · 64 MiB","CPU testi · 64 MiB","Hash 64 MiB of synthetic data and report duration in milliseconds.",true),
        new("scan","Scan software","Software erfassen","Yazılımı tara","Refresh local file versions, packages and paths for this PC."),
        new("start","Launch app","App starten","Uygulamayı başlat","Open the selected installed application on the target PC's interactive desktop."),
        new("enable","Autostart on","Autostart ein","Otomatik başlat","Add a verified login shortcut for the selected application on the target PC."),
        new("disable","Autostart off","Autostart aus","Otomatik başlatmayı kapat","Remove only the matching network-managed startup shortcut.")];
    internal static EndPoint Endpoint(string id){
        var s=Network.Installed(id);
        var app=s.Bundle.App;
        string file=app.Entry;
        string[] initial=id switch{
            "suite" or "mining-fleet"=>["--mcp"],
            "multitunneldl"=>["mcp"],
            "llm" or "phi"=>["--cli","mcp"],
            "dna"=>["-E","-s","-B",Safe.Child(s.Root,"DNA_Software/Launcher/dna_cli.py"),"mcp"],
            _=>throw new InvalidDataException()};
        if(id=="suite")file="AI-Suite-CLI.exe";
        if(id=="multitunneldl")file="dist/Windows/multitunneldl-cli.exe";
        if(id=="phi"){
            foreach(var rc in new[]{"agent.py","app_control_v1.py","bridge.py","ui_language.py"})Network.CheckFile(s,rc);
            string home=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var interpreter=new[]{"Python314","Python313","Python315"}.Select(v=>Path.Combine(home,v,"python.exe")).First(File.Exists);
            return new(id,app.Name,interpreter,["-E","-s","-B",Safe.Child(s.Root,"agent.py"),"mcp"]);
        }
        if(id=="dna"){
            Network.CheckFile(s,"DNA_Software/Launcher/dna_cli.py");
            file=s.Bundle.Files.Keys.Single(k=>k.StartsWith("DNA_Software/Windows/Python/cpython-",StringComparison.Ordinal) && k.EndsWith("/python.exe",StringComparison.Ordinal));
        }
        Network.CheckFile(s,file);
        return new(id,app.Name,Safe.Child(s.Root,file),initial);
    }
    static object Schema(Dictionary<string,string> props)=>new {
        type="object",properties=props.ToDictionary(p=>p.Key,p=>new {type="string",description=p.Value}),
        required=props.Keys.ToArray(),additionalProperties=false};
    static object Instructions()=>new{
        actions=Catalog,apps=Network.Ids,targets=new[]{"MSI","ASUS","Auto"},
        policy="Auto selects an online computer with a shorter local queue, preferring MSI for ties. Confirm launch and login changes with the operator. Remote tasks are limited to the seven listed commands. Use the local native MCP server of each application for product-specific operations.",
        devices=new[]{"MSI","ASUS"}.Select(pc=>new {device=pc,online=Network.Live(pc)!=null})};
    public static object Run(string action,string pc,string id){
        var cfg=Network.Config();
        Safe.Check(pc==cfg.Local||pc==cfg.Peer||pc=="Auto");
        if(action=="catalog")return Instructions();
        if(action=="state")return new[]{cfg.Local,cfg.Peer}.Where(d=>d==pc||pc=="Auto").Select(d=>{
            var s=Network.Live(d);
            return new {device=d,online=s!=null,time=s?.Time,apps=s?.Products,mining=s?.Mining,activity=s?.Activity,jobs=s?.Results};}).ToArray();
        if(action=="inventory")return Network.Live(pc)?.Inventory??throw new InvalidDataException("Choose online PC");
        if(action=="endpoint"){Safe.Check(pc==cfg.Local);return Endpoint(id);}
        return new {request=Network.Enqueue(pc,id,action)};
    }
    static object Reply(JsonElement message){
        string method=message.GetProperty("method").GetString()!;
        if(method=="initialize")return new{protocolVersion="2025-03-26",capabilities=new{tools=new{}},serverInfo=new{name="sharedsetup",version="4.1.0"},instructions="Call apps_catalog first. Target PC must be explicit for startup changes. Ask before changing login state or starting an app."};
        if(method=="ping")return new{};
        if(method=="tools/list"){
            var tools=new List<object>{
                new{name="apps_catalog",description="Common operations and identifiers for the six applications.",inputSchema=Schema(new())},
                new{name="apps_state",description="Read live receipts, versions, startup and request results.",inputSchema=Schema(new(){{"pc","MSI, ASUS, Auto"}})},
                new{name="apps_inventory",description="Private inventory including program paths. Query only on request.",inputSchema=Schema(new(){{"pc","MSI or ASUS"}})}};
            foreach(var op in Catalog)tools.Add(new{name="apps_"+op.Id,description=op.De+" · "+op.Help,inputSchema=Schema(new(){{"pc",op.Auto?"MSI, ASUS, Auto":"MSI or ASUS"},{"app",string.Join(", ",Network.Ids)}})});
            return new{tools};
        }
        if(method!="tools/call")throw new InvalidDataException();
        var p=message.GetProperty("params");
        var name=p.GetProperty("name").GetString()!;
        Safe.Check(name is "apps_state" or "apps_inventory" or "apps_catalog" || Catalog.Any(op=>"apps_"+op.Id==name));
        var args=p.TryGetProperty("arguments",out var a)?a:default;
        string ReadArg(string k,string def="")=>args.ValueKind==JsonValueKind.Object&&args.TryGetProperty(k,out var value)?value.GetString()??def:def;
        try{
            var output=Run(name[5..],ReadArg("pc",name=="apps_catalog"?"Auto":""),ReadArg("app"));
            return new {content=new[]{new {type="text",text=JsonSerializer.Serialize(output)}}};
        }catch(Exception e){return new {isError=true,content=new[]{new {type="text",text=e.Message}}};}
    }
    internal static int Server(){
        while(Console.ReadLine() is string line){
            if(line.Length>65536)return 1;
            object? id=null;
            try{
                using var msg=JsonDocument.Parse(line);
                if(!msg.RootElement.TryGetProperty("id",out var key))continue;
                id=key.Clone();
                Console.WriteLine(JsonSerializer.Serialize(new{jsonrpc="2.0",id,result=Reply(msg.RootElement)}));
            }catch(Exception){Console.WriteLine(JsonSerializer.Serialize(new{jsonrpc="2.0",id,error=new {code=-32602,message="Invalid request"}}));}
            Console.Out.Flush();
        }
        return 0;
    }
}

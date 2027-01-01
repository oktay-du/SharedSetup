using System.Text;
using System.Text.Json;

namespace SharedSetup;

// The caller can only request the operation appropriate for this embedded bundle.
// No remote path, command, network enrollment or silent acceptance is supported.
static class SetupServer
{
    internal static Options Choose(Package package, Engine engine)
    {
        var prior=engine.State;
        bool install=prior==null||SuiteInstall.Switching(package.App,prior);
        return new Options(install?"install":"update",
            install?PathMaintenance.Destination(package):prior!.Root,
            prior?.Desktop??true,prior?.Menu??true,prior?.PathAdded??false,
            IncludeNetwork:false);
    }

    static bool Consent(Package package, Options options, string preview)
    {
        if (!Environment.UserInteractive) return false;
        using var form=new Form { Text="SharedSetup · "+package.App.Name,Width=820,Height=620,
            StartPosition=FormStartPosition.CenterScreen,MinimizeBox=false };
        var heading=new Label {Dock=DockStyle.Top,Height=84,Padding=new Padding(10),
            Text=$"Local MCP request: {options.Action} {package.App.Name} {package.App.Version} (r{package.App.BuildRevision})\r\n{options.Target}\r\nDesktop: {options.Desktop}   Start menu: {options.Menu}   PATH: {options.Path}   Add network agent: No"};
        var body=new TextBox { Dock=DockStyle.Fill, ReadOnly=true, Multiline=true, ScrollBars=ScrollBars.Vertical,
            Text=preview.ReplaceLineEndings()+"\r\n\r\n"+string.Join("\r\n\r\n",package.App.Licenses.Select(n=>n+"\r\n"+package.License(n).ReplaceLineEndings())) };
        var buttons=new FlowLayoutPanel { Dock=DockStyle.Bottom, Height=56, Padding=new Padding(6), FlowDirection=FlowDirection.RightToLeft };
        var cancel=new Button { Text="Cancel",AutoSize=true,DialogResult=DialogResult.Cancel };
        var ok=new Button { Text="Accept licenses and "+options.Action,AutoSize=true,DialogResult=DialogResult.OK };
        buttons.Controls.AddRange([cancel,ok]);
        form.Controls.AddRange([body,heading,buttons]);
        form.CancelButton=cancel;
        form.Shown+=(_,_)=>cancel.Focus();
        return form.ShowDialog()==DialogResult.OK;
    }

    internal static object Reply(JsonElement request,Package pkg,Engine engine,Func<Package,Options,string,bool> consent)
    {
        var method=request.GetProperty("method").GetString();
        if(method=="initialize"){
            var v=request.GetProperty("params").GetProperty("protocolVersion").GetString();
            return new {protocolVersion=v is "2024-11-05" or "2025-03-26" or "2025-06-18" or "2025-11-25" ? v : "2025-06-18",
                capabilities=new {tools=new{}},serverInfo=new{name="sharedsetup-installer",version="4.6.0"}};
        }
        if(method=="ping")return new{};
        var inputSchema=new {type="object",properties=new{},additionalProperties=false};
        if(method=="tools/list")return new {tools=new[]{
            new {name="setup_plan",description="Identify this package and plan the local install or update without applying it.",inputSchema},
            new {name="setup_install",description="Install this app in its default Windows folder after local review and consent.",inputSchema},
            new {name="setup_update",description="Update this app at its registered location after local review and consent.",inputSchema}}};
        if(method!="tools/call")throw new NotSupportedException();
        var p=request.GetProperty("params");
        var name=p.GetProperty("name").GetString();
        Safe.Check(name is "setup_plan" or "setup_install" or "setup_update");
        if(p.TryGetProperty("arguments",out var args))Safe.Check(args.ValueKind==JsonValueKind.Object&&!args.EnumerateObject().Any());
        object Result(string text,bool isError=false)=>new {isError,content=new[]{new {type="text",text}}};
        try{
            var opt=Choose(pkg,engine);
            // A retry must never reinstall an identical payload or silently initiate repair.
            // Revalidate the files with the normal read-only plan, including the transaction lock.
            if(opt.Action=="update" && engine.SameBuild){
                var check=engine.Run(opt with {Action="repair"},false);
                Safe.Check(engine.SameBuild && opt==Choose(pkg,engine),"Local state changed. Request a new plan.");
                return Result($"{pkg.App.Name} · {pkg.App.Version} · build {pkg.App.BuildRevision} already registered at {opt.Target}. "+
                    "No upgrade needed. No files changed. Repair preview only:\n"+check);
            }
            Safe.Check(name=="setup_plan"||name=="setup_"+opt.Action,"Action does not match local registration. Run setup_plan.");
            var summary=engine.Run(opt,false);
            if(name=="setup_plan")return Result($"{pkg.App.Name} · {opt.Action} · {opt.Target}\n"+summary);
            if(!consent(pkg,opt,summary))return Result("Cancelled. No changes applied.",true);
            Safe.Check(opt==Choose(pkg,engine)&&engine.Run(opt,false)==summary,"Local state changed. Request a new plan.");
            return Result(engine.Run(opt,true));
        }catch(Exception e){return Result(e.Message,true);}
    }

    public static int Run(Package package,Engine engine)
    {
        using var input=new StreamReader(Console.OpenStandardInput(),new UTF8Encoding(false));
        using var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true};
        while(input.ReadLine() is string line){
            if(line.Length>65536)return 1;
            object? id=null;
            try{
                using var doc=JsonDocument.Parse(line);
                var msg=doc.RootElement;
                if(!msg.TryGetProperty("id",out var key))continue;
                Safe.Check(key.ValueKind is JsonValueKind.Number or JsonValueKind.String);
                id=key.Clone();
                var result=Reply(msg,package,engine,Consent);
                output.WriteLine(JsonSerializer.Serialize(new{jsonrpc="2.0",id,result}));
            } catch(Exception e){
                output.WriteLine(JsonSerializer.Serialize(new{jsonrpc="2.0",id,error=new{code=e is NotSupportedException?-32601:-32602,message="Invalid method or parameters"}}));
            }
        }
        return 0;
    }
}

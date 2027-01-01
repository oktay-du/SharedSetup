using System.Diagnostics;
using System.Text;
using System.Text.Json;
namespace SharedSetup;
partial record FleetHost
{
    // Fixed operations only. The operator cannot supply a command, URL, path or installer argument.
    internal async Task<Snapshot?> Inventory(){
        var answer=await SharedQuery("--network-inventory");
        if(string.IsNullOrEmpty(answer))return null;
        var snap=JsonSerializer.Deserialize<Snapshot>(answer);
        if(snap==null || snap.Time<Network.Now-23 || snap.Time>Network.Now+30 ||
            snap.Products.Length>6 || snap.Inventory.Length>4000)return null;
        return snap with {Device=Alias,Jobs=[]};
    }
    internal async Task<string> Queue(string id,string verb){
        Safe.Check(Network.Ids.Contains(id) && Network.Actions.Contains(verb));
        var answer=await SharedQuery("--network-request "+id+" "+verb);
        Safe.Check(Guid.TryParseExact(answer,"N",out _),"Network · "+Alias+" · Freigabe und Verbindung prüfen");
        return Alias+" · "+answer[..8];
    }
    async Task<string> SharedQuery(string request){
        Safe.Check(Kind=="Windows");
        var pi=Connection(true);
        pi.ArgumentList.Add("\"%LOCALAPPDATA%\\SharedSetup\\Network\\SharedSetup.exe\" "+request);
        using var p=Process.Start(pi)!;
        p.StandardInput.Close();
        using var timeout=new CancellationTokenSource(13500);
        try{
            var log=p.StandardError.BaseStream.CopyToAsync(Stream.Null,timeout.Token);
            var buffer=new byte[1500001];
            int total=0;
            while(total<buffer.Length){
                int n=await p.StandardOutput.BaseStream.ReadAsync(buffer.AsMemory(total),timeout.Token);
                if(n==0)break;
                total+=n;
            }
            Safe.Check(total<buffer.Length);
            await p.WaitForExitAsync(timeout.Token);
            await log;
            return p.ExitCode==0?Encoding.UTF8.GetString(buffer,0,total).Trim():"";
        }finally{if(!p.HasExited)p.Kill(true);}
    }
}
static partial class Network
{
    internal static int FleetRequest(string[] args){
        using var output=Console.OpenStandardOutput();
        var pair=Config();
        var node=Live(pair.Local);
        Safe.Check(node!=null,"Local agent offline");
        if(args is ["--network-inventory"]){
            JsonSerializer.Serialize(output,node! with{Jobs=[]});
        }else if(args is ["--network-request",var app,var verb]){
            Safe.Check(Ids.Contains(app) && Actions.Contains(verb));
            var answer=Enqueue(pair.Local,app,verb).Split(' ').Last();
            output.Write(Encoding.ASCII.GetBytes(answer));
        }else throw new InvalidDataException();
        return 0;
    }
}

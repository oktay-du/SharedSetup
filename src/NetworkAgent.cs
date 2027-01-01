using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace SharedSetup;
static partial class Network
{
    // One authenticated OpenSSH connection. Only inventory and bounded request records travel.
    const string Exchange="""
        $ErrorActionPreference='Stop'
        $dir=Join-Path $env:LOCALAPPDATA 'SharedSetup\Network'
        $to=Join-Path $dir 'ASUS.json'
        $from=Join-Path $dir 'MSI.json'
        $tmp=Join-Path $dir ("relay-"+[guid]::NewGuid().ToString('N'))
        try{
         while($null -ne ($line=[Console]::ReadLine())){
            if($line.Length -gt 1500000){exit 4}
            $raw=[Convert]::FromBase64String($line)
            [IO.File]::WriteAllBytes($tmp,$raw)
            if([io.file]::Exists($from)){[IO.File]::Replace($tmp,$from,($tmp+".old"));[IO.File]::Delete($tmp+".old")}else{[IO.File]::Move($tmp,$from)}
            if([io.file]::Exists($to)){[Console]::WriteLine([Convert]::ToBase64String([IO.File]::ReadAllBytes($to)))}else{[Console]::WriteLine('-')}
            [Console]::Out.Flush()
         }
        }finally{if([IO.File]::Exists($tmp)){[IO.File]::Delete($tmp)}}
        """;
    static async Task Bridge(Pair cfg,CancellationToken cancel){
        Safe.Check(System.Text.RegularExpressions.Regex.IsMatch(cfg.Destination,@"\A[a-zA-Z0-9_][a-zA-Z0-9._-]*@[a-zA-Z0-9][a-zA-Z0-9.-]*\z"));
        while(!cancel.IsCancellationRequested){
            using var ssh=new Process();
            ssh.StartInfo=new(Path.Combine(Environment.SystemDirectory,"OpenSSH","ssh.exe")){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=Encoding.ASCII};
            foreach(var a in new[]{"-T","-o","StrictHostKeyChecking=yes","-o","BatchMode=yes","-o","ConnectTimeout=5","-o","ClearAllForwardings=yes","-o","ForwardAgent=no","-o","ServerAliveInterval=8","-o","ServerAliveCountMax=2",cfg.Destination,
            "pwsh.exe -NoProfile -NonInteractive -EncodedCommand "+Convert.ToBase64String(Encoding.Unicode.GetBytes(Exchange))})
                ssh.StartInfo.ArgumentList.Add(a);
            try{
                ssh.Start();
                ssh.StandardInput.NewLine="\n";
                _=ssh.StandardError.BaseStream.CopyToAsync(Stream.Null);
                while(!cancel.IsCancellationRequested){
                    var data=File.ReadAllBytes(FileAt("MSI.json"));
                    await ssh.StandardInput.WriteLineAsync(Convert.ToBase64String(data));
                    await ssh.StandardInput.FlushAsync();
                    string line=await ssh.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10),cancel)??throw new IOException();
                    if(line!="-"){
                        Safe.Check(line.Length<=1500000);
                        var msg=JsonSerializer.Deserialize<Snapshot>(Convert.FromBase64String(line))!;
                        Safe.Check(msg.Device=="ASUS");
                        Save("ASUS.json",msg);
                        if(File.Exists(FileAt("link.log")))File.Delete(FileAt("link.log"));
                    }
                    await Task.Delay(2500,cancel);
                }
            }catch(Exception e){if(!cancel.IsCancellationRequested)File.WriteAllText(FileAt("link.log"),e.GetType().Name);}
            finally{try{if(!ssh.HasExited)ssh.Kill();}catch(InvalidOperationException){}}
            await Task.Delay(4500,cancel);
        }
    }
    static Product[] Products(){
        var prods=new List<Product>();
        foreach(var id in Ids){
            try{prods.Add(Describe(id));}
            catch(Exception e){File.WriteAllText(FileAt(id+".log"),e.Message);}
        }
        return prods.ToArray();
    }
    internal static int Agent(){
        var pair=Config();
        using var guard=new Mutex(true,@"Local\SharedSetup-Net-Agent",out bool unique);
        if(!unique)return 0;
        var finished=Read<Receipt[]>("results.json")?.ToList()??[];
        for(int i=0;i<finished.Count;i++)if(finished[i].Status=="Running")finished[i]=finished[i] with {Status="Interrupted"};
        var initial=Read<Software[]>("inventory.json")??[];
        long lastScan=0,lastAttempt=Now;
        Task<string>? runner=null;
        Request? active=null;
        bool refresh=false;
        using var stop=new CancellationTokenSource();
        Task? link=null;
        while(!File.Exists(FileAt("stop.flag"))){
            try{
                var peer=Live(pair.Peer);
                var pending=Pending();
                foreach(var f in Directory.EnumerateFiles(Dir,"*.job")){
                    var q=Read<Request>(Path.GetFileName(f));
                    if(q!=null && (q.Expires<Now-30 || finished.Any(r=>r.Key==q.Key)||peer?.Results.Any(r=>r.Key==q.Key)==true))
                        File.Delete(f);
                }
                if(runner!=null && runner.IsCompleted){
                    string status;
                    try{status=runner.GetAwaiter().GetResult();}
                    catch(Exception ex){status="Error · "+ex.GetType().Name;File.WriteAllText(FileAt("job-error.log"),ex.Message);}
                    if(active!=null){
                        int slot=finished.FindIndex(r=>r.Key==active.Key);
                        Safe.Check(slot>=0,"Missing active receipt");
                        finished[slot]=finished[slot] with {Status=status,Time=Now};
                        Save("results.json",finished);
                    }else if(!status.StartsWith("OK",StringComparison.Ordinal)){
                        File.WriteAllText(FileAt("inventory-error.log"),status);
                    }
                    runner=null;active=null;
                }
                if(runner==null){
                    active=pending.Concat(peer?.Jobs??[]).Where(j=>j.Target==pair.Local && Ids.Contains(j.App) &&
                        Actions.Contains(j.Verb) && j.Expires>=Now && j.Expires<=Now+1230 && !finished.Any(r=>r.Key==j.Key))
                        .OrderBy(j=>j.Verb=="start" && j.Expires>Now+150?1:0).ThenBy(j=>j.Expires).FirstOrDefault();
                    if(active!=null){
                        finished.Insert(0,new(active.Key,active.App,active.Verb,"Running",Now));
                        finished=finished.Take(128).ToList();
                        Save("results.json",finished);
                        var current=active;
                        runner=Task.Run(()=>Execute(current));
                    }else if(Now-lastAttempt>=180){
                        lastAttempt=Now;
                        var scan=new Request(Guid.NewGuid(),pair.Local,"suite","scan",Now+120);
                        refresh=true;
                        runner=Task.Run(()=>Execute(scan));
                    }
                }
                long modified=new DateTimeOffset(File.GetLastWriteTimeUtc(FileAt("inventory.json"))).ToUnixTimeSeconds();
                if(modified!=lastScan){
                    initial=Read<Software[]>("inventory.json")??[];
                    lastScan=modified;
                }
                Save(pair.Local+".json",new Snapshot(pair.Local,FleetDesk.Miner(),Now,Products(),initial,lastScan,
                    active==null?(refresh&&runner!=null?"Inventory":""):active.App+" · "+active.Verb,finished.Take(48).ToArray(),pending.Where(q=>q.Target==pair.Peer).ToArray(),HomeInstall.Ready(),HomeInstall.Allowed()));
                if(pair.Local=="MSI" && (link==null||link.IsCompleted))link=Task.Run(()=>Bridge(pair,stop.Token));
            }catch(Exception ex){File.WriteAllText(FileAt("agent.log"),ex.Message);}
            Thread.Sleep(1800);
        }
        stop.Cancel();
        runner?.Wait(95000);
        try{link?.Wait(4000);}catch(AggregateException){}
        return 0;
    }
}

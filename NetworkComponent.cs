using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;

namespace SharedSetup;

// Installed for the Windows user. No application owns the pairing, keys or task history.
sealed class NetworkComponent:IDisposable
{
    const string Name="SharedSetup Network";
    const string Binary="SharedSetup.exe";
    const string Marker="component.json";
    const string Version="4.5.1";
    static string? lab;
    static string Home=>lab==null?Network.Dir:Path.Combine(lab,"Network");
    static string At(string name)=>Path.Combine(Home,name);
    static string Menu(string folder)=>Path.Combine(lab??Environment.GetFolderPath(Environment.SpecialFolder.Programs),folder);
    static string Startup=>Path.Combine(lab==null?Environment.GetFolderPath(Environment.SpecialFolder.Startup):Path.Combine(lab,"Startup"),Name+".lnk");
    static string Shortcut=>Menu(Name+".lnk");
    static string Help=>Menu(@"SharedSetup\Alle Befehle.lnk");
    static string Hub=>Menu(@"SharedSetup\PCs und Aufgaben.lnk");
    static readonly Dictionary<string,string> Assets=new(){
        ["NetworkInventory.ps1"]="Inventory", ["ArtCraft.json"]="ArtCraft",["SharedApps.py"]="Bridge",
        ["Network-Commands.html"]="Help"};
    internal static bool Exists=>File.Exists(At(Binary))||File.Exists(At("pair.json"))||File.Exists(At(Marker));
    internal static bool Applies(string id,string action)=>Network.Ids.Contains(id) && action is "install" or "update" or "repair" or "adopt";
    record Component(string Version,string Engine,Dictionary<string,string> Files);
    static Component? Registered()=>File.Exists(At(Marker))?JsonSerializer.Deserialize<Component>(File.ReadAllBytes(At(Marker))):null;
    static bool Newer(){
        var v=Registered()?.Version;
        if(v==null && File.Exists(At(Binary)))v=FileVersionInfo.GetVersionInfo(At(Binary)).FileVersion;
        return System.Version.TryParse(v,out var other)&&other>new System.Version(4,5,1,0);
    }
    static string Status(Package pkg){
        if(!Exists)return "Install / Installieren";
        if(Newer())return "Newer version retained / Neuere Version bleibt";
        return Registered()?.Engine==pkg.Info.Engine?"Check / Prüfen":"Update / Aktualisieren";
    }
    internal static string Preview(Package pkg,bool selected){
        var info=selected?Status(pkg)+" · "+Version:Exists?"Skip / Vorhandenes Heimnetz bleibt aktiv":"Skip / Keine Heimnetzfunktionen";
        return Name+" · "+info+(selected && !File.Exists(At("pair.json"))?" · Pairing needed / Kopplung erforderlich":"");
    }
    internal static void PairingHelp(){

        using var form=new Form{Text=Name,StartPosition=FormStartPosition.CenterScreen,Width=630,Height=365};
        var msg=new Label{Dock=DockStyle.Fill,Padding=new Padding(23),Font=new Font("Segoe UI",11),
            Text="SharedSetup Network · Kopplung ausstehend\n\nDie Zentrale ist lokal eingerichtet. Für den Heimnetzverbund müssen beide PCs bestätigt sein. Verwende die bestehende Kopplungssicherung dieses PCs oder richte das Gegenstück mit einem bereits geprüften SSH-Zugang ein.\n\nSharedSetup Network is installed. Restore this PC’s own pairing or configure a verified SSH peer. No data is transferred before pairing."};
        var open=new Button{Dock=DockStyle.Bottom,Height=47,Text="Kopplungsordner öffnen · Open pairing folder"};
        open.Click+=(_,_)=>{using var p=Process.Start(new ProcessStartInfo(Home){UseShellExecute=true});};
        var join=new Button{Dock=DockStyle.Bottom,Height=46,Text="Windows-PC für Mining Fleet · Register as a Windows node"};
        join.Click+=(_,_)=>{
            try{
                if(MessageBox.Show(form,"Für das vorhandene Windows-Konto den Netzwerkagenten starten? Nur über bereits autorisierte SSH-Anmeldungen. Neue Installationen erfordern eine lokale Freigabe.\n\nStart the Windows fleet agent for this account?",
                    Name,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                Safe.Check(!File.Exists(At("pair.json")));
                using(var file=new FileStream(At("pair.json"),FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    JsonSerializer.Serialize(file,new Pair("Node",Environment.MachineName,"Fleet",""));
                using var start=Process.Start(new ProcessStartInfo(At(Binary),"--network-agent"){UseShellExecute=false});
                using var dashboard=Process.Start(new ProcessStartInfo(At(Binary),"--network"){UseShellExecute=false});
                form.Close();
            }catch(Exception err){MessageBox.Show(form,err.Message);}
        };
        form.Controls.Add(msg);form.Controls.Add(join);form.Controls.Add(open);
        form.ShowDialog();
    }
    readonly List<(string Live,string? Old,string? Next)> edits=[];
    readonly string stage;
    readonly FileStream guard;
    bool complete,paused,relaunch;
    NetworkComponent(Package? pkg,string root){
        string home=Safe.Root(Home);
        Safe.Check(!home.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase) &&
            !root.StartsWith(home+"\\",StringComparison.OrdinalIgnoreCase)&&!Safe.Eq.Equals(root,home),"Network location is reserved");
        Directory.CreateDirectory(home);
        Safe.Root(home);
        guard=File.Open(Safe.Child(home,"install.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        stage=Path.Combine(home,"setup-"+Guid.NewGuid().ToString("N"));
        try{
            if(Newer())return;
            Directory.CreateDirectory(stage);
            Stage(pkg);
        }catch{Dispose();throw;}
    }
    internal static NetworkComponent Prepare(Package pkg,string root)=>new(pkg,root);
    internal static void EnsureLocal(){
        Safe.Check(!Package.Packed());
        using var shared=new NetworkComponent(null,Path.Combine(Path.GetTempPath(),"SharedSetup-standalone"));
        shared.Commit();
    }
    static bool AgentActive(){
        using var mutex=new Mutex(false,@"Local\SharedSetup-Net-Agent",out bool unique);
        if(lab!=null)return false;
        if(!unique)return true;
        if(Environment.UserInteractive && Process.GetCurrentProcess().SessionId!=0)return false;
        // An SSH setup can run in session zero while the agent is on the desktop.
        foreach(var p in Process.GetProcessesByName("SharedSetup")){
            using(p){
                try{if(p.SessionId!=0 && Safe.Eq.Equals(p.MainModule?.FileName,At(Binary)))return true;}
                catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
            }
        }
        return false;
    }
    void Stage(Package? pkg){
        var receipt=Registered();
        bool existing=Exists;
        bool paired=File.Exists(At("pair.json"));
        if(paired){
            Safe.Plain(At("pair.json"));
            if(lab==null)Network.Config();
        }
        var hashes=new Dictionary<string,string>();
        string Add(string name,Action<string> write,bool known=true){
            string dest=Safe.Child(Home,name);
            var prior=Safe.Current(dest);
            string tmp=Path.Combine(stage,"build-"+edits.Count);
            write(tmp);
            string hash=Safe.Hash(tmp);
            if(known)hashes.Add(name,hash);
            if(prior!=hash){
                edits.Add((dest,prior,hash));
                File.Move(tmp,Path.Combine(stage,(edits.Count-1)+".new"));
            }else File.Delete(tmp);
            return hash;
        }
        string engine=Add(Binary,path=>{
            if(pkg!=null)pkg.WriteEngine(path);
            else File.Copy(Package.Self,path,false);
        });
        Safe.Check(engine==(pkg?.Info.Engine??Safe.Hash(Package.Self)),"Standalone engine mismatch");
        foreach(var (file,resource) in Assets){
            Add(file,path=>{
                using var input=typeof(NetworkComponent).Assembly.GetManifestResourceStream("SharedNetwork."+resource)??throw new InvalidDataException(resource);
                using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write);
                input.CopyTo(output);
            });
        }
        Add("control.sha256",path=>File.WriteAllText(path,engine,Encoding.ASCII));
        if(!File.Exists(At("Commands.html")))Add("Commands.html",path=>{
            using var input=typeof(NetworkComponent).Assembly.GetManifestResourceStream("SharedNetwork.Help")!;
            using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write);
            input.CopyTo(output);
        },false);
        if(!File.Exists(At("Apps.cmd")))Add("Apps.cmd",path=>File.WriteAllText(path,
            "@echo off\r\npython.exe -I -B -X utf8 \"%~dp0SharedApps.py\" %*\r\n",Encoding.ASCII),false);
        if(!existing || lab==null && receipt==null && !paired && !File.Exists(Shortcut) && !File.Exists(Startup) && !File.Exists(Hub) && !File.Exists(Help)){
            void CreateLink(string link,string target,string options){
                Safe.Root(Path.GetDirectoryName(link)!);
                Safe.Check(!File.Exists(link),"Existing shortcut: "+link);
                string temp=Path.Combine(stage,edits.Count+".new.lnk");
                Links.Write(temp,target,options);
                edits.Add((link,null,Safe.Hash(temp)));
                File.Move(temp,Path.ChangeExtension(temp,null));
            }
            CreateLink(Shortcut,At(Binary),"--network");
            CreateLink(Startup,At(Binary),"--network-agent");
            CreateLink(Hub,At(Binary),"--network");
            CreateLink(Help,At("Commands.html"),"");
        }
        Add(Marker,path=>Safe.Save(path,new Component(Version,engine,hashes)),false);
        if(edits.Count==0)return;
        foreach(var location in new[]{"pair.json","return-host.txt","return-peer.txt","results.json","control.sha256","Apps.cmd","stop.flag"})
            Safe.Plain(At(location));
        bool previouslyStopped=File.Exists(At("stop.flag"));
        relaunch=paired && !previouslyStopped && AgentActive();
        if(relaunch){
            using(File.Open(At("stop.flag"),FileMode.CreateNew,FileAccess.Write)){}
            paused=true;
            var timer=Stopwatch.StartNew();
            while(AgentActive()&&timer.ElapsedMilliseconds<105000)Thread.Sleep(250);
            Safe.Check(!AgentActive(),"Agent busy");
        }
        for(int i=0;i<edits.Count;i++){
            var item=edits[i];
            Safe.Check(Safe.Current(item.Live)==item.Old,"Component changed");
            var tmp=Path.Combine(stage,i+".new");
            if(item.Old!=null){
                var backup=Path.Combine(stage,i+".old");
                if(item.Live==At(Binary)){
                    // Open windows and existing stdio clients may still map the previous image.
                    File.Move(item.Live,backup);
                    try{File.Move(tmp,item.Live);}catch{File.Move(backup,item.Live);throw;}
                }else File.Replace(tmp,item.Live,backup);
            }
            else{
                Directory.CreateDirectory(Path.GetDirectoryName(item.Live)!);
                File.Move(tmp,item.Live);
            }
            applied++;
            Safe.Check(Safe.Hash(item.Live)==item.Next,"Network copy mismatch");
        }
        if(relaunch)Resume();
    }
    int applied;
    void Resume(){
        if(paused){File.Delete(At("stop.flag"));paused=false;}
        var desktop=Environment.UserInteractive && Process.GetCurrentProcess().SessionId!=0;
        if(desktop){
            using var agent=Process.Start(new ProcessStartInfo(At(Binary),"--network-agent"){WorkingDirectory=Home,UseShellExecute=false,CreateNoWindow=true});
        }else{
            // The desktop process must belong to the already signed-in user, never to the SSH service.
            StartInteractive();
        }
        for(int i=0;i<65 && !AgentActive();i++)Thread.Sleep(300);
        Safe.Check(AgentActive(),"Network agent could not restart");
    }
    static void StartInteractive(){
        var serviceType=Type.GetTypeFromProgID("Schedule.Service",true)!;
        dynamic svc=Activator.CreateInstance(serviceType)!;
        svc.Connect();
        dynamic spec=svc.NewTask(0);
        string user=System.Security.Principal.WindowsIdentity.GetCurrent().Name;
        spec.Principal.UserId=user;
        spec.Principal.LogonType=3;
        spec.Settings.DisallowStartIfOnBatteries=false;
        spec.Settings.StopIfGoingOnBatteries=false;
        spec.Settings.ExecutionTimeLimit="PT0S";
        dynamic action=spec.Actions.Create(0);
        action.Path=At(Binary);action.Arguments="--network-agent";action.WorkingDirectory=Home;
        dynamic folder=svc.GetFolder("\\");
        string label="SharedSetup-Resume-"+Guid.NewGuid().ToString("N");
        dynamic task=folder.RegisterTaskDefinition(label,spec,2,user,null,3);
        try{
            task.Run(null);
            for(int i=0;i<48 && !AgentActive();i++)Thread.Sleep(300);
        }finally{folder.DeleteTask(label,0);}
    }
    internal static void VerifyIsolated(Package pkg){
        if(!Network.Ids.Contains(pkg.App.Id))return;
        lab=Directory.CreateTempSubdirectory("SharedSetup-Check-").FullName;
        try{
            var dest=Path.Combine(lab,"App");
            Safe.Check(Preview(pkg,false).Contains("Skip")&&!Directory.Exists(Home));
            using(var fresh=Prepare(pkg,dest)){
                Safe.Check(File.Exists(Startup)&&File.Exists(Shortcut)&&File.Exists(Help)&&File.Exists(Hub));
                Safe.Check(Safe.Hash(At(Binary))==pkg.Info.Engine&&!File.Exists(At("pair.json")));
                fresh.Commit();
            }
            File.WriteAllText(At("pair.json"),"{}");
            File.WriteAllText(At("settings.json"),"settings");
            File.WriteAllText(At("return-host.txt"),"peer");
            File.Delete(Startup);
            File.WriteAllText(At(Binary),"prior");
            using(var undo=Prepare(pkg,dest)){Safe.Check(Safe.Hash(At(Binary))==pkg.Info.Engine);}
            Safe.Check(File.ReadAllText(At(Binary))=="prior");
            using(var upgrade=Prepare(pkg,dest))upgrade.Commit();
            var stamp=File.GetLastWriteTimeUtc(At(Binary));
            using(var again=Prepare(pkg,dest)){Safe.Check(again.applied==0);again.Commit();}
            Safe.Check(File.ReadAllText(At("settings.json"))=="settings" && File.ReadAllText(At("return-host.txt"))=="peer"
                && File.ReadAllText(At("pair.json"))=="{}" && !File.Exists(Startup) && File.GetLastWriteTimeUtc(At(Binary))==stamp);
        }finally{
            var folder=lab;
            lab=null;
            Directory.Delete(folder,true);
        }
    }
    internal void Commit()=>complete=true;
    public void Dispose(){
        try{
            if(!complete){
                for(int i=applied-1;i>=0;i--){
                    var entry=edits[i];
                    Safe.Check(Safe.Current(entry.Live)==entry.Next,"Component changed, keep backup "+stage);
                    if(entry.Old==null)File.Delete(entry.Live);
                    else if(entry.Live==At(Binary)){
                        File.Move(entry.Live,Path.Combine(stage,i+".new"));
                        File.Move(Path.Combine(stage,i+".old"),entry.Live);
                    }else File.Replace(Path.Combine(stage,i+".old"),entry.Live,null);
                }
                if(paused && relaunch)Resume();
            }
            if(Directory.Exists(stage)){
                foreach(var f in Directory.GetFiles(stage)){
                    Safe.Plain(f);
                    try{File.Delete(f);}catch(IOException){}catch(UnauthorizedAccessException){}
                }
                if(!Directory.EnumerateFileSystemEntries(stage).Any())Directory.Delete(stage,false);
            }
        }finally{guard.Dispose();}
    }
}

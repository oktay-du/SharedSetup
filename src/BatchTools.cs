using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace SharedSetup;

internal static class BatchTools
{
    internal record Tool(string Key,string Name,string Version,string Entry,string Command,bool Installer=false){
        public string PackageName=>Key+(Installer?".exe":".zip");
        public string Folder=>Path.Combine(Root,Key+"-"+Version);
        public string Binary=>Path.Combine(Installer?Path.Combine(Local,"Programs"):Folder,Entry);
        public string Shortcut=>Path.Combine(Bin,Path.GetFileNameWithoutExtension(Command)+".cmd");
    }
    static string Local=>Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    internal static string Root=>Safe.Root(Path.Combine(Local,"SharedSetup","Tools"));
    internal static string Bin=>Safe.Root(Path.Combine(Root,"bin"));
    static string Python=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Python314","python.exe");
    static string Scripts=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Python\Python314\Scripts");
    internal static readonly Tool[] Catalog=[
        new("docker","Docker CLI","29.9.2","docker.exe","docker.exe"),
        new("omp","OMP","19.8.2","omp.exe","omp.exe"),
        new("kiwixserve","Kiwix Serve","4.0.0","kiwix-serve.exe","kiwix-serve.cmd"),
        new("kiwix","Kiwix Desktop","portable","kiwix-desktop.exe","kiwix-desktop.cmd"),
        new("tensorfold","TensorFold","1.5.0","tensorfold-native.exe","tensorfold.cmd"),
        new("splice","NeuralSplice + LayerSplice","1.0.0","splice-core.exe","splice.exe"),
        new("llama","llama.cpp CUDA + Vulkan","b13710","llama-server.exe","llama-server.exe"),
        new("lu","Locally Uncensored","3.1.8","locally-uncensored.exe","locally-uncensored.cmd"),
        new("unsloth","Unsloth Studio Desktop","0.1.943-beta","unsloth-studio.exe","unsloth-studio.cmd"),
        new("studio","OMP Studio","0.2.20",@"OMP Studio\OMP Studio.exe","omp-studio.cmd",true),
        new("comfy","Comfy Desktop","1.4.0",@"Comfy Desktop\Comfy Desktop.exe","comfyui-desktop.cmd",true)
    ];
    internal static string? ScriptFor(string command)=>Catalog.FirstOrDefault(x=>Safe.Eq.Equals(x.Command,command))?.Shortcut;
    internal static IEnumerable<string> Locations(string command){
        var tool=Catalog.FirstOrDefault(x=>Safe.Eq.Equals(x.Command,command));
        if(tool!=null&&!tool.Installer)yield return tool.Key=="splice"?Path.Combine(Scripts,"splice.exe"):tool.Binary;
    }
    internal static bool LlamaComplete(string dir)=>new[]{"llama-server.exe","llama-server-impl.dll","llama-common.dll","llama.dll","ggml-base.dll","ggml.dll","ggml-cuda.dll","ggml-vulkan.dll","cublas64_13.dll","cublasLt64_13.dll","cudart64_13.dll","mtmd.dll","libomp.dll"}.All(n=>File.Exists(Path.Combine(dir,n)));
    internal static bool Ready(Tool tool)=>File.Exists(tool.Binary)&&
        (tool.Key!="llama"||LlamaComplete(tool.Folder))&&
        (tool.Key!="splice"||File.Exists(Path.Combine(Scripts,"splice.exe")));
    internal static string Status(Tool tool,string source){
        if(tool.Key=="llama"&&Directory.Exists(tool.Folder)&&!Ready(tool))
            return File.Exists(Path.Combine(source,tool.PackageName))?"Ready":"Missing";
        if(tool.Installer&&Ready(tool)&&!File.Exists(tool.Shortcut)&&BuildInventory.Directories(BuildInventory.Current()).Any(d=>File.Exists(Path.Combine(d,tool.Command))))return "Local";
        if(Ready(tool))return File.Exists(tool.Shortcut)&&PathBudget.Contains(BuildInventory.Current(),Bin)?"OK":"PATH";
        if(BuildInventory.Candidates(tool.Command).Any()||BuildInventory.Locations(tool.Command).Any(File.Exists))return "Local";
        return File.Exists(Path.Combine(source,tool.PackageName))?"Ready":"Missing";
    }
    internal static void Unpack(Stream stream,string root){
        using var archive=new ZipArchive(stream,ZipArchiveMode.Read,true);
        Safe.Check(archive.Entries.Count is >0 and <=4096,"Archive count");
        long budget=1500L*1024*1024;
        foreach(var entry in archive.Entries){
            var name=entry.FullName;
            Safe.Relative(name);
            Safe.Check(entry.Length>=0&&entry.Length<=budget,"Archive size");
            budget-=entry.Length;
            string dest=Safe.Child(root,name);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            using var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write);
            using var input=entry.Open();
            byte[] chunk=new byte[65536];
            long remaining=entry.Length;
            while(remaining>0){
                int n=input.Read(chunk,0,(int)Math.Min(chunk.Length,remaining));
                Safe.Check(n>0,"Archive truncated");output.Write(chunk,0,n);remaining-=n;
            }
            Safe.Check(input.ReadByte()==-1,"Archive overflow");
        }
    }
    static void Run(string file,params string[] args){
        var psi=new ProcessStartInfo(file){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Environment.SystemDirectory};
        foreach(var arg in args)psi.ArgumentList.Add(arg);
        using var proc=Process.Start(psi)??throw new IOException("Start");
        if(!proc.WaitForExit(600000))throw new TimeoutException("Installer still active. Check before retry.");
        Safe.Check(proc.ExitCode==0,"Exit "+proc.ExitCode);
    }
    static void CudaLibraries(string stage){
        // Reuse only the exact, known CUDA libraries. No global DLL directory is added.
        var candidates=new List<string>{
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"NVIDIA GPU Computing Toolkit\CUDA\v13.5\bin\x64"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"Python314\Lib\site-packages\nvidia\cu13\bin\x86_64")
        };
        var runtime=Path.Combine(Local,"Python-Zentral");
        if(Directory.Exists(runtime))foreach(var dir in Directory.GetDirectories(runtime,"KI314-*"))
            candidates.Add(Path.Combine(dir,@"Lib\site-packages\nvidia\cu13\bin\x86_64"));
        foreach(var (file,sha) in new[]{
            ("cublas64_13.dll","DB5A1D5A0ED0EF126E005FC7449D3584353AAEB8739A18D716FE74BE1254A3DA"),
            ("cublasLt64_13.dll","CA478E1EA932F883EF4FC284F8F33D910079DF4E77F9A2EC38D9B4387795F96F")
        }){
            string to=Safe.Child(stage,file);
            var from=candidates.Where(d=>PathMaintenance.Inspect(d)==true)
                .Select(d=>Path.Combine(d,file)).FirstOrDefault(f=>File.Exists(f)&&Safe.Current(f)==sha);
            if(from==null)throw new IOException("CUDA 13.5 · "+file);
            File.Copy(from,to);
            Safe.Check(Safe.Hash(to)==sha,"CUDA copy verification");
        }
    }
    static void RepairLlama(Tool t,Stream stream){
        // Only add missing files. Never overwrite local binaries or model data.
        var marker=Safe.Child(t.Folder,".source-sha256");
        var prior=File.ReadAllText(marker);
        var digest=ToolDigests.Get(t.Key);
        Safe.Check(prior==digest||prior=="449a5932910df78736eac614b2cae71736be564f011b6a90bde406eb7818a9d7","Folder conflict");
        stream.Position=0;
        using var archive=new ZipArchive(stream,ZipArchiveMode.Read,true);
        foreach(var entry in archive.Entries){
            var dest=Safe.Child(t.Folder,entry.FullName);
            using var input=entry.Open();
            if(File.Exists(dest)){
                Safe.Check(Safe.Hash(input)==Safe.Hash(dest),"Changed file � "+entry.FullName);
                continue;
            }
            var temp=Safe.Child(t.Folder,Guid.NewGuid().ToString("N")+".part");
            try{
                using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write))input.CopyTo(output);
                File.Move(temp,dest);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        Safe.Check(LlamaComplete(t.Folder),"Incomplete llama.cpp runtime");
        Run(t.Binary,"--version");
        if(prior!=digest)File.WriteAllText(marker,digest);
    }
    static void PythonTools(Tool t){
        Run(Python,"-I","-B","-c","import sys;sys.exit(0 if sys.version_info[:3]==(3,14,11) else 1)");
        Run(Python,"-B","-c","import sys,importlib.metadata as m;sys.exit(1 if any(d.name.lower() in ('layersplice','neuralsplice') and d.version!='1.0.0' for d in m.distributions()) else 0)");
        Run(Python,"-B","-m","pip","--isolated","--disable-pip-version-check","install","--no-deps","--no-index","--no-cache-dir","--user",
            Path.Combine(t.Folder,"layersplice-1.0.0-py3-none-any.whl"),Path.Combine(t.Folder,"neuralsplice-1.0.0-py3-none-any.whl"));
        Run(Python,"-B","-c","import sys,hccomposer,layersplice,importlib.metadata as m;sys.exit(0 if all(m.version(p)=='1.0.0' for p in ['neuralsplice','layersplice']) else 1)");
        foreach(var n in new[]{"splice-engine-door.exe","splice-core.exe"}){
            string src=Safe.Child(t.Folder,n),dst=Safe.Child(Safe.Root(Scripts),n);
            if(!File.Exists(dst))File.Copy(src,dst);
            Safe.Check(Safe.Hash(src)==Safe.Hash(dst),"Native component conflict");
        }
    }
    static void Register(Tool t){
        Directory.CreateDirectory(Bin);
        string file=t.Key=="splice"?@"%APPDATA%\Python\Python314\Scripts\splice.exe":
            t.Installer?@"%LOCALAPPDATA%\Programs\"+t.Entry:@"%~dp0..\"+Path.GetFileName(t.Folder)+"\\"+t.Entry;
        string text="@echo off\r\nsetlocal DisableDelayedExpansion\r\n\""+file+"\" %*\r\n";
        Safe.Plain(t.Shortcut);
        if(File.Exists(t.Shortcut))Safe.Check(File.ReadAllText(t.Shortcut)==text,"Launcher conflict");
        else {using var f=new FileStream(t.Shortcut,FileMode.CreateNew,FileAccess.Write);f.Write(Encoding.ASCII.GetBytes(text));}
        using var gate=new Mutex(false,@"Local\SharedSetup-v1-"+Environment.UserName.Replace('\\','_'));
        try{Safe.Check(gate.WaitOne(5000),"PATH busy");}catch(AbandonedMutexException){}
        try{
            var old=Engine.UserPath();
            if(PathBudget.Present(PathBudget.Machine,old,Bin))return;
            var next=PathBudget.Join(old,Bin);
            Safe.Check(PathBudget.Fits(PathBudget.Count(PathBudget.Machine,next)),"PATH budget");
            Safe.Check(Engine.UserPath()==old,"PATH changed");
            Engine.SetPath(next);
            Safe.Check(Engine.UserPath()==next,"PATH verification");
            PathMaintenance.Notify();
        }finally{gate.ReleaseMutex();}
    }
    static void Install(Tool t,string source){
        Safe.Check(Catalog.Contains(t)&&!PathMaintenance.Admin,"Run as current user");
        string state=Status(t,source);
        if(state=="OK")return;
        if(state=="PATH"){Register(t);return;}
        Safe.Check(state=="Ready",state);
        string path=Safe.Child(Safe.Root(source),t.PackageName);
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        Safe.Check(Safe.Eq.Equals(Safe.Hash(stream),ToolDigests.Get(t.Key)),"SHA-256 mismatch");
        if(t.Installer){
            Run(path,"/S","/currentuser");
        }else{
            Safe.Root(t.Folder);
            if(!Directory.Exists(t.Folder)){
                Directory.CreateDirectory(Root);
                string stage=Safe.Root(Path.Combine(Root,"stage-"+Guid.NewGuid().ToString("N")));
                Directory.CreateDirectory(stage);
                try{
                    stream.Position=0;Unpack(stream,stage);
                    if(t.Key=="llama"){
                        CudaLibraries(stage);
                        Safe.Check(LlamaComplete(stage),"Incomplete llama.cpp runtime");
                        Run(Safe.Child(stage,t.Entry),"--version");
                    }
                    Safe.Check(File.Exists(Safe.Child(stage,t.Entry)),"Missing binary");
                    File.WriteAllText(Path.Combine(stage,".source-sha256"),ToolDigests.Get(t.Key));
                    Directory.Move(stage,t.Folder);
                }finally{
                    if(Directory.Exists(stage)&&Path.GetDirectoryName(stage)==Root&&Path.GetFileName(stage).StartsWith("stage-",StringComparison.Ordinal)){
                        Safe.Plain(stage);Directory.Delete(stage,true);
                    }
                }
            }
            else if(t.Key=="llama")RepairLlama(t,stream);
            Safe.Check(File.ReadAllText(Safe.Child(t.Folder,".source-sha256"))==ToolDigests.Get(t.Key),"Folder conflict");
            if(t.Key=="splice")PythonTools(t);
        }
        Safe.Check(Ready(t),"Installation incomplete");
        if(t.Key is "docker" or "omp" or "kiwixserve" or "tensorfold")Run(t.Binary,"--version");
        if(t.Key=="splice")Run(Path.Combine(Scripts,"splice.exe"),"--help");
        Register(t);
    }
    internal static string Apply(Tool tool,string source){
        try{
            Install(tool,source);
            Safe.Check(Ready(tool)&&File.Exists(tool.Shortcut)&&PathBudget.Contains(BuildInventory.Current(),Bin),"Check launcher");
            return "OK";
        }catch(Exception e){return "Error · "+e.Message;}
    }
}

internal sealed class BatchDialog:Form
{
    internal readonly ListView Files=new(){View=View.Details,FullRowSelect=true,CheckBoxes=true,Dock=DockStyle.Fill};
    internal readonly Button ApplyBatch=new(){AutoSize=true,Enabled=false,Name="InstallBatch"};
    internal readonly CheckBox Consent=new(){AutoSize=true,Name="Review"};
    internal readonly Label StatusLine=new(){Dock=DockStyle.Bottom,Height=46};
    internal bool Running;
    internal bool Finished;
    public BatchDialog(int lang,string source){
        bool de=lang==1;
        string L(string en,string german,string tr)=>de?german:lang==2?tr:en;
        Text=L("Local packages","Lokale Pakete","Yerel paketler");
        ClientSize=new Size(930,560);MinimumSize=new Size(780,460);StartPosition=FormStartPosition.CenterParent;
        BackColor=Color.FromArgb(12,27,30);ForeColor=Color.Aquamarine;
        Font=new Font("Segoe UI",10);Files.BackColor=BackColor;Files.ForeColor=Color.WhiteSmoke;
        Files.Columns.Add("App",245);Files.Columns.Add("Version",115);Files.Columns.Add(L("File","Datei","Dosya"),130);Files.Columns.Add("Status",400);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true};
        var pick=new Button{Text=L("Folder","Ordner","Klasör"),AutoSize=true,FlatStyle=FlatStyle.Flat};
        var all=new Button{Text=L("Select missing","Fehlende markieren","Eksikleri seç"),AutoSize=true,FlatStyle=FlatStyle.Flat,Name="SelectMissing"};
        Consent.Text=L("Install these checked packages on this PC","Diese geprüften Pakete auf diesem PC installieren","Bu paketleri bu bilgisayara yükle");
        ApplyBatch.Text=L("Install selection","Auswahl installieren","Seçileni yükle");ApplyBatch.FlatStyle=FlatStyle.Flat;
        bar.Controls.AddRange([pick,all,Consent,ApplyBatch]);
        Controls.Add(Files);Controls.Add(StatusLine);Controls.Add(bar);
        void LoadRows(){
            Files.Items.Clear();Consent.Checked=false;Finished=false;
            foreach(var t in BatchTools.Catalog){
                var item=new ListViewItem(new[]{t.Name,t.Version,t.PackageName,BatchTools.Status(t,source)}){Tag=t};Files.Items.Add(item);
            }
            StatusLine.Text=source+"\n"+L("Current user · SHA-256 checked before install · no model downloads",
                "Aktueller Benutzer · SHA-256 vor der Installation · keine Modell-Downloads","Geçerli kullanıcı · SHA-256 · model indirilmez");
        }
        pick.Click+=(_,_)=>{using var f=new FolderBrowserDialog();if(f.ShowDialog(this)==DialogResult.OK){source=f.SelectedPath;LoadRows();}};
        all.Click+=(_,_)=>{foreach(ListViewItem i in Files.Items)i.Checked=i.SubItems[3].Text is "Ready" or "PATH";};
        Consent.CheckedChanged+=(_,_)=>ApplyBatch.Enabled=Consent.Checked;
        FormClosing+=(_,e)=>{if(Running)e.Cancel=true;};
        ApplyBatch.Click+=async (_,_)=>{
            if(Running||!Consent.Checked||Files.CheckedItems.Count==0)return;
            Running=true;bar.Enabled=false;Files.Enabled=false;Finished=false;
            try{
                var work=Files.CheckedItems.Cast<ListViewItem>().ToArray();
                int count=0;
                foreach(var row in work){
                    var t=(BatchTools.Tool)row.Tag!;
                    StatusLine.Text=t.Name;row.EnsureVisible();row.SubItems[3].Text="…";
                    var result=await Task.Run(()=>BatchTools.Apply(t,source));
                    row.SubItems[3].Text=result;row.ForeColor=result=="OK"?Color.Aquamarine:Color.LightSalmon;
                    if(result=="OK"){count++;row.Checked=false;}
                }
                StatusLine.Text=$"{count}/{work.Length} OK";
                Finished=true;
            }finally{Running=false;Consent.Checked=false;bar.Enabled=true;Files.Enabled=true;}
        };
        LoadRows();
    }
}

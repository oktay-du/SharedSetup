using System.Diagnostics;


namespace SharedSetup;

internal sealed class BuildInventory : Form
{
    internal sealed record Tool(string File, string Reference, string Hint, string Apps="*", string Kind="Build");
    internal sealed record Item(string Command,string Reference,string Version,string Path,int Matches,string Hint,string Kind,bool InPath);
    internal static readonly Tool[] Catalog = [
        new("python.exe","3.14.11","Check python, py and pip separately. Retain host-managed runtimes."),
        new("pip.exe","3.14 tools","Use python -m pip with the target interpreter."),
        new("py.exe","3.14 default","A launcher can select another interpreter."),
        new("uv.exe","0.14.0","Use explicit --python for project pins."),
        new("go.exe","1.28rc1","Check go version and go run. A release candidate is optional."),
        new("dotnet.exe","11.0.101 / 10.0.405 / 9.0.321","dotnet --list-sdks and --list-runtimes. Keep project pins and separate x86 hosts."),
        new("nuget.exe","8.0.1.101","Separate executable. dotnet nuget is a different entry point."),
        new("MSBuild.exe","VS 2026","Use a developer shell. No permanent compiler directory required."),
        new("cl.exe","MSVC 14.52","Select x64 in vcvars64. Shorten PATH for cmd in this build process only."),
        new("nvcc.exe","13.5.37 / 13.5.79","Compile and run a CUDA sample. Python wheels do not supply the system toolkit."),
        new("cudnn64_9.dll","9.29.0.40 · CUDA 13","Include headers and the x64 import library. Test cudnnCreate."),
        new("cmake.exe","4.5.2","Use a fresh build directory after changing compiler."),
        new("ninja.exe","1.13.2","Limit concurrent CUDA compiles on low-memory hosts."),
        new("git.exe","2.56.1","Git for Windows"), new("gh.exe","2.108.0","GitHub CLI"),
        new("javac.exe","25.0.5.1","Prefer the JDK compiler over a JRE alias."),
        new("node.exe","26.15.1","JavaScript runtime"),new("npm.cmd","Node","Node package manager"),
        new("pnpm.exe","pnpm","Also check pnpm.cmd"),new("yarn.cmd","1.22.22","Respect the project lockfile."),
        new("rustc.exe","1.100 / 1.101","Check the project toolchain."),new("cargo.exe","1.100 / 1.101","Cargo build tools"),
        new("pandoc.exe","3.15","Document conversion"),new("7z.exe","26.07","Archive tools"),
        new("ffmpeg.exe","9.1","Use ffprobe from the same directory.","suite multitunneldl","Media"),
        new("rg.exe","16","Search"),new("jq.exe","JSON","JSON tools"),new("yq.exe","YAML","YAML tools"),
        new("zstd.exe","Zstandard","Compression"),new("magick.exe","ImageMagick","Graphics CLI"),
        new("rustup.exe","1.29.4","Toolchain manager. Check rustc and cargo separately."),
        new("pwsh.exe","7.7.1","PowerShell host for automation.","*","Integration"),
        new("winget.exe","1.30.320","Package inventory and reviewed upgrades.","*","Integration"),
        new("ssh.exe","OpenSSH","Remote terminal.","*","Integration"),
        new("nvidia-smi.exe","621.24 / 621.47","GPU telemetry. Driver versions depend on hardware.","suite llm mining-fleet phi","GPU"),
        new("llama-server.exe","llama.cpp","Local model server.","suite llm phi","AI"),
        new("ffprobe.exe","9.1","Inspect audio and video.","suite multitunneldl","Media"),
        new("aria2c.exe","1.37.0","Downloads.","suite multitunneldl","Media"),
        new("yt-dlp.exe","2026.12.12","Media downloads.","suite multitunneldl","Media"),
        new("exiftool.exe","13.71","Media metadata.","suite multitunneldl","Media"),
        new("docker.exe","Docker CLI","Check runtime separately.","dna suite mining-fleet","Integration"),
        new("java.exe","25 / 8","JRE and JDK are separate installations."),
        new("deno.exe","2.9.10","JavaScript runtime."),
        new("bat.exe","0.27.0","File viewer."),new("fd.exe","10.5.2","File search."),
        new("fzf.exe","0.77.0","Search."),new("zoxide.exe","0.11.0","Navigation."),
        new("starship.exe","1.28.1","Prompt."),new("ilspycmd.exe",".NET","Assembly inspection."),
        new("comfyui-desktop.cmd","1.4.0","Comfy Desktop.","suite","AI"),
        new("unsloth-studio.cmd","0.1.943-beta","Unsloth Studio.","suite","AI"),
        new("locally-uncensored.cmd","3.1.8","Locally Uncensored.","suite","AI"),
        new("omp-studio.cmd","0.2.20","OMP Studio.","suite","AI"),
        new("omp.exe","OMP","Command line.","suite","AI"),
        new("obsidian.cmd","1.16.2","Markdown notes.","suite","Integration"),
        new("readest.cmd","0.12.26","Reading.","suite","Integration"),
        new("kiwix-desktop.cmd","Kiwix","Offline library.","suite","Integration"),
        new("kiwix-serve.cmd","Kiwix","Offline server.","suite","Integration"),
        new("tensorfold.cmd","TensorFold","Inference.","suite llm","AI"),
        new("splice.exe","1.0.0","NeuralSplice.","suite llm","AI"),
        new("artcraft-launcher.exe","0.21.3","ArtCraft.","suite","Media"),
        new("craft-ai-mcp.exe","MCP","ArtCraft integration.","suite","Media"),
        new("blender.exe","5.3.1","Rendering.","suite","Media")
    ];
    internal static string[] Directories(string path)=>path.Split(';',StringSplitOptions.RemoveEmptyEntries)
        .Select(x=>PathMaintenance.Local(x,false)).OfType<string>().Where(PathMaintenance.Fixed)
        .Distinct(Safe.Eq).ToArray();
    internal static string Current()=>PathBudget.Join(PathBudget.Machine,PathBudget.User);
    internal static IEnumerable<string> Locations(string file){
        foreach(var packaged in BatchTools.Locations(file))yield return packaged;
        string pf=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            x86=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string prog=Path.Combine(local,"Programs");
        string[] paths=file.ToLowerInvariant() switch{
            "go.exe"=>[pf+@"\Go\bin\go.exe"],
            "dotnet.exe"=>[pf+@"\dotnet\dotnet.exe"],
            "7z.exe"=>[pf+@"\7-Zip\7z.exe"],
            "pwsh.exe"=>[pf+@"\PowerShell\7\pwsh.exe"],
            "cmake.exe"=>[pf+@"\CMake\bin\cmake.exe"],
            "git.exe"=>[pf+@"\Git\cmd\git.exe"],
            "gh.exe"=>[pf+@"\GitHub CLI\gh.exe"],
            "node.exe"=>[pf+@"\nodejs\node.exe"],
            "python.exe"=>[pf+@"\Python314\python.exe"],
            "nvcc.exe"=>[pf+@"\NVIDIA GPU Computing Toolkit\CUDA\v13.5\bin\nvcc.exe"],
            "winget.exe"=>[local+@"\Microsoft\WindowsApps\winget.exe"],
            "ssh.exe"=>[Environment.SystemDirectory+@"\OpenSSH\ssh.exe"],
            "docker.exe"=>[pf+@"\Docker\Docker\resources\bin\docker.exe",local+@"\Kiri\bin\docker.exe"],
            "comfyui-desktop.cmd"=>[prog+@"\Comfy Desktop\Comfy Desktop.exe"],
            "unsloth-studio.cmd"=>[local+@"\Unsloth Studio (Desktop)\unsloth-studio.exe"],
            "locally-uncensored.cmd"=>[pf+@"\Locally Uncensored\locally-uncensored.exe"],
            "omp-studio.cmd"=>[prog+@"\OMP Studio\OMP Studio.exe"],
            "obsidian.cmd"=>[pf+@"\Obsidian\Obsidian.exe",prog+@"\Obsidian\Obsidian.exe"],
            "readest.cmd"=>[prog+@"\Readest\readest.exe"],
            "kiwix-desktop.cmd"=>[prog+@"\Kiwix Desktop\kiwix-desktop.exe"],
            "blender.exe"=>[pf+@"\Blender Foundation\Blender 5.3\blender.exe"],
            "artcraft-launcher.exe" or "craft-ai-mcp.exe"=>[prog+@"\ArtCraft Launcher\"+file],
            _=>[]
        };
        foreach(var p in paths)yield return p;
        if(file=="cudnn64_9.dll"){
            yield return pf+@"\NVIDIA\CUDNN\v9.29\bin\x64\cudnn64_9.dll";
            // A Python runtime copy is local evidence only. Never put its DLLs on the global PATH.
            string[] runtimes=[];
            try{runtimes=Directory.GetDirectories(local+@"\Python-Zentral","KI314-*");}
            catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
            foreach(var dir in runtimes.Order()){
                if(PathMaintenance.Inspect(dir)!=true)continue;
                yield return dir+@"\cu135\nvidia\cudnn\bin\cudnn64_9.dll";
                yield return dir+@"\Lib\site-packages\nvidia\cudnn\bin\cudnn64_9.dll";
            }
            yield return pf+@"\Python314\Lib\site-packages\nvidia\cudnn\bin\cudnn64_9.dll";
        }
        if(file is "cl.exe" or "MSBuild.exe"){
            foreach(var root in new[]{x86+@"\Microsoft Visual Studio\2026\BuildTools",pf+@"\Microsoft Visual Studio\2026\Community",x86+@"\Microsoft Visual Studio\18\BuildTools",pf+@"\Microsoft Visual Studio\18\Community"}){
                if(file=="MSBuild.exe")yield return root+@"\MSBuild\Current\Bin\amd64\MSBuild.exe";
                else {
                    string[] versions;
                    try{versions=Directory.GetDirectories(root+@"\VC\Tools\MSVC");}
                    catch(Exception e) when(e is IOException or UnauthorizedAccessException){continue;}
                    foreach(var v in versions.OrderDescending())yield return v+@"\bin\Hostx64\x64\cl.exe";
                }
            }
        }
    }
    internal static IEnumerable<string> Candidates(string file){
        Safe.Leaf(file);
        return Directories(Current()).Select(d=>Path.Combine(d,file)).Concat(Locations(file))
            .Where(p=>File.Exists(p)&&Safe.Eq.Equals(Path.GetFileName(p),file)).Distinct(Safe.Eq);
    }
    internal static Item[] Scan(string path,string app="",bool known=false){
        var dirs=Directories(path);
        return Catalog.Where(t=>app==""||t.Apps=="*"||t.Apps.Split(' ').Contains(app)).Select(t=>{
            string[] names=t.File switch{"pnpm.exe"=>["pnpm.ps1","pnpm.exe","pnpm.cmd"],"obsidian.cmd"=>["obsidian.exe","obsidian.cmd"],"readest.cmd"=>["readest.exe","readest.cmd"],"ilspycmd.exe"=>["ilspycmd.exe","ilspycmd.cmd"],_=>[t.File]};
            if(BatchTools.ScriptFor(t.File) is string shim)names=names.Append(Path.GetFileName(shim)).Distinct(Safe.Eq).ToArray();
            var onPath=dirs.SelectMany(d=>names.Select(n=>Path.Combine(d,n))).Where(File.Exists).ToArray();
            var found=onPath.Concat(known?Locations(t.File).Where(File.Exists):[]).Distinct(Safe.Eq).ToArray();
            string selected=found.FirstOrDefault()??"";
            string version="";
            if(selected!="" && Path.GetExtension(selected).ToLowerInvariant() is (".exe" or ".dll")){
                try { version=FileVersionInfo.GetVersionInfo(selected).ProductVersion??""; }
                catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or ArgumentException){}
            }
            return new Item(t.File,t.Reference,version,selected,found.Length,t.Hint,t.Kind,onPath.Length>0);
        }).ToArray();
    }
    internal static Item[] Live(string app)=>Scan(Current(),app,true);
    internal static object Report(string app)=>Live(app).Select(r=>new {r.Command,r.Kind,r.Version,r.Reference,r.Matches,r.InPath});
    internal static string Summary(string app){
        var rows=Live(app);
        return $"Dependencies · {rows.Count(x=>x.Matches>0)}/{rows.Length} detected · {rows.Count(x=>x.InPath)} PATH · optional + build";
    }
    internal static int Check(){
        PathBudget.SelfTest();
        var system=Environment.GetFolderPath(Environment.SpecialFolder.System);
        var found=Live("");
        return Directories(system+";"+system.ToUpperInvariant()+@"\;.;relative").Length==1 &&
            found.Length==Catalog.Length && Catalog.Select(t=>t.File).Distinct().Count()==Catalog.Length &&
            found.Any(t=>t.Command=="dotnet.exe" && t.Matches>0) && Scan("").All(t=>t.Matches==0)?0:1;
    }

    public BuildInventory(int lang,string app,string? offline=null){
        string L(string en,string de,string tr)=>lang==1?de:lang==2?tr:en;
        Text="SharedSetup · "+L("Dependencies","Abhängigkeiten","Bağımlılıklar")+" · "+DependencyBaseline.Revision;
        MinimumSize=new Size(880,500);ClientSize=new Size(1180,650);
        StartPosition=FormStartPosition.CenterParent;
        BackColor=Color.FromArgb(12,27,30);ForeColor=Color.Aquamarine;
        Font=new Font("Segoe UI",10);
        var note=new Label{Dock=DockStyle.Bottom,Height=60,Padding=new Padding(8)};
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new Padding(4)};
        var grid=new ListView{View=View.Details,Dock=DockStyle.Fill,FullRowSelect=true,BackColor=BackColor,ForeColor=Color.WhiteSmoke,ShowItemToolTips=true};
        Controls.Add(grid);Controls.Add(note);Controls.Add(bar);
        bool busy=false;
        FormClosing+=(_,e)=>{if(busy)e.Cancel=true;};
        async Task Work(Func<Task> action){
            if(busy)return;
            busy=true;bar.Enabled=false;grid.Enabled=false;
            note.Text=L("Checking…","Prüfe…","Kontrol…");
            try{await action();}
            catch(Exception e){note.Text=e.Message;}
            finally{busy=false;bar.Enabled=true;grid.Enabled=true;}
        }
        void Button(string text,Func<Task> run){
            var b=new Button{Text=text,AutoSize=true,FlatStyle=FlatStyle.Flat};
            b.Click+=async (_,_)=>await Work(run);bar.Controls.Add(b);
        }
        void Reset(bool boxes,params (string,int)[] columns){
            grid.Items.Clear();grid.Columns.Clear();grid.CheckBoxes=boxes;
            foreach(var c in columns)grid.Columns.Add(c.Item1,c.Item2);
        }
        async Task ShowLocal(string id){
            Reset(false,(L("Command","Befehl","Komut"),190),(L("Role","Rolle","Rol"),95),("PATH",65),
                (L("Files","Dateien","Dosya"),65),(L("File version","Dateiversion","Sürüm"),165),
                (L("Reference","Referenz","Referans"),150),(L("First file","Erste Datei","İlk dosya"),485));
            var scan=await Task.Run(()=>Live(id));
            foreach(var r in scan){
                var item=new ListViewItem(new[]{r.Command,r.Kind,r.InPath?"✓":"–",r.Matches.ToString(),r.Version,r.Reference,r.Path});
                item.ForeColor=r.Matches==1&&r.InPath?Color.Aquamarine:r.Matches==0?Color.LightSalmon:Color.Gold;
                item.ToolTipText=r.Hint;grid.Items.Add(item);
            }
            note.Text=L("Local files only. Optional and build tools are not required to launch every app. No programs executed.",
                "Lokale Dateien. Optionale Funktionen und Buildwerkzeuge sind keine allgemeine Startvoraussetzung. Keine Programme gestartet.",
                "Yerel dosyalar. İsteğe bağlı araçlar başlatma için zorunlu değildir.");
        }
        async Task CheckVersions(){
            Reset(true,("WinGet",315),(L("Installed","Installiert","Kurulu"),125),(L("Target","Ziel","Hedef"),125),
                (L("Status","Status","Durum"),130),("PATH",65),(L("File version","Dateiversion","Sürüm"),135),
                (L("Available","Verfügbar","Mevcut"),145));
            var rows=await Task.Run(()=>DependencyBaseline.Read(true));
            foreach(var r in rows.OrderBy(x=>x.State=="Update"?0:x.State=="Match"?2:1)){
                var line=new ListViewItem(new[]{r.Spec.Id,r.Installed,r.Spec.Target,r.State,r.Spec.File==null?"":r.InPath?"✓":"–",r.Active,r.Candidate??""});
                line.ForeColor=r.State=="Match"?Color.Aquamarine:r.State=="Missing"?Color.LightSalmon:Color.Gold;
                line.Tag=r;grid.Items.Add(line);line.Checked=r.State=="Update";
            }
            note.Text=$"{TargetFeed.Status} · r{TargetFeed.Current.Revision}\n"+L("Only updates to the shared target are selected. Missing tools are optional. Newer versions, protected stacks and unknown sources require review.",
                "Alle Updates auf den gemeinsamen Zielstand sind markiert. Fehlende Tools sind optional. Neuere Versionen, geschützte Pakete und unklare Quellen separat prüfen.",
                "Ortak hedef güncellemeleri seçildi. Eksik araçlar isteğe bağlıdır.");
        }
        grid.ItemCheck+=(_,e)=>{
            if(e.NewValue==CheckState.Checked&&grid.Items[e.Index].Tag is DependencyBaseline.Row row&&
                (row.Spec.Locked||row.State is not ("Missing" or "Update")))e.NewValue=CheckState.Unchecked;
        };
        async Task FixSystem(){
            var plan=await Task.Run(PathMaintenance.SystemPlan);
            if(plan.Changes.Count==0){note.Text="System PATH ✓ · ? "+plan.Review.Count;return;}
            if(MessageBox.Show(this,L("Apply these system PATH changes as administrator?",
                "Diese Änderungen am System-PATH als Administrator anwenden?",
                "Sistem PATH değişiklikleri yönetici olarak uygulansın mı?")+"\n"+plan.Describe("System"),
                Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){
                note.Text="–";return;
            }
            Safe.Check(await Task.Run(PathMaintenance.RequestSystem),"System PATH");
            var after=await Task.Run(PathMaintenance.SystemPlan);
            note.Text=after.Describe("System");
        }
        Button(L("This app","Diese App","Bu uygulama"),()=>ShowLocal(app));
        Button(L("All tools","Alle Werkzeuge","Tüm araçlar"),()=>ShowLocal(""));
        Button(L("Local packages","Lokale Pakete","Yerel paketler"),async ()=>{
            using var batch=new BatchDialog(lang,offline??Path.Combine(AppContext.BaseDirectory,"OfflineTools"));
            batch.ShowDialog(this);
            await ShowLocal(app);
        });
        Button(L("Check updates","Updates prüfen","Güncellemeleri denetle"),CheckVersions);
        Button(L("Apply selection","Auswahl übernehmen","Seçileni uygula"),async ()=>{
            var rows=grid.CheckedItems.Cast<ListViewItem>().Select(x=>x.Tag).OfType<DependencyBaseline.Row>().ToArray();
            if(rows.Length==0){note.Text=L("Check updates first.","Zuerst Updates prüfen und auswählen.","Önce güncellemeleri kontrol edin.");return;}
            var question=L("Install these versions and accept WinGet source and package agreements? Changes are separate from app rollback.",
                "Diese Versionen installieren und WinGet-Quellen- und Paketbedingungen akzeptieren? Die App-Rücknahme umfasst diese Änderungen nicht.",
                "Bu sürümler yüklensin ve WinGet koşulları kabul edilsin mi? Uygulama geri alma ayrı tutulur.");
            if(MessageBox.Show(this,question+"\n"+string.Join("\n",rows.Select(r=>r.Spec.Id+" → "+r.Spec.Target)),Text,
               MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){note.Text="–";return;}
            var progress=new Progress<string>(v=>note.Text=v);
            var results=await Task.Run(()=>DependencyBaseline.Apply(rows,((IProgress<string>)progress).Report));
            MessageBox.Show(this,results,Text);
            await FixSystem();
            await FixUser();
            await CheckVersions();
        });
        async Task FixUser(){
            var plan=await Task.Run(()=>PathMaintenance.UserPlan(Engine.UserPath(),PathMaintenance.MachineRaw));
            if(plan.Changes.Count==0){note.Text=plan.Describe("User");return;}
            if(MessageBox.Show(this,L("Apply user PATH changes?","Benutzer-PATH anpassen?","Kullanıcı PATH değişsin mi?")+
                "\n"+plan.Describe("User"),Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){
                note.Text="–";return;
            }
            await Task.Run(()=>PathMaintenance.RepairUser(false));
            note.Text=PathMaintenance.UserPlan(Engine.UserPath(),PathMaintenance.MachineRaw).Describe("User");
        }
        Button(L("Fix user PATH","Benutzer-PATH reparieren","Kullanıcı PATH onar"),FixUser);
        Button(L("Fix system PATH","System-PATH reparieren","Sistem PATH onar"),FixSystem);
        Button(L("Test commands","Befehle testen","Komutları dene"),async ()=>{
            if(MessageBox.Show(this,L("Run version commands from your local PATH? Only continue if you trust these tools.",
                "Versionsbefehle aus dem lokalen PATH starten? Nur fortfahren, wenn du diesen Werkzeugen vertraust.",
                "PATH araçları için sürüm komutları çalıştırılsın mı?"),Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){
                note.Text="–";return;
            }
            var tests=await Task.Run(VersionProbe.Check);
            Reset(false,("CLI",235),(L("Target","Ziel","Hedef"),130),(L("Active","Aktiv","Etkin"),130),("Status",145));
            foreach(var r in tests){
                var item=new ListViewItem(new[]{r.Command,r.Target,r.Actual??"–",r.State});
                item.ForeColor=r.State=="Match"?Color.Aquamarine:Color.Gold;grid.Items.Add(item);
            }
            note.Text="CLI · "+tests.Count(x=>x.State=="Match")+" / "+tests.Length+" ✓";
        });
        Button(L("Python details","Python prüfen","Python"),()=>{using var d=new MachineDialog(false,lang);d.ShowDialog(this);return Task.CompletedTask;});
        Shown+=async (_,_)=>await Work(()=>ShowLocal(app));
    }
}

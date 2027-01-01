using System.Text.Json;
using System.Globalization;

namespace SharedSetup;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if(args is ["--package-dependencies"]){JsonSerializer.Serialize(Console.OpenStandardOutput(),ReleaseCatalog.Snapshot());return 0;}
        if(args is ["--build-inventory-check"])return BuildInventory.Check();
        if(args is ["--repair-system-path" or "--undo-system-path","--confirm"]){
            try{PathMaintenance.RepairSystem(args[0]=="--undo-system-path");return 0;}
            catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
        }
        if(args is ["--dependencies",var appId]){
            JsonSerializer.Serialize(Console.OpenStandardOutput(),BuildInventory.Report(appId));
            return 0;
        }
        if(args is ["--dependency-status"] or ["--dependency-updates"]){
            try{
                var inventory=DependencyBaseline.Read(args[0]=="--dependency-updates");
                Console.Error.WriteLine($"{TargetFeed.Status} r{TargetFeed.Current.Revision}");
                JsonSerializer.Serialize(Console.OpenStandardOutput(),inventory);
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
        }
        if(args is ["--system-path-plan"]){
            var plan=PathMaintenance.SystemPlan();
            JsonSerializer.Serialize(Console.OpenStandardOutput(),new {plan.Changes,plan.Review});
            return 0;
        }
        if(args is ["--test-commands","--confirm"]){
            try{JsonSerializer.Serialize(Console.OpenStandardOutput(),VersionProbe.Check());return 0;}
            catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
        }
        if(args is ["--user-path-plan"]){
            var plan=PathMaintenance.UserPlan(Engine.UserPath(),PathMaintenance.MachineRaw);
            JsonSerializer.Serialize(Console.OpenStandardOutput(),new {plan.Changes,plan.Review});
            return 0;
        }
        if(args is ["--repair-user-path" or "--undo-user-path","--confirm"]){
            try{PathMaintenance.RepairUser(args[0]=="--undo-user-path");return 0;}
            catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
        }
        if(args is ["--validate-targets",var windowsTargets]){
            try{TargetFeed.Parse(File.ReadAllBytes(windowsTargets),TargetFeed.Embedded());return 0;}
            catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
        }
        if(args is ["--dependency-ui"] or ["--dependency-ui",_]){
            ApplicationConfiguration.Initialize();
            int language=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch{"de"=>1,"tr"=>2,_=>0};
            Application.Run(new BuildInventory(language,"",args.Length==2?args[1]:null));
            return 0;
        }
        bool gui=args.Length==0;
        try{
            if(args is ["--admin-shell", var ticket] && Guid.TryParseExact(ticket,"N",out var token)){
                ApplicationConfiguration.Initialize();MatrixSkin.Start();
                return RightTerminal.AdminWindow(token);
            }
            if(args is ["--mcp"]){
                Console.SetIn(new StreamReader(Console.OpenStandardInput(),new System.Text.UTF8Encoding(false)));
                Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),new System.Text.UTF8Encoding(false)){AutoFlush=true});
                return Workbench.Server();
            }
            if(args is ["--control",var op,var targetPc,var appKey]){
                using var output=Console.OpenStandardOutput();
                JsonSerializer.Serialize(output,Workbench.Run(op,targetPc,appKey));
                return 0;
            }
            if(args is ["--network-home"]){
                using var hub=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Network.FileAt("SharedSetup.exe"),"--network"){UseShellExecute=false});
                return 0;
            }
            if(args is ["--fleet-check",var resultFile]){
                var hosts=FleetHost.Read();
                var table=hosts.Select(async (host,idx)=>new {node=idx+1,platform=host.Kind,status=await host.Status()});
                Safe.Save(resultFile,Task.WhenAll(table).GetAwaiter().GetResult());
                return 0;
            }
            if(args is ["--network-catalog-check",var depot]){
                Safe.Root(depot);
                foreach(var app in ReleaseItem.All){
                    var found=Directory.EnumerateFiles(depot,"*.exe",SearchOption.AllDirectories)
                        .Where(f=>HomeInstall.Matches(app,f)).ToArray();
                    Safe.Check(found.Length==1,app.Id);
                    using var archive=System.IO.Compression.ZipFile.OpenRead(found[0]);
                    using var assetJson=archive.GetEntry(".sharedsetup")!.Open();
                    var releaseApp=JsonSerializer.Deserialize<Bundle>(assetJson)!.App;
                    Safe.Check(releaseApp.Id==app.Id && releaseApp.Version==app.Version && releaseApp.Default==app.Root);
                    Safe.Check(!HomeInstall.Matches(app,Package.Self));
                }
                return 0;
            }
            if(args is ["--network-inventory"] or ["--network-request",_,_])return Network.FleetRequest(args);
            if((args is ["--network-setup"] || gui&&Safe.Eq.Equals(Path.GetFileName(Package.Self),"SharedSetup-Network.exe")) && !Package.Packed()){
                ApplicationConfiguration.Initialize();MatrixSkin.Start();
                using var parent=new Form();
                NetworkPrereqs.Ensure(parent);
                if(File.Exists(Network.FileAt("component.json"))&&!File.Exists(Network.FileAt("pair.json")))NetworkComponent.PairingHelp();
                return 0;
            }
            if(args is ["--network-agent"])return File.Exists(Network.FileAt("pair.json"))?Network.Agent():0;
            if(args is ["--network"] && !File.Exists(Network.FileAt("pair.json"))){
                ApplicationConfiguration.Initialize();MatrixSkin.Start();
                NetworkComponent.PairingHelp();
                return 0;
            }
            if(args is ["--network" or "--network-check"] || gui && Safe.Eq.Equals(Path.GetFileName(Package.Self),"SharedSetup.exe") && (File.Exists(Network.FileAt("pair.json")) || File.Exists(Network.FileAt("component.json"))) && !Package.Packed()){
                ApplicationConfiguration.Initialize();MatrixSkin.Start();
                if(gui&&!File.Exists(Network.FileAt("pair.json"))){NetworkComponent.PairingHelp();return 0;}
                using var hub=new NetworkDialog();
                if(args is ["--network-check"])hub.Exercise();else Application.Run(hub);
                return 0;
            }
            if(args is ["--dispatch",var pc,var product,var verb,var keyFile]){
                File.WriteAllText(keyFile,Network.Enqueue(pc,product,verb));
                return 0;
            }
            if(gui && Safe.Eq.Equals(Path.GetFileName(Package.Self),"SharedSetup.exe") && !Package.Packed()){
                ApplicationConfiguration.Initialize();MatrixSkin.Start();
                using var overview=new MachineDialog(false);
                Application.Run(overview);
                return 0;
            }
            if(args is ["--python-packages" or "--python-packages-check"]){
                ApplicationConfiguration.Initialize();MatrixSkin.Start();
                if(args[0]=="--python-packages-check"){
                    for(int i=0;i<3;i++){using var test=new PythonPackages(i);test.Exercise();}
                }else{using var window=new PythonPackages();Application.Run(window);}
                return 0;
            }
            if(args is ["--python-ui" or "--python-ui-check"]){
                ApplicationConfiguration.Initialize();MatrixSkin.Start();
                using var dialog=new MachineDialog(args[0]=="--python-ui");
                if(args[0]=="--python-ui-check")dialog.Exercise();else Application.Run(dialog);
                return 0;
            }
            if(args.Length>0 && args[0].StartsWith("--python-",StringComparison.Ordinal))
                return Approval.Command(args);
            if(args is ["--inventory",var reference,var tree,var manifest]){
                Baseline.Generate(reference,tree,manifest);
                return 0;
            }
            if(args is ["--pack",var config,var contents,var destExe,var approved,var pin]){
                Package.Pack(config,contents,destExe,approved,pin);
                return 0;
            }
            if(args is ["--pack",var profile,var source,var target]){
                Package.Pack(profile,source,target);

                return 0;
            }
            using var pkg=new Package();
            if(args is ["--capabilities",var status]){
                Safe.Save(status,PythonRoles.Capabilities(pkg.App.Id));
                return 0;
            }
            var engine=new Engine(pkg);
            if(args is ["--setup-mcp"]){ ApplicationConfiguration.Initialize(); return SetupServer.Run(pkg,engine); }
            if(args is ["--detect",var detected]){
                Safe.Save(detected,new {Registered=engine.State?.Root,Legacy=LegacyData.Discover(pkg.App).ToArray()});
                return 0;
            }
            if(args is ["--inspect-legacy",var sourceFolder,var reportPath]){
                var layout=LegacyData.Match(pkg.App,sourceFolder);
                Safe.Save(reportPath,new {Layout=layout,Recognized=layout!=null});
                return layout==null?1:0;
            }
            if(gui){
                ApplicationConfiguration.Initialize();MatrixSkin.Start();
                using var wizard=new Wizard(pkg,engine);
                Application.Run(wizard);
                return 0;
            }
            if(args is ["--ui-check"]){
                ApplicationConfiguration.Initialize();MatrixSkin.Start();
                using var form=new Wizard(pkg,engine);
                form.Exercise();
                NetworkComponent.VerifyIsolated(pkg);
                return 0;
            }
            if(args is ["--info",var dest]){
                Safe.Save(dest,pkg.Info);
                return 0;
            }
            if(args is ["--state",var info]){
                Safe.Save(info,new {engine.State,engine.Interrupted,engine.CanUndo});
                return 0;
            }
            Safe.Check(args.Length>=2 && args[0] is "--plan" or "--apply");
            bool execute=args[0]=="--apply";
            string action=args[1];
            var old=engine.State;
            bool switching=SuiteInstall.Switching(pkg.App,old);
            bool hasTarget=args.Length>2 && !(SuiteInstall.Dedicated(pkg.App)&&args[2].StartsWith("--",StringComparison.Ordinal));
            string folder=hasTarget?args[2]:switching?pkg.App.Default:old?.Root??(action=="install"?PathMaintenance.Destination(pkg):pkg.App.Default);
            var flags=args.Skip(hasTarget?3:2).ToArray();
            string? legacy=null;
            if(flags is ["--from-legacy",var origin,..]){
                legacy=Safe.Root(origin);
                flags=flags.Skip(2).ToArray();
            }
            Safe.Check(flags.All(x=>x is "--confirm" or "--accept" or "--links" or "--desktop" or "--menu" or "--path" or "--no-desktop" or "--no-menu" or "--no-links" or "--no-path" or "--network" or "--no-network" or "--remove-program"));
            Safe.Check(!execute||flags.Contains("--confirm") &&
                (action is not ("install" or "update" or "repair" or "adopt")||flags.Contains("--accept")) &&
                (action!="uninstall"||flags.Contains("--remove-program")),"Confirmation required");
            bool Toggle(string key,bool installed){
                bool links=key is "desktop" or "menu";
                bool yes=flags.Contains("--"+key)||links&&flags.Contains("--links");
                bool no=flags.Contains("--no-"+key)||links&&flags.Contains("--no-links");
                Safe.Check(!yes||!no,"Conflicting options: "+key);
                return yes||(!no&&installed);
            }
            var opt=new Options(action,folder,Toggle("desktop",old?.Desktop??true),
                Toggle("menu",old?.Menu??true),Toggle("path",old?.PathAdded??true),legacy,Toggle("network",true));
            string result=engine.Run(opt,execute);
            if(Environment.GetEnvironmentVariable("SHAREDSETUP_REPORT") is string report)
                File.WriteAllText(report,result);
            return 0;
        } catch(Exception ex){
            if(gui)MessageBox.Show(ex.Message,"SharedSetup v4.6",MessageBoxButtons.OK,MessageBoxIcon.Error);
            else if(!args[0].StartsWith("--python-",StringComparison.Ordinal) && Environment.GetEnvironmentVariable("SHAREDSETUP_REPORT") is string log)
                File.WriteAllText(log,ex.Message);
            return 1;
        }
    }
}

class Wizard:Form
{
    readonly Package pkg;
    readonly Engine engine;
    readonly FlowLayoutPanel bar=new(){Dock=DockStyle.Top,Height=58};
    readonly FlowLayoutPanel footer=new(){Dock=DockStyle.Bottom,Height=105,AutoScroll=true};
    readonly Panel page=new(){Dock=DockStyle.Fill,Padding=new Padding(0,12,0,12)};
    string? legacy;
    readonly TextBox folder=new(){Width=470};
    readonly CheckBox networkChoice=new(){Text="SharedSetup Network",Checked=true,AutoSize=true};
    readonly Label networkHint=new(){AutoSize=true,MaximumSize=new Size(678,0),Margin=new Padding(5,2,0,7)};
    readonly CheckBox desktop=new(){Text="Desktop",Checked=true,AutoSize=true};
    readonly CheckBox menu=new(){Checked=true,AutoSize=true};
    readonly CheckBox path=new(){Text="PATH",Checked=true,AutoSize=true};
    readonly ComboBox language=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=130};
    readonly Label title=new(){Width=480,Height=48,Font=new Font("Segoe UI",15,FontStyle.Bold)};
    readonly CheckBox agree=new(){AutoSize=true};
    readonly CheckBox clear=new(){AutoSize=true};
    readonly RichTextBox notice=new(){Dock=DockStyle.Fill,ReadOnly=true,DetectUrls=false,BorderStyle=BorderStyle.None};
    int lang=>language.SelectedIndex;
    string T(string en,string de,string tr)=>lang switch {1=>de,2=>tr,_=>en};
    string action="";
    Action show=null!;
    bool busy;
    Install? prior;
    bool switching;
    bool Dedicated=>SuiteInstall.Dedicated(pkg.App);
    public Wizard(Package package,Engine service)
    {
        pkg=package;
        folder.TextChanged+=(_,_)=>UpdateBudget();
        path.CheckedChanged+=(_,_)=>UpdateBudget();
        engine=service;
        Text=pkg.App.Name+" · SharedSetup v4.6";
        StartPosition=FormStartPosition.CenterScreen;
        Font=new Font("Segoe UI",10);
        ClientSize=new Size(840,600);
        MinimumSize=new Size(760,580);
        Padding=new Padding(22);
        BackColor=Color.FromArgb(13,26,28);
        ForeColor=Color.WhiteSmoke;
        Controls.AddRange([page,bar,footer]);
        bar.Controls.AddRange([title,language]);
        title.ForeColor=Color.Aquamarine;
        title.Text=pkg.App.Name+"  "+pkg.App.Version;
        language.Items.AddRange(["English","Deutsch","Türkçe"]);
        language.SelectedIndex=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch{"de"=>1,"tr"=>2,_=>0};
        language.SelectedIndexChanged+=(_,_)=>show();
        FormClosing+=(_,e)=>e.Cancel=busy;
        notice.BackColor=Color.FromArgb(21,40,43);
        notice.ForeColor=Color.WhiteSmoke;
        notice.Font=new Font("Segoe UI",11);
        networkChoice.CheckedChanged+=(_,_)=>NetworkHint();
        ResetHome();
    }
    void NetworkHint(){
        bool installed=NetworkComponent.Exists;
        networkHint.ForeColor=networkChoice.Checked?SystemColors.ControlText:Color.DarkOrange;
        networkHint.Text=networkChoice.Checked?
            (installed?T("Update once per user. Pairing and settings are kept.","Einmal pro Benutzer aktualisieren. Kopplung und Einstellungen bleiben erhalten.","Kullanıcı başına güncellenir. Eşleştirme ve ayarlar korunur."):
             T("Enable home network features after pairing the two PCs over SSH.","Nach der SSH-Kopplung stehen Heimnetzfunktionen zur Verfügung.","İki bilgisayarı SSH ile eşleştirdikten sonra ev ağı kullanılabilir.")):
            (installed?T("Skipped. Existing network features stay available to all apps.","Übersprungen. Die vorhandenen Heimnetzfunktionen bleiben für alle Apps verfügbar.","Atlandı. Yüklü ağ bileşeni tüm uygulamalar için korunur."):
             T("Without SharedSetup Network this PC has no home network features.","Ohne SharedSetup Network stehen auf diesem PC keine Heimnetzfunktionen zur Verfügung.","SharedSetup Network olmadan ev ağı özellikleri kullanılamaz."));
    }
    internal void Exercise(){
        Show();
        foreach(int idx in new[]{0,1,2,0}){
            language.SelectedIndex=idx;
            HomePage();
            Application.DoEvents();
            Safe.Check(footer.Controls.Count>=4 && folder.Text.Length>0);
            string previousFolder=folder.Text;
            bool previousPath=path.Checked;
            folder.Text=PathBudget.Short(pkg.App);
            Safe.Check(budgetHint.Text.Contains("/8191")&&Path.IsPathFullyQualified(folder.Text));
            folder.Text=Path.Combine(folder.Text,new string('d',130),new string('e',130));
            Safe.Check(budgetHint.ForeColor==Color.Gold);
            path.Checked=!previousPath;
            folder.Text=previousFolder;
            path.Checked=previousPath;
            if(Network.Ids.Contains(pkg.App.Id)){
                Safe.Check(networkChoice.Checked && networkChoice.Parent!=null && networkHint.Text.Length>0);
                networkChoice.Checked=false;
                Safe.Check(networkHint.ForeColor==Color.DarkOrange);
                networkChoice.Checked=true;
            }
            Catalog();
            action="install";
            Review();
            Safe.Check(notice.Text.Length>0);
            HomePage();
        }
        Close();
    }
    void ResetHome(){
        var registered=engine.State;
        switching=SuiteInstall.Switching(pkg.App,registered);
        prior=switching?null:registered;
        if(Dedicated)legacy=null;
        folder.ReadOnly=switching;
        folder.Text=prior?.Root??PathMaintenance.Destination(pkg);
        networkChoice.Checked=true;
        desktop.Checked=registered?.Desktop??true;
        menu.Checked=registered?.Menu??true;
        path.Checked=registered?.PathAdded??true;
        agree.Checked=false;
        clear.Checked=false;
        HomePage();
    }
    void BeginPage(Action render){
        show=render;
        page.Controls.Clear();
        footer.Controls.Clear();
        menu.Text=T("Start menu","Startmenü","Başlat menüsü");
        agree.Text=T("I accept the required terms","Ich akzeptiere die erforderlichen Bedingungen","Gerekli koşulları kabul ediyorum");
        clear.Text=T("Remove managed files and keep personal data","Programmdateien entfernen und persönliche Daten behalten","Programı kaldır ve verilerimi koru");
    }
    Button Btn(string label,Action click,bool primary=false,bool enabled=true){
        var b=new Button{Text=label,AutoSize=true,Height=39,Padding=new Padding(7,3,7,3),
            FlatStyle=FlatStyle.Flat,BackColor=primary?Color.Aquamarine:Color.FromArgb(32,50,54),
            ForeColor=primary?Color.Black:Color.White,Enabled=enabled};
        b.Click+=(_,_)=>{try{click();}catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}};
        return b;
    }
    void Back(Action click)=>footer.Controls.Add(Btn(T("Back","Zurück","Geri"),click));
    FlowLayoutPanel Stack(){
        var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoScroll=true,Padding=new Padding(0,4,0,0)};
        page.Controls.Add(panel);
        return panel;
    }
    Label Line(string value)=>new(){Text=value,AutoSize=true,MinimumSize=new Size(665,35),MaximumSize=new Size(685,0)};
    readonly Label budgetHint=new(){AutoSize=true,MinimumSize=new Size(650,26),MaximumSize=new Size(680,0)};
    void UpdateBudget(){
        try{
            string dest=folder.Text.Trim();
            if(!Path.IsPathFullyQualified(dest))throw new ArgumentException();
            dest=Path.GetFullPath(dest);
            string bin=Path.GetDirectoryName(Path.GetFullPath(Path.Combine(dest,pkg.App.Entry)))!;
            string machine=PathBudget.Machine,user=PathBudget.User;
            if(prior?.PathAdded==true){
                var oldBin=Path.GetDirectoryName(Path.Combine(prior.Root,prior.Bundle.App.Entry));
                var entries=user.Split(';');
                if(entries.Count(s=>Safe.Eq.Equals(s,oldBin))==1)
                    user=string.Join(';',entries.Where(s=>!Safe.Eq.Equals(s,oldBin)));
            }
            if(path.Checked&&!PathBudget.Present(machine,user,bin))user=PathBudget.Join(user,bin);
            int chars=PathBudget.Count(machine,user),longest=PathBudget.Longest(dest,pkg.Info.Files.Keys);
            string note=$"PATH {chars}/{PathBudget.Limit}  ·  "+T("Longest file path","Längster Dateipfad","En uzun dosya yolu")+$" {longest}";
            bool warn=PathBudget.Warn(chars)||longest>=PathBudget.LegacyFileLimit;
            budgetHint.ForeColor=warn?Color.Gold:Color.Aquamarine;
            if(PathBudget.Warn(chars))note+="\n"+T("Low cmd.exe reserve for builds. Use a short path or disable PATH.","Wenig Platz für Builds in cmd.exe. Kurzen Pfad wählen oder PATH abwählen.","Derleme için az yer var. Kısa yol seçin veya PATH seçimini kaldırın.");
            if(longest>=PathBudget.LegacyFileLimit)note+="\n"+T("Legacy tools may need shorter file paths.","Ältere Tools brauchen eventuell kürzere Dateipfade.","Eski araçlar daha kısa dosya yolları gerektirebilir.");
            budgetHint.Text=note;
        }catch(Exception e) when(e is ArgumentException or IOException or NotSupportedException){
            budgetHint.Text=T("Choose an absolute path.","Vollständigen Pfad wählen.","Mutlak yol seçin.");
        }
    }
    void HomePage(){
        BeginPage(HomePage);
        var panel=Stack();
        var p=panel.Controls;
        void EndRow()=>panel.SetFlowBreak(p[p.Count-1]!,true);
        if(File.Exists(Network.FileAt("pair.json"))){p.Add(Btn(T("PCs · tasks and startup","PCs · Aufgaben und Autostart","PC · görevler ve başlangıç"),()=>{using var hub=new NetworkDialog(pkg.App.Id,lang);hub.ShowDialog(this);}));EndRow();}
        p.Add(Line(engine.Interrupted?T("Recovery required","Rücknahme erforderlich","Kurtarma gerekli"):
            prior==null?T("New installation","Neuinstallation","Yeni kurulum"):
            T("Installed","Installiert","Kurulu")+"  "+prior.Bundle.App.Version));
        EndRow();
        if(prior!=null){p.Add(Line(prior.Root));EndRow();}
        if(switching&&!engine.Interrupted){
            p.Add(Line(T("Old files remain untouched. Only the registration and selected shortcuts switch.",
                "Alte Dateien bleiben erhalten. Die Registrierung und gewählte Verknüpfungen wechseln.",
                "Eski dosyalar korunur. Kayıt ve seçili kısayollar yeni klasöre yöneltilir.")));
            EndRow();
            var import=new CheckBox{AutoSize=true,Checked=legacy!=null,Text=T(
                @"Copy settings from C:\AI (optional)",@"Einstellungen aus C:\AI kopieren (optional)",
                @"C:\AI ayarlarını kopyala (isteğe bağlı)")};
            import.CheckedChanged+=(_,_)=>legacy=import.Checked?SuiteInstall.SharedRoot:null;
            p.Add(import);EndRow();
        }else if(!engine.Interrupted){
            var known=LegacyData.Discover(pkg.App).FirstOrDefault(d=>!Safe.Eq.Equals(d,prior?.Root));
            var sourceLabel=Line(legacy!=null?"✓ "+legacy:known!=null?T("Detected, not selected","Erkannt, nicht ausgewählt","Bulundu, seçilmedi")+" · "+known:T("Optional local profile source","Optionale lokale Profilquelle","İsteğe bağlı yerel profil kaynağı"));
            p.Add(sourceLabel);EndRow();
            p.Add(Btn(T("Import settings…","Einstellungen übernehmen…","Ayarları al…"),()=>{
                using var dlg=new FolderBrowserDialog{SelectedPath=legacy??known??""};
                if(dlg.ShowDialog()!=DialogResult.OK)return;
                Safe.Check(LegacyData.Match(pkg.App,dlg.SelectedPath)!=null,"Unknown legacy layout");
                legacy=Safe.Root(dlg.SelectedPath);
                sourceLabel.Text="✓ "+legacy;
                if(prior==null && Safe.Eq.Equals(folder.Text,legacy))folder.Text=legacy+"-new";
            }));
            p.Add(Btn(T("Clear source","Quelle abwählen","Kaynağı kaldır"),()=>{legacy=null;sourceLabel.Text="—";}));
            EndRow();
        }
        p.Add(Line(prior==null?T("Destination","Zielordner","Hedef klasör"):
            T("New location for move only","Neuer Zielordner für den Umzug","Yalnızca taşıma hedefi")));
        EndRow();
        p.Add(folder);
        if(!switching)p.Add(Btn(T("Browse…","Durchsuchen…","Gözat…"),()=>{
            using var dlg=new FolderBrowserDialog{InitialDirectory=folder.Text};
            if(dlg.ShowDialog()==DialogResult.OK)folder.Text=dlg.SelectedPath;
        }));
        if(!switching)p.Add(Btn(T("Default folder","Standardordner","Varsayılan klasör"),()=>folder.Text=pkg.App.Default));
        if(!Dedicated)p.Add(Btn(T("Short path","Kurzer Pfad","Kısa yol"),()=>folder.Text=PathBudget.Short(pkg.App)));
        EndRow();
        UpdateBudget();
        p.Add(budgetHint);
        EndRow();
        p.Add(Line(T("Shortcuts and user environment","Verknüpfungen und Benutzerumgebung","Kısayollar ve kullanıcı ortamı")));
        EndRow();
        p.AddRange([desktop,menu,path]);
        if(Network.Ids.Contains(pkg.App.Id)){
            EndRow();
            networkChoice.Text="SharedSetup Network · "+T("Home network","Heimnetz","Ev ağı");
            NetworkHint();
            p.Add(networkChoice);
            EndRow();
            p.Add(networkHint);
        }
        EndRow();
        bool available=!switching||SuiteInstall.Available(pkg.App.Default);
        if(!available)p.Add(Line(T("Installation blocked. The destination must be empty and accessible.",
            "Installation gesperrt. Das Ziel muss leer und zugänglich sein.",
            "Kurulum engellendi. Hedef boş ve erişilebilir olmalıdır.")));
        if(!switching)p.Add(Line(T("Update and repair use the registered location. Choose a destination for install or move.",
            "Update und Reparatur verwenden den registrierten Ort. Wähle das Ziel für Installation oder Umzug.",
            "Güncelleme ve onarım kayıtlı konumu kullanır. Kurulum veya taşıma hedefini seçin.")));
        footer.Controls.Add(Btn(T("Programs and runtimes","Programme und Laufzeiten","Programlar ve çalışma zamanları"),Catalog));
        bool exists=prior!=null;
        if(switching)footer.Controls.Add(Btn(T("Refresh","Aktualisieren","Yenile"),ResetHome));
        if(!exists&&!switching)footer.Controls.Add(Btn(T("Verify existing folder","Installation zuordnen","Kurulumu doğrula"),()=>Start("adopt")));
        bool same=exists&&engine.SameBuild;
        if(!exists && !switching && pkg.Info.Baselines is {Length:>0})
            footer.Controls.Add(Btn(T("Upgrade old folder","Altbestand aktualisieren","Eski sürümü güncelle"),()=>Start("update")));
        void Start(string verb){action=verb;agree.Checked=false;clear.Checked=false;Review();}
        footer.Controls.Add(!exists?Btn(T("Install","Installieren","Yükle"),()=>Start("install"),true,available&&!engine.Interrupted):
            same?Btn(T("Repair","Reparieren","Onar"),()=>Start("repair"),true):
            Btn(T("Update","Aktualisieren","Güncelle"),()=>Start("update"),true));
        if(exists){
            footer.Controls.Add(Btn(T("Move","Umziehen","Taşı"),()=>Start("move"),false,prior?.Bundle.App.AllowMove==true));
            footer.Controls.Add(Btn(T("Apply shortcuts / PATH","Links und PATH anwenden","Kısayollar ve PATH"),()=>Start("integrate"),false,exists));
            footer.Controls.Add(Btn(T("Uninstall…","Deinstallieren…","Kaldır…"),()=>Start("uninstall"),false,exists));
        }
        if(!switching&&engine.CanUndo||engine.Interrupted)
            footer.Controls.Add(Btn(T("Rollback","Zurücknehmen","Geri al"),()=>Start("rollback")));
        footer.Controls.Add(Btn(T("Close","Schließen","Kapat"),Close));
    }
    void Catalog(){
        BeginPage(Catalog);
        var list=Stack().Controls;
        Back(HomePage);
        list.Add(Line(pkg.App.Name+"  ·  "+pkg.App.Version+"  ·  "+pkg.Info.Files.Count+" "+T("files","Dateien","dosya")));
        var roles=PythonRoles.Roles(pkg.App.Id);
        list.Add(Btn(T("Dependencies & updates…","Abhängigkeiten und Updates…","Bağımlılıklar ve güncellemeler…"),()=>{using var inventory=new BuildInventory(lang,pkg.App.Id);inventory.ShowDialog(this);}));
        list.Add(Btn(T("Check Pythons…","Pythons prüfen…","Python ortamlarını denetle…"),()=>{
            using var dialog=new PythonPackages(lang);
            dialog.ShowDialog(this);
        }));
        if(roles.Length>0)list.Add(Btn(T("Python details…","Python-Details…","Python ayrıntıları…"),()=>{
            using var dialog=new MachineDialog(false,lang);
            dialog.ShowDialog(this);
        }));
        if(roles.Length>0)list.Add(Line(T("Machine Python approval","Python-Maschinenfreigabe","Python sistem onayı")+
            "  ·  "+PythonRoles.Status(pkg.App.Id)+"  ·  "+string.Join(", ",roles)+"\n"+
            T("Runtime test pending","Laufzeittest ausstehend","Çalışma zamanı testi bekleniyor")));
        list.Add(Line(T("Included","Enthalten","Dahil")+"   "+string.Join(", ",pkg.App.Licenses)));
        foreach(var dep in pkg.App.Components??[]){
            var location=Components.Locate(dep);
            bool found=File.Exists(location);
            bool verified=found&&Components.Matches(dep,location);
            string status=verified?T("Verified","Geprüft","Doğrulandı"):found?T("Incompatible","Inkompatibel","Uyumsuz"):T("Missing","Fehlt","Eksik");
            var row=Line((verified?"✓ ":"! ")+status+"  ·  "+dep.Id+"  "+dep.Version+"  ·  "+dep.Provider+"  ·  "+dep.Channel+
                "  ·  "+(dep.Required?T("Required","Pflicht","Gerekli"):T("Optional","Optional","İsteğe bağlı"))+"\n"+dep.Purpose+"\n"+location);
            row.ForeColor=verified?Color.Aquamarine:Color.LightSalmon;
            list.Add(row);
            list.Add(Btn(T("Select file","Datei auswählen","Dosya seç"),()=>{
                using var pick=new OpenFileDialog{FileName=dep.File};
                if(pick.ShowDialog()!=DialogResult.OK)return;
                if(!Components.Matches(dep,pick.FileName))throw new InvalidDataException("SHA-256");
                if(MessageBox.Show(this,dep.Id+" · "+T("Share path?","Pfad gemeinsam verwenden?","Konum paylaşılsın mı?")+"\n"+pick.FileName,
                    Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes){
                    Components.Register(dep,pick.FileName);
                    Catalog();
                }
            }));
            if(dep.Url!=null && !verified)list.Add(Btn(T("Review download","Download ansehen","İndirmeyi incele"),()=>DownloadPage(dep)));
        }
    }
    void DownloadPage(Dependency dep){
        BeginPage(()=>DownloadPage(dep));
        notice.Text=dep.Provider+" · "+dep.Id+" "+dep.Version+" · "+dep.Bytes+" B\n"+dep.Url+"\nSHA256 "+dep.Digest+"\n\n"+pkg.License(dep.License);
        page.Controls.Add(notice);
        Back(Catalog);
        var consent=new CheckBox{AutoSize=true,Text=agree.Text};
        footer.Controls.Add(consent);
        footer.Controls.Add(Btn(T("Download file","Datei laden","Dosyayı indir"),async ()=>{
            if(!consent.Checked)return;
            busy=true;
            language.Enabled=false;
            using var cancel=new CancellationTokenSource();
            footer.Controls.Clear();
            footer.Controls.Add(Btn(T("Cancel","Abbrechen","İptal"),cancel.Cancel));
            notice.Text=dep.File+" …";
            try {await Components.Download(dep,cancel.Token);}
            catch(Exception e){MessageBox.Show(this,e.Message,Text);}
            finally{busy=false;language.Enabled=true;Catalog();}
        },true));
    }
    Options Choice()=>new(action,prior==null||action is "install" or "move" or "adopt"?folder.Text:prior?.Root??pkg.App.Default,desktop.Checked,menu.Checked,path.Checked,action is "install" or "update" or "repair"?legacy:null,networkChoice.Checked);
    void Review(){
        BeginPage(Review);
        page.Controls.Add(notice);
        Back(HomePage);
        if(action=="uninstall"){
            notice.Text=T("Remove the program? Personal files and profiles stay on disk.","Programm entfernen? Persönliche Dateien und Profile bleiben erhalten.","Program kaldırılsın mı? Kişisel dosyalar ve profiller korunur.")+"\n"+prior!.Root;
            footer.Controls.Add(Btn(T("Next","Weiter","İleri"),Data));
        }else if(action is "install" or "update" or "repair" or "adopt"){
            notice.Text=string.Join("\n\n",pkg.App.Licenses.Select(f=>f+"\n\n"+pkg.License(f)));
            footer.Controls.Add(agree);
            footer.Controls.Add(Btn(T("Next","Weiter","İleri"),()=>{if(agree.Checked)Preview();},true));
        }else Preview();
    }
    void Data(){
        BeginPage(Data);
        var p=Stack().Controls;
        p.Add(Line(T("Data to keep","Daten behalten","Korunacak veriler")));
        p.Add(Line(string.Join("\n",prior!.Bundle.App.Preserve)));
        p.Add(clear);
        Back(Review);
        footer.Controls.Add(Btn(T("Next","Weiter","İleri"),()=>{if(clear.Checked)Preview();}));
    }
    async void Preview(){
        BeginPage(Preview);
        notice.Text=T("Checking files…","Dateien werden geprüft…","Dosyalar denetleniyor…");
        page.Controls.Add(notice);
        var choice=Choice();
        busy=true;
        language.Enabled=false;
        try{
            string plan=await Sta(()=>engine.Run(choice,false));
            string verb=action switch {
                "install"=>T("Install","Installieren","Yükle"),
                "update"=>T("Update","Aktualisieren","Güncelle"),
                "uninstall"=>T("Uninstall","Deinstallieren","Kaldır"),
                "repair"=>T("Repair","Reparieren","Onar"),
                "move"=>T("Move","Umziehen","Taşı"),
                "integrate"=>T("Repair shortcuts and PATH","Verknüpfungen und PATH reparieren","Kısayollar ve PATH"),
                "adopt"=>T("Register","Zuordnen","Kaydet"),
                _=>T("Rollback","Zurücknehmen","Geri al")
            };
            plan=verb+plan[plan.IndexOf(' ')..];
            if(action=="update"){
                plan+="\n\n"+T(
                    "Protected settings and profiles stay in place. Unknown program changes stop the update. Keep a backup of external data.",
                    "Einstellungen und Profile bleiben am bisherigen Ort. Unbekannte Programmänderungen stoppen das Update. Externe Daten separat sichern.",
                    "Ayarlar ve profiller yerinde korunur. Bilinmeyen program değişiklikleri güncellemeyi durdurur. Harici verileri ayrıca yedekleyin.");
            }
            notice.Text=(action=="uninstall"?T("Final warning. Remove program files?","Letzte Warnung. Programmdateien löschen?","Son uyarı. Program dosyaları silinsin mi?")+"\n":"")+plan;
            Back(HomePage);
            footer.Controls.Add(Btn(action=="uninstall"?T("Uninstall now","Jetzt deinstallieren","Şimdi kaldır"):T("Apply","Ausführen","Uygula"),async ()=>{
                if(action=="uninstall" && MessageBox.Show(this,notice.Text,Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                if(NetworkComponent.Applies(pkg.App.Id,action) && !choice.IncludeNetwork &&
                    MessageBox.Show(this,networkHint.Text+"\n\n"+T("Continue without setting up Network?","Ohne Netzwerkeinrichtung fortfahren?","Ağ kurulmadan devam edilsin mi?"),
                    "SharedSetup Network",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                busy=true;
                language.Enabled=false;
                footer.Enabled=false;
                notice.Text=T("Working…","Wird ausgeführt…","İşleniyor…");
                try{
                    if(!Dedicated&&PathMaintenance.Manage(choice)&&PathMaintenance.SystemPlan().Changes.Count>0&&
                       MessageBox.Show(this,T("Also clean the system PATH for all users? This needs administrator rights and has separate undo.",
                       "System-PATH für alle Benutzer mitbereinigen? Erfordert Administratorrechte und hat eine eigene Rücknahme.",
                       "Sistem PATH değeri tüm kullanıcılar için temizlensin mi? Yönetici izni gerekir. Ayrı geri alınır."),
                       Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes){
                        Safe.Check(await Task.Run(PathMaintenance.RequestSystem),"System PATH");
                    }
                    string done=await Sta(()=>engine.Run(choice,true));
                    MessageBox.Show(this,T("Completed","Abgeschlossen","Tamamlandı")+"\n"+done,Text);
                }catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}
                finally{busy=false;footer.Enabled=true;language.Enabled=true;ResetHome();}
            },action!="uninstall"));
        }catch(LegacyLayoutException) when(prior==null){
            notice.Text=T(@"Windows\web.config was preserved. Choose a new empty folder and use the matching profile launcher.",
                @"Windows\web.config bleibt erhalten. Wähle einen neuen leeren Ordner und verwende den passenden Profilstarter.",
                @"Windows\web.config korundu. Yeni bir boş klasör ve uygun profil başlatıcıyı seçin.");
            Back(HomePage);
            footer.Controls.Add(Btn(T("Choose empty folder","Leeren Ordner wählen","Boş klasör seç"),()=>{
                using var dlg=new FolderBrowserDialog();
                if(dlg.ShowDialog()!=DialogResult.OK)return;
                string dest=Safe.Root(dlg.SelectedPath);
                Safe.Check(!Directory.EnumerateFileSystemEntries(dest).Any(),T("Folder occupied","Ordner nicht leer","Klasör boş değil"));
                folder.Text=dest;
                agree.Checked=false;
                action="";
                HomePage();
            },true));
        }catch(Exception ex){notice.Text=ex.Message;Back(HomePage);}
        finally{busy=false;language.Enabled=true;}
    }
    static Task<string> Sta(Func<string> f){
        var result=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker=new Thread(()=>{try{result.SetResult(f());}catch(Exception ex){result.SetException(ex);}});
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return result.Task;
    }
}

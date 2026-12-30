using System.Text.Json;
using System.Globalization;

namespace SharedSetup;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        bool gui=args.Length==0;
        try{
            if(gui && Safe.Eq.Equals(Path.GetFileName(Package.Self),"SharedSetup.exe") && !Package.Packed()){
                ApplicationConfiguration.Initialize();
                using var overview=new MachineDialog(false);
                Application.Run(overview);
                return 0;
            }
            if(args is ["--python-packages" or "--python-packages-check"]){
                ApplicationConfiguration.Initialize();
                if(args[0]=="--python-packages-check"){
                    for(int i=0;i<3;i++){using var test=new PythonPackages(i);test.Exercise();}
                }else{using var window=new PythonPackages();Application.Run(window);}
                return 0;
            }
            if(args is ["--python-ui" or "--python-ui-check"]){
                ApplicationConfiguration.Initialize();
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
            if(gui){
                ApplicationConfiguration.Initialize();
                using var wizard=new Wizard(pkg,engine);
                Application.Run(wizard);
                return 0;
            }
            if(args is ["--ui-check"]){
                ApplicationConfiguration.Initialize();
                using var form=new Wizard(pkg,engine);
                form.Exercise();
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
            string folder=args.Length>2?args[2]:old?.Root??pkg.App.Default;
            var flags=args.Skip(3).ToArray();
            Safe.Check(flags.All(x=>x is "--confirm" or "--accept" or "--links" or "--desktop" or "--menu" or "--path" or "--no-desktop" or "--no-menu" or "--no-links" or "--no-path" or "--remove-program"));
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
                Toggle("menu",old?.Menu??true),Toggle("path",old?.PathAdded??true));
            string result=engine.Run(opt,execute);
            if(Environment.GetEnvironmentVariable("SHAREDSETUP_REPORT") is string report)
                File.WriteAllText(report,result);
            return 0;
        } catch(Exception ex){
            if(gui)MessageBox.Show(ex.Message,"SharedSetup v3",MessageBoxButtons.OK,MessageBoxIcon.Error);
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
    readonly TextBox folder=new(){Width=470};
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
    public Wizard(Package package,Engine service)
    {
        pkg=package;
        engine=service;
        Text=pkg.App.Name+" · SharedSetup v3";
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
        ResetHome();
    }
    internal void Exercise(){
        Show();
        foreach(int idx in new[]{0,1,2,0}){
            language.SelectedIndex=idx;
            HomePage();
            Application.DoEvents();
            Safe.Check(footer.Controls.Count>=4 && folder.Text.Length>0);
            Catalog();
            action="install";
            Review();
            Safe.Check(notice.Text.Length>0);
            HomePage();
        }
        Close();
    }
    void ResetHome(){
        prior=engine.State;
        folder.Text=prior?.Root??pkg.App.Default;
        desktop.Checked=prior?.Desktop??true;
        menu.Checked=prior?.Menu??true;
        path.Checked=prior?.PathAdded??true;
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
    void HomePage(){
        BeginPage(HomePage);
        var panel=Stack();
        var p=panel.Controls;
        void EndRow()=>panel.SetFlowBreak(p[p.Count-1]!,true);
        p.Add(Line(engine.Interrupted?T("Recovery required","Rücknahme erforderlich","Kurtarma gerekli"):
            prior==null?T("New installation","Neuinstallation","Yeni kurulum"):
            T("Installed","Installiert","Kurulu")+"  "+prior.Bundle.App.Version));
        EndRow();
        if(prior!=null){p.Add(Line(prior.Root));EndRow();}
        p.Add(Line(prior==null?T("Destination","Zielordner","Hedef klasör"):
            T("New location for move only","Neuer Zielordner für den Umzug","Yalnızca taşıma hedefi")));
        EndRow();
        p.Add(folder);
        p.Add(Btn(T("Browse…","Durchsuchen…","Gözat…"),()=>{
            using var dlg=new FolderBrowserDialog{InitialDirectory=folder.Text};
            if(dlg.ShowDialog()==DialogResult.OK)folder.Text=dlg.SelectedPath;
        }));
        p.Add(Btn(T("Default folder","Standardordner","Varsayılan klasör"),()=>folder.Text=pkg.App.Default));
        EndRow();
        p.Add(Line(T("Shortcuts and user environment","Verknüpfungen und Benutzerumgebung","Kısayollar ve kullanıcı ortamı")));
        EndRow();
        p.AddRange([desktop,menu,path]);
        EndRow();
        p.Add(Line(T("Update and repair use the registered location. Choose a destination for install or move.",
            "Update und Reparatur verwenden den registrierten Ort. Wähle das Ziel für Installation oder Umzug.",
            "Güncelleme ve onarım kayıtlı konumu kullanır. Kurulum veya taşıma hedefini seçin.")));
        footer.Controls.Add(Btn(T("Programs and runtimes","Programme und Laufzeiten","Programlar ve çalışma zamanları"),Catalog));
        bool exists=prior!=null;
        if(!exists)footer.Controls.Add(Btn(T("Verify existing folder","Installation zuordnen","Kurulumu doğrula"),()=>Start("adopt")));
        bool same=engine.SameBuild;
        if(!exists && pkg.Info.Baselines is {Length:>0})
            footer.Controls.Add(Btn(T("Upgrade old folder","Altbestand aktualisieren","Eski sürümü güncelle"),()=>Start("update")));
        void Start(string verb){action=verb;agree.Checked=false;clear.Checked=false;Review();}
        footer.Controls.Add(!exists?Btn(T("Install","Installieren","Yükle"),()=>Start("install"),true):
            same?Btn(T("Repair","Reparieren","Onar"),()=>Start("repair"),true):
            Btn(T("Update","Aktualisieren","Güncelle"),()=>Start("update"),true));
        if(exists){
            footer.Controls.Add(Btn(T("Move","Umziehen","Taşı"),()=>Start("move"),false,prior?.Bundle.App.AllowMove==true));
            footer.Controls.Add(Btn(T("Apply shortcuts / PATH","Links und PATH anwenden","Kısayollar ve PATH"),()=>Start("integrate"),false,exists));
            footer.Controls.Add(Btn(T("Uninstall…","Deinstallieren…","Kaldır…"),()=>Start("uninstall"),false,exists));
        }
        if(engine.CanUndo||engine.Interrupted)
            footer.Controls.Add(Btn(T("Rollback","Zurücknehmen","Geri al"),()=>Start("rollback")));
        footer.Controls.Add(Btn(T("Close","Schließen","Kapat"),Close));
    }
    void Catalog(){
        BeginPage(Catalog);
        var list=Stack().Controls;
        Back(HomePage);
        list.Add(Line(pkg.App.Name+"  ·  "+pkg.App.Version+"  ·  "+pkg.Info.Files.Count+" "+T("files","Dateien","dosya")));
        var roles=PythonRoles.Roles(pkg.App.Id);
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
    Options Choice()=>new(action,prior==null||action is "install" or "move" or "adopt"?folder.Text:prior?.Root??pkg.App.Default,desktop.Checked,menu.Checked,path.Checked);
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
                busy=true;
                language.Enabled=false;
                footer.Enabled=false;
                notice.Text=T("Working…","Wird ausgeführt…","İşleniyor…");
                try{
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

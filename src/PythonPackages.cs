using System.Diagnostics;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SharedSetup;

sealed class PythonPackages : Form
{
    const string CatalogUrl = "https://raw.githubusercontent.com/oktay-du/SharedSetup/main/automation/python-catalog.json";
    static readonly string[] Keys = ["base","comfy","studio","training","voice","musubi","invoke"];
    static readonly string[] Titles = ["Windows Python 3.14.11","ComfyUI Desktop","Unsloth Studio","Unsloth Training","Locally Uncensored Voice","Locally Uncensored Musubi","InvokeAI"];
    static readonly string?[] Hosts = ["Python.Python.3.14","Comfy.ComfyUI-Desktop","UnslothAI.Unsloth",null,null,null,null];
    readonly ComboBox profile = new(){Width=240,DropDownStyle=ComboBoxStyle.DropDownList};
    readonly ComboBox path = new(){Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList};
    readonly TextBox output = new(){Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,WordWrap=false,
        BackColor=Color.FromArgb(17,35,38),ForeColor=Color.WhiteSmoke,Font=new Font("Consolas",10)};
    readonly FlowLayoutPanel top = new(){Dock=DockStyle.Top,Height=54,AutoScroll=true};
    readonly FlowLayoutPanel bottom = new(){Dock=DockStyle.Bottom,Height=60,AutoScroll=true};
    readonly Button apply, install;
    readonly int lang;
    string plan="", payload="";
    bool busy;
    int Index=>profile.SelectedIndex;
    string T(string en,string de,string tr)=>lang switch{1=>de,2=>tr,_=>en};
    static string Read(string name){
        using var s=typeof(PythonPackages).Assembly.GetManifestResourceStream(name) ?? throw new InvalidDataException(name);
        using var r=new StreamReader(s);
        return r.ReadToEnd();
    }
    static string Local=>Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static string Home=>Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static string Programs=>Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    static IEnumerable<string> Folders(string root,string filter="*"){
        try{return Directory.GetDirectories(root,filter);}catch(IOException){return [];}catch(UnauthorizedAccessException){return [];}
    }
    static IEnumerable<string> Find(int index){
        switch(index){
            case 0:
                yield return Path.Combine(Programs,@"Python314\python.exe");
                yield return Path.Combine(Local,@"Programs\Python\Python314\python.exe");
                break;
            case 1:
                foreach(var folder in Folders(Path.Combine(Home,"ComfyUI-Installs")).Append(Home).Append(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)))
                    yield return Path.Combine(folder,@"ComfyUI\.venv\Scripts\python.exe");
                break;
            case 2:yield return Path.Combine(Home,@".unsloth\studio\unsloth_studio\Scripts\python.exe");break;
            case 3:
                foreach(var folder in Folders(Path.Combine(Programs,"Python314-Setup"),"Unsloth-*"))
                    yield return Path.Combine(folder,@"Scripts\python.exe");
                break;
            case 4:yield return Path.Combine(Local,@"lu-labs\voice\venv\Scripts\python.exe");break;
            case 5:yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                @"com.purpledoubled.locally-uncensored\musubi\venv\Scripts\python.exe");break;
            case 6:yield return Path.Combine(Home,@"Invoke\.venv\Scripts\python.exe");break;
        }
    }
    Button Add(FlowLayoutPanel row,string label,Func<Task> run){
        var b=new Button{Text=label,AutoSize=true,ForeColor=Color.Black,BackColor=Color.WhiteSmoke,Padding=new Padding(5)};
        row.Controls.Add(b);
        b.Click+=async (_,_)=>{
            if(busy)return;
            busy=true;
            top.Enabled=bottom.Enabled=path.Enabled=false;
            try{await run();}
            catch(Exception e){InvalidatePlan();output.Text="STOP · "+e.Message;}
            finally{busy=false;top.Enabled=bottom.Enabled=path.Enabled=true;}
        };
        return b;
    }
    public PythonPackages(int? language=null){
        lang=language??System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch{"de"=>1,"tr"=>2,_=>0};
        Text="SharedSetup · "+T("Check Pythons","Pythons prüfen","Python ortamlarını denetle");
        BackColor=Color.FromArgb(13,26,28);
        Font=new Font("Segoe UI",10);
        Padding=new Padding(16);
        MinimumSize=new Size(740,430);ClientSize=new Size(925,510);
        StartPosition=FormStartPosition.CenterScreen;
        var bar=new Panel{Dock=DockStyle.Top,Height=42};
        bar.Controls.Add(path);
        Controls.AddRange([output,bar,top,bottom]);
        profile.Items.AddRange(Titles);
        top.Controls.Add(profile);
        install=Add(top,T("Install host…","App installieren…","Uygulamayı yükle…"),Install);
        Add(top,T("Detect again","Neu suchen","Tekrar ara"),()=>{Detect();return Task.CompletedTask;});
        Add(top,T("Select python.exe…","python.exe wählen…","python.exe seç…"),()=>{
            using var picker=new OpenFileDialog{Filter="Python|python.exe",CheckFileExists=true};
            if(picker.ShowDialog(this)==DialogResult.OK){
                if(!path.Items.Contains(picker.FileName))path.Items.Add(picker.FileName);
                path.SelectedItem=picker.FileName;
            }
            return Task.CompletedTask;
        });
        Add(bottom,T("Compare with GitHub","Mit GitHub prüfen","GitHub ile karşılaştır"),()=>Run("check"));
        apply=Add(bottom,T("Apply pins…","Zusätze aktualisieren…","Ekleri güncelle…"),()=>Run("apply"));
        apply.BackColor=Color.Aquamarine;
        Add(bottom,T("Undo offline…","Offline zurücknehmen…","Çevrimdışı geri al…"),()=>Run("undo"));
        profile.SelectedIndexChanged+=(_,_)=>Detect();
        path.SelectedIndexChanged+=(_,_)=>ResetView();
        profile.SelectedIndex=0;
        FormClosing+=(_,e)=>{if(busy && e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
    }
    void InvalidatePlan(){plan=payload="";apply.Enabled=false;}
    void ResetView(){
        InvalidatePlan();
        output.Text=T("1  Install and open the host first. Close it before changes.\r\n2  Select its original interpreter and compare pins.\r\n3  Apply optional packages. Host versions are preserved.",
            "1  App zuerst installieren und einmal öffnen. Vor Änderungen schließen.\r\n2  Original-Python der App auswählen und Pins vergleichen.\r\n3  Fehlende Zusätze ergänzen. App-Pakete bleiben erhalten.",
            "1  Önce uygulamayı kurup açın. Değişiklikten önce kapatın.\r\n2  Kendi Python dosyasını seçip karşılaştırın.\r\n3  Eksik ekleri kurun. Uygulama paketleri korunur.");
        if(path.SelectedIndex<0)output.AppendText("\r\n\r\n"+T("Choose the original python.exe.","Bitte die originale python.exe wählen.","Özgün python.exe dosyasını seçin."));
    }
    void Detect(){
        path.Items.Clear();
        foreach(var p in Find(Index).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase))path.Items.Add(p);
        if(path.Items.Count==1)path.SelectedIndex=0;
        install.Enabled=Hosts[Index]!=null && path.Items.Count==0;
        ResetView();
    }
    static void NormalUser(){
        using var id=WindowsIdentity.GetCurrent();
        if(new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator))
            throw new InvalidOperationException("Run SharedSetup as a standard user.");
    }
    bool Ask(string text)=>MessageBox.Show(this,text,Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
    async Task Install(){
        NormalUser();
        if(Hosts[Index] is not string id || path.Items.Count!=0)return;
        if(!Ask(T("Install only if absent. For a custom location select python.exe instead.",
            "Nur bei fehlender App installieren. Bei eigenem Pfad zuerst python.exe wählen.",
            "Yalnızca eksikse kurun. Özel konum için python.exe seçin.")+"\n\nWinGet · "+id))return;
        var info=new ProcessStartInfo(Path.Combine(Local,@"Microsoft\WindowsApps\winget.exe")){UseShellExecute=false};
        foreach(var a in new[]{"install","--id",id,"--exact","--source","winget","--interactive","--no-upgrade"})info.ArgumentList.Add(a);
        if(Index==0){info.ArgumentList.Add("--version");info.ArgumentList.Add("3.14.11");}
        using var p=Process.Start(info)??throw new IOException("WinGet unavailable");
        await p.WaitForExitAsync();
        Detect();
        output.AppendText($"\r\nWinGet · {p.ExitCode}");
    }
    static async Task<string> Download(){
        using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(15),MaxResponseContentBufferSize=16000};
        var bytes=await http.GetByteArrayAsync(CatalogUrl);
        using var cat=JsonDocument.Parse(bytes);
        using var baseline=JsonDocument.Parse(Read("python-catalog.json"));
        if(cat.RootElement.GetProperty("revision").GetInt32()<baseline.RootElement.GetProperty("revision").GetInt32())
            throw new InvalidDataException("Stale catalog");
        return Convert.ToBase64String(bytes);
    }
    async Task Run(string action){
        NormalUser();
        if(path.SelectedItem is not string exe || !File.Exists(exe) || !Path.GetFileName(exe).Equals("python.exe",StringComparison.OrdinalIgnoreCase)
            || new Uri(exe).IsUnc || new DriveInfo(Path.GetPathRoot(exe)!).DriveType!=DriveType.Fixed)
            throw new InvalidDataException(T("Select a local python.exe","Lokale python.exe wählen","Yerel python.exe seçin"));
        string prompt=action switch{
            "apply"=>T("Apply the displayed package plan?","Angezeigten Paketplan anwenden?","Gösterilen plan uygulansın mı?"),
            "undo"=>T("Restore the previous layer offline?","Vorherigen Stand offline wiederherstellen?","Önceki ekler geri yüklensin mi?"),
            _=>T("Run this trusted Python and fetch the public pins?","Diesem Python vertrauen und öffentliche Pins abrufen?","Bu Python çalıştırılıp sürümler alınsın mı?")};
        if(!Ask(prompt+"\n\n"+Titles[Index]+"\n"+exe))return;
        output.Text=T("Checking…","Prüfung läuft…","Denetleniyor…");
        bool offline=false;
        if(action=="check"){
            InvalidatePlan();
            try{payload=await Download();}
            catch(Exception e) when(e is HttpRequestException or TaskCanceledException){
                payload=Convert.ToBase64String(Encoding.UTF8.GetBytes(Read("python-catalog.json")));
                offline=true;
            }
        }
        var info=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardInputEncoding=new UTF8Encoding(false),
            StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,WorkingDirectory=Environment.SystemDirectory};
        foreach(var a in new[]{"-E","-P","-B","-X","utf8","-",action,Keys[Index],payload,plan})info.ArgumentList.Add(a);
        using var p=Process.Start(info)??throw new IOException("Python unavailable");
        var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
        await p.StandardInput.WriteAsync(Read("python_extras.py"));
        p.StandardInput.Close();
        await p.WaitForExitAsync();
        string result=(await stdout).ReplaceLineEndings("\n");
        string errors=await stderr;
        var match=Regex.Match(result,@"\nPLAN=([0-9a-f]{64})\n?\z");
        output.Text=(offline?T("Offline · bundled pins, read only","Offline · mitgelieferte Pins, nur Anzeige","Çevrimdışı · salt okunur")+"\r\n":"")
            +(match.Success?result[..match.Index]:result).ReplaceLineEndings()+errors;
        if(action=="check" && !offline && p.ExitCode==0 && match.Success){
            plan=match.Groups[1].Value;
            apply.Enabled=true;
        }else InvalidatePlan();
    }
    internal void Exercise(){
        _=Read("python_extras.py");
        using var json=JsonDocument.Parse(Read("python-catalog.json"));
        foreach(var i in Enumerable.Range(0,Keys.Length)){
            profile.SelectedIndex=i;
            if(apply.Enabled || !json.RootElement.GetProperty("profiles").TryGetProperty(Keys[i],out _))
                throw new InvalidDataException("Python profile");
        }
    }
}

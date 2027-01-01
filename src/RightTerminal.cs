using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
namespace SharedSetup;

// A user-operated shell. The task journal, network agent and MCP never receive the input stream.
sealed class TerminalPane:UserControl
{
    readonly CheckBox admin=new(){Text="Admin",AutoSize=true,AutoCheck=false,Margin=new Padding(5,9,4,0)};
    readonly string local;
    readonly Action<string> audit;
    readonly bool child;
    readonly Queue<string> recent=new();
    int cursor;
    string draft="";
    string? marker;
    Process? elevation;
    EventWaitHandle? finish;
    bool switching;
    internal bool Busy=>writing||marker!=null||switching;
    internal bool Live=>proc!=null||elevation!=null;
    internal bool Protected=>Busy||elevation!=null||input.TextLength>0;
    internal string Title=>targets.SelectedIndex<=0?"…":targets.Text+" · "+(admin.Checked?"Admin":linux.Contains(targets.Text)?"SSH":shells.Text)+(Busy?" …":Live?" ●":"");
    internal event Action? Changed;
    internal event Action? ReturnRequested;
    readonly ComboBox targets=new(){Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Ziel-PC"};
    readonly ComboBox shells=new(){Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Shell"};
    readonly RichTextBox output=new(){Dock=DockStyle.Fill,ReadOnly=true,DetectUrls=false,BorderStyle=BorderStyle.None,Font=new Font("Consolas",10),WordWrap=true};
    readonly TextBox input=new(){Dock=DockStyle.Fill,Font=new Font("Consolas",11),Enabled=false,MaxLength=8192,AccessibleName="Eingabe",PlaceholderText="Befehl   ↵"};
    readonly Label state=new(){Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
    readonly Button connect,send;
    readonly Func<string,string,string,string> tr;
    readonly Dictionary<string,Func<string,ProcessStartInfo>> profiles=new(StringComparer.OrdinalIgnoreCase);
    readonly System.Windows.Forms.Timer flush=new(){Interval=82};
    readonly object gate=new();
    readonly StringBuilder backlog=new();
    Process? proc;
    int serial;
    bool writing;
    static readonly Regex escapes=new(@"\x1B(?:\[[0-?]*[ -/]*[@-~]|\][^\a]{0,800}\a)",RegexOptions.Compiled,TimeSpan.FromMilliseconds(100));
    internal TerminalPane(string name,Func<string,string,string,string> t,Action<string> record,bool elevated=false){
        local=name;audit=record;child=elevated;
        tr=t;
        Dock=DockStyle.Fill;Padding=new Padding(8,4,5,4);BackColor=MatrixSkin.Night;
        var body=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=7,ColumnCount=1,Padding=new Padding(4)};
        body.ColumnStyles.Add(new(SizeType.Percent,100));
        foreach(int n in new[]{46,36,43,35,0,43,38})body.RowStyles.Add(new(n==0?SizeType.Percent:SizeType.Absolute,n==0?100:n));
        Controls.Add(body);
        Button B(string text,Action click){
            var b=new Button{Text=text,AutoSize=true,MinimumSize=new Size(64,32),FlatStyle=FlatStyle.Flat};
            b.Click+=(_,_)=>click();
            return b;
        }
        admin.Checked=child;
        admin.Enabled=child;
        admin.Click+=(_,_)=>SwitchRole();
        var mode=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};
        mode.Controls.Add(admin);
        mode.Controls.Add(new Label{AutoSize=true,Margin=new Padding(5,10,0,0),Text=child?"UAC · Windows":t("Local PowerShell","Lokale PowerShell","Yerel PowerShell")});
        body.Controls.Add(mode,0,0);
        targets.Items.Add(t("Select PC …","PC wählen …","PC seç …"));targets.SelectedIndex=0;
        body.Controls.Add(targets,0,1);
        var strip=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1};
        strip.ColumnStyles.Add(new(SizeType.Percent,100));strip.ColumnStyles.Add(new(SizeType.AutoSize));
        shells.Items.AddRange(["PowerShell","CMD"]);shells.SelectedIndex=0;
        connect=B(t("Connect","Verbinden","Bağlan"),()=>{if(proc!=null)Disconnect();else Open();});
        strip.Controls.Add(shells,0,0);strip.Controls.Add(connect,1,0);body.Controls.Add(strip,0,2);
        body.Controls.Add(state,0,3);
        var console=new Panel{BackColor=MatrixSkin.Night,Padding=new Padding(6),Dock=DockStyle.Fill};
        body.Controls.Add(console,0,4);console.Controls.Add(output);

        var entry=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1};
        entry.ColumnStyles.Add(new(SizeType.Percent,100));entry.ColumnStyles.Add(new(SizeType.AutoSize));
        send=B("Enter",async()=>await Submit());send.MinimumSize=new Size(60,32);send.Enabled=false;
        entry.Controls.Add(input,0,0);entry.Controls.Add(send,1,0);body.Controls.Add(entry,0,5);
        var erase=B(t("Clear","Leeren","Temizle"),()=>{output.Clear();recent.Clear();cursor=0;draft="";});
        var bottom=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};
        bottom.Controls.Add(erase);
        bottom.Controls.Add(B(t("End session","Sitzung beenden","Oturumu kapat"),Disconnect));
        body.Controls.Add(bottom,0,6);
        targets.SelectedIndexChanged+=(_,_)=>{
            recent.Clear();cursor=0;draft="";input.Clear();output.Clear();
            connect.Enabled=targets.SelectedIndex>0;
            shells.Enabled=targets.SelectedIndex>0 && targets.Text!=linuxTarget(targets.Text);
            if(!shells.Enabled)shells.SelectedIndex=0;
            RefreshControls();
            state.Text=targets.SelectedIndex>0?targets.Text+"   /   "+t("Disconnected","Getrennt","Bağlı değil"):t("Select a PC before typing","Erst einen PC auswählen","Önce PC seçin");
        };
        connect.Enabled=false;
        state.Text=t("Select the target first","Zuerst Ziel-PC auswählen","Hedef bilgisayarı seçin");
        input.KeyDown+=async(_,e)=>{
            if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;await Submit();}
            else if(e.KeyCode is Keys.Up or Keys.Down){
                e.SuppressKeyPress=true;
                if(cursor==recent.Count)draft=input.Text;
                cursor=Math.Clamp(cursor+(e.KeyCode==Keys.Up?-1:1),0,recent.Count);
                input.Text=cursor==recent.Count?draft:recent.ElementAt(cursor);
                input.SelectionStart=input.TextLength;
            }
        };
        shells.SelectedIndexChanged+=(_,_)=>RefreshControls();
        admin.AccessibleDescription=t("Local PowerShell only. Windows requests permission.","Nur lokale PowerShell. Windows fragt nach der Berechtigung.","Yalnız yerel PowerShell. Windows izin ister.");
        flush.Tick+=(_,_)=>{Drain();CheckReturn();};
        flush.Start();
        RefreshControls();
    }
    void RefreshControls(){
        if(IsDisposed||Disposing)return;
        bool idle=!Busy && elevation==null;
        targets.Enabled=shells.Enabled=!child&&idle&&proc==null;
        shells.Enabled&=targets.SelectedIndex>0&&!linux.Contains(targets.Text);
        connect.Enabled=idle&&targets.SelectedIndex>0;
        input.Enabled=send.Enabled=proc!=null&&idle;
        admin.Enabled=!Busy && (child || elevation!=null || targets.Text==local && shells.Text=="PowerShell" && !RightTerminal.Elevated);
        Changed?.Invoke();
    }
    void Disconnect(){
        if(Busy||elevation!=null)return;
        if(proc==null)return;
        if(MessageBox.Show(this,tr("End this session?","Diese Sitzung beenden?","Oturum kapatılsın mı?"),Title,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)Stop();
    }
    void SwitchRole(){
        if(!admin.Enabled||Busy)return;
        if(input.TextLength>0){state.Text=tr("Submit or clear the line first","Eingabe erst senden oder leeren","Önce satırı temizleyin");return;}
        if(child){ReturnRequested?.Invoke();return;}
        if(elevation!=null){
            try{
                finish!.Set();switching=true;
                state.Text=tr("Waiting for admin shell to finish","Warte auf Ende der Admin-Sitzung","Yönetici oturumu bekleniyor");
                RefreshControls();
            }catch(Exception e){state.Text=e.Message;}
            return;
        }
        if(targets.Text!=local||shells.Text!="PowerShell"||RightTerminal.Elevated)return;
        switching=true;RefreshControls();
        try{
            var key=Guid.NewGuid();
            finish=new EventWaitHandle(false,EventResetMode.ManualReset,RightTerminal.EventName(key),out bool fresh);
            Safe.Check(fresh);
            var info=new ProcessStartInfo(Package.Self,"--admin-shell "+key.ToString("N")){
                UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory,ErrorDialog=false};
            var elevated=Process.Start(info)??throw new IOException("UAC");
            Stop();elevation=elevated;admin.Checked=true;
            audit("admin-window-open");
            state.Text=tr("Separate admin window","Eigenes Admin-Fenster","Ayrı yönetici penceresi");
        }catch(Exception e){finish?.Dispose();finish=null;state.Text=e.Message;}
        finally{switching=false;RefreshControls();}
    }
    void CheckReturn(){
        if(elevation==null)return;
        try{if(!elevation.HasExited)return;}
        catch(Exception e){state.Text=e.Message;return;}
        elevation.Dispose();elevation=null;finish?.Dispose();finish=null;
        audit("admin-window-end");
        admin.Checked=false;switching=false;
        RefreshControls();Open();
    }
    readonly HashSet<string> linux=new(StringComparer.OrdinalIgnoreCase);
    string linuxTarget(string n)=>linux.Contains(n)?n:"";
    internal void Register(string name,Func<string,ProcessStartInfo> profile,bool unix=false){
        if(!profiles.TryAdd(name,profile))return;
        if(unix)linux.Add(name);
        targets.Items.Add(name);
    }
    internal bool Pick(string name,string shell){
        if(Live||Busy){state.Text=tr("End the current session first","Zuerst laufende Sitzung beenden","Önce oturumu kapatın");return false;}
        if(!profiles.ContainsKey(name))return false;
        targets.SelectedItem=name;
        shells.SelectedItem=linux.Contains(name)?"PowerShell":shell;
        connect.Focus();
        return true;
    }
    internal void Open(){
        if(targets.SelectedIndex<=0 || Live||Busy)return;
        if(!child&&targets.Text==local&&RightTerminal.Elevated){
            state.Text=tr("Start the hub as standard user","Heimnetz ohne Admin starten","Normal kullanıcı olarak başlatın");return;
        }
        try{
            var info=profiles[targets.Text](shells.Text);
            info.UseShellExecute=false;info.CreateNoWindow=true;
            info.RedirectStandardInput=info.RedirectStandardOutput=info.RedirectStandardError=true;
            info.StandardInputEncoding=new UTF8Encoding(false);
            info.StandardOutputEncoding=info.StandardErrorEncoding=new UTF8Encoding(false);
            var active=new Process{StartInfo=info};
            try{active.Start();}catch{active.Dispose();throw;}
            proc=active;
            int id=++serial;
            input.Enabled=send.Enabled=true;targets.Enabled=shells.Enabled=false;
            connect.Text=tr("Disconnect","Trennen","Kes");
            state.Text=targets.Text+"   /   "+(linux.Contains(targets.Text)?"SSH":shells.Text);
            output.AppendText("\n── "+state.Text+" ──\n");
            audit("session-start");RefreshControls();
            input.Focus();
            _=Observe(active,id);
        }catch(Exception e){state.Text=e.Message;}
    }
    async Task Observe(Process p,int id){
        async Task Copy(StreamReader s){
            var buf=new char[3072];
            while(await s.ReadAsync(buf.AsMemory()).ConfigureAwait(false) is int n && n>0){
                lock(gate){
                    if(id!=serial)return;
                    backlog.Append(buf,0,n);
                    if(backlog.Length>140000)backlog.Remove(0,backlog.Length-105000);
                }
            }
        }
        try{
            await Task.WhenAll(Copy(p.StandardOutput),Copy(p.StandardError),p.WaitForExitAsync());
            if(!IsDisposed&&serial==id){Drain();Stop("Exit "+p.ExitCode);}
        }catch(Exception ex){if(!IsDisposed&&serial==id)Stop(ex.Message);}
    }
    void Drain(){
        string txt;
        lock(gate){if(backlog.Length==0)return;txt=backlog.ToString();backlog.Clear();}
        try{txt=escapes.Replace(txt,"");}catch(RegexMatchTimeoutException){txt=txt.Replace("\u001b","");}
        if(marker!=null){
            lock(gate){
                int posMarker=txt.IndexOf(marker,StringComparison.Ordinal);
                if(posMarker>=0){
                    txt=txt.Remove(posMarker,marker.Length);marker=null;
                    state.Text=Title;RefreshControls();
                    if(Visible&&FindForm()==Form.ActiveForm)input.Focus();
                }else{
                    int cut=Math.Min(marker.Length-1,txt.Length);
                    while(cut>0&&!txt.AsSpan(txt.Length-cut).SequenceEqual(marker.AsSpan(0,cut)))cut--;
                    if(cut>0){backlog.Insert(0,txt[^cut..]);txt=txt[..^cut];}
                }
            }
        }
        if(output.TextLength>230000){output.Select(0,output.TextLength-140000);output.SelectedText="";}
        bool tail=output.SelectionLength==0;
        int pos=output.SelectionStart,len=output.SelectionLength;
        output.AppendText(txt.Replace("\0",""));
        if(tail){output.SelectionStart=output.TextLength;output.ScrollToCaret();}else output.Select(pos,len);
    }
    async Task Submit(){
        if(proc==null||Busy||input.TextLength==0)return;
        var active=proc;
        string line=input.Text;
        if(line.IndexOfAny(['\n','\r','\0'])>=0)return;
        writing=true;
        bool track=targets.Text==local&&shells.Text=="PowerShell";
        if(track)marker="__SS_DONE_"+Guid.NewGuid().ToString("N")+"__";
        RefreshControls();
        try{
            input.Clear();
            if(recent.Count>=100)recent.Dequeue();
            recent.Enqueue(line);cursor=recent.Count;draft="";
            output.AppendText("\n"+targets.Text+" › "+line+"\n");

            if(track){
                state.Text=tr("Running …","Läuft …","Çalışıyor …");
                // One submitted line, one completion signal. A child process cannot read the signal from stdin.
                string literal=line.Replace("'","''").Replace("‘","‘‘").Replace("’","’’").Replace("‚","‚‚").Replace("‛","‛‛");
                await active.StandardInput.WriteLineAsync("try { . ([scriptblock]::Create('"+literal+"')) } finally { [Console]::WriteLine('"+marker+"') }");
            }else await active.StandardInput.WriteLineAsync(line);
            await active.StandardInput.FlushAsync();
        }catch(Exception e){if(active==proc)Stop(e.Message);}
        finally{writing=false;RefreshControls();}
    }
    void Stop()=>Stop(tr("Disconnected","Getrennt","Kesildi"));
    void Stop(string reason){
        var old=proc;proc=null;marker=null;if(old!=null)audit("session-end");
        lock(gate){serial++;backlog.Clear();}
        if(old!=null){
            try{old.StandardInput.Close();if(!old.HasExited)old.Kill(false);}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}catch(IOException){}
            old.Dispose();
        }
        if(IsDisposed||Disposing)return;
        state.Text=reason;
        connect.Text=tr("Connect","Verbinden","Bağlan");input.Clear();
        RefreshControls();
    }
    protected override void Dispose(bool disposing){if(disposing){flush.Dispose();Stop();elevation?.Dispose();finish?.Dispose();recent.Clear();}base.Dispose(disposing);}
    internal int RunningId=>proc?.Id??-1;
    internal async Task RunCheck(string target,int value=42){
        Safe.Check(!Live&&Pick(target,"PowerShell"));
        Open();Safe.Check(proc!=null);
        try{
            input.Text="Start-Sleep -Milliseconds 400";await Submit();
            await Task.Yield();
            Safe.Check(Busy&&!admin.Enabled&&!connect.Enabled);
            SwitchRole();Safe.Check(elevation==null);
            WaitIdle();
            input.Text="$value="+value;await Submit();WaitIdle();
            input.Text="if (";await Submit();WaitIdle();
            input.Text="Write-Output ('result=' + $value)";await Submit();
            var timer=Stopwatch.StartNew();
            while(!output.Text.Contains("result="+value) && timer.ElapsedMilliseconds<18000){Application.DoEvents();Thread.Sleep(60);Drain();}
            Safe.Check(output.Text.Contains("result="+value),"Console session failed");
            WaitIdle();
            Safe.Check(!targets.Enabled&&recent.Count==4&&admin.Enabled==!child,"Session state");
            Safe.Check(!output.Text.Contains("__SS_DONE_"));
            Safe.Check(!output.Text.Contains("result="+(value==42?83:42)),"Session output crossed tabs");
        }finally{Stop();}
    }

    void WaitIdle(){
        var sw=Stopwatch.StartNew();
        while(Busy&&sw.ElapsedMilliseconds<18000){Application.DoEvents();Thread.Sleep(30);Drain();}
        Safe.Check(!Busy&&Live,"PowerShell busy timeout");
    }
}

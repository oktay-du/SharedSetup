using System.Diagnostics;
using System.Security.Principal;
namespace SharedSetup;

sealed class RightTerminal:UserControl
{
    readonly Func<string,string,string,string> tr;
    readonly string local;
    readonly List<(string name,Func<string,ProcessStartInfo> profile,bool unix)> profiles=[];
    readonly TabControl tabs=new(){Dock=DockStyle.Fill,DrawMode=TabDrawMode.OwnerDrawFixed,ItemSize=new Size(110,32),SizeMode=TabSizeMode.Fixed};
    readonly TabPage jobs=new();
    readonly string window=Guid.NewGuid().ToString("N")[..10];
    readonly bool test=Environment.GetCommandLineArgs().Contains("--network-check");
    readonly Button close;
    int next;
    static readonly string logPath=Network.FileAt("console-events.log");
    internal static bool Elevated{
        get{using var user=WindowsIdentity.GetCurrent();return new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);}
    }
    void Record(string action,int id=0){
        if(test||Elevated)return;
        try{
            Safe.Root(Network.Dir);Safe.Plain(logPath);
            if(File.Exists(logPath)&&new FileInfo(logPath).Length>=512*1024){
                Safe.Plain(logPath+".1");File.Move(logPath,logPath+".1",true);
            }
            File.AppendAllText(logPath,$"{DateTimeOffset.UtcNow:O}  {window}  {id:D2}  {action}\n");
        }catch(Exception){/* Logging must never end a live session. */}
    }
    internal RightTerminal(ListBox log,Func<string,string,string,string> t,Action collapse,string name){
        tr=t;local=name;Dock=DockStyle.Fill;
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,Height=46,WrapContents=false,AutoScroll=true};
        Button B(string text,Action call){
            var b=new Button{Text=text,AutoSize=true,MinimumSize=new Size(38,33)};
            b.Click+=(_,_)=>call();bar.Controls.Add(b);return b;
        }
        B("+ Tab",()=>Add());
        close=B("× Tab",CloseCurrent);
        B(t("Log","Log","Günlük"),()=>{
            try{
                if(File.Exists(logPath))Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"notepad.exe")){ArgumentList={logPath}})?.Dispose();
            }catch(Exception e){MessageBox.Show(this,e.Message);}
        });
        B("→",collapse).AccessibleName=t("Collapse","Einklappen","Kapat");
        tabs.DrawItem+=(_,e)=>{
            if(e.Index<0||e.Index>=tabs.TabCount)return;
            bool active=e.Index==tabs.SelectedIndex;
            using var brush=new SolidBrush(active?MatrixSkin.Line:MatrixSkin.Night);
            e.Graphics.FillRectangle(brush,e.Bounds);
            TextRenderer.DrawText(e.Graphics,tabs.TabPages[e.Index].Text,Font,e.Bounds,
                active?MatrixSkin.Mint:MatrixSkin.Paper,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        };
        tabs.ShowToolTips=true;
        Controls.Add(tabs);Controls.Add(bar);
        jobs.Text=t("Jobs","Aufträge","İşler");jobs.Controls.Add(log);
        tabs.TabPages.Add(jobs);
        tabs.SelectedIndexChanged+=(_,_)=>{
            if(Disposing||IsDisposed)return;
            close.Enabled=Current!=null;
            if(tabs.SelectedTab?.Tag is int id)Record("selected",id);
        };
        Record("hub-start");Add();
    }
    TerminalPane? Current=>tabs.SelectedTab?.Controls.OfType<TerminalPane>().FirstOrDefault();
    IEnumerable<TerminalPane> Sessions=>tabs.TabPages.Cast<TabPage>().SelectMany(p=>p.Controls.OfType<TerminalPane>());
    TerminalPane Add(){
        int id=++next;
        var page=new TabPage{Tag=id};
        var pane=new TerminalPane(local,tr,action=>Record(action,id));
        void Caption(){
            if(page.IsDisposed||Disposing||IsDisposed)return;
            page.Text=id+" · "+pane.Title;page.ToolTipText=page.Text;
            if(Current==pane)close.Enabled=!pane.Busy;
            tabs.Invalidate();
        }
        foreach(var p in profiles)pane.Register(p.name,p.profile,p.unix);
        page.Controls.Add(pane);
        pane.Changed+=Caption;
        page.Disposed+=(_,_)=>Record("tab-end",id);
        Record("tab-open",id);
        tabs.TabPages.Insert(tabs.TabCount-1,page);tabs.SelectedTab=page;Caption();
        return pane;
    }
    void CloseCurrent(){
        if(Current is not {} current||current.Busy)return;
        if(current.Protected||current.Live){
            if(MessageBox.Show(this,tr("Close only this tab? An external admin window stays open.","Nur diesen Tab schließen? Ein separates Admin-Fenster bleibt geöffnet.","Yalnız bu sekmeyi kapat? Yönetici penceresi açık kalır."),
                current.Title,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        }
        Remove(current);
    }
    void Remove(TerminalPane pane){
        var page=(TabPage)pane.Parent!;
        int n=tabs.TabPages.IndexOf(page);
        tabs.TabPages.Remove(page);page.Dispose();
        if(tabs.TabCount==1)Add();else tabs.SelectedIndex=Math.Clamp(n,0,tabs.TabCount-2);
    }
    internal bool CanExit(){
        if(Sessions.Any(s=>s.Busy)){
            MessageBox.Show(this,tr("A command is still running.","Ein Befehl läuft noch. Warte auf das Ende.","Bir komut hâlâ çalışıyor."));return false;
        }
        return !Sessions.Any(s=>s.Live||s.Protected)||MessageBox.Show(this,
            tr("Close all tabs? Separate admin windows stay open.","Alle Tabs beenden? Separate Admin-Fenster bleiben geöffnet.","Tüm sekmeler kapatılsın mı? Yönetici pencereleri açık kalır."),
            "SharedSetup",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
    }
    protected override void Dispose(bool disposing){
        bool first=disposing&&!IsDisposed&&!Disposing;
        base.Dispose(disposing);
        if(first)Record("hub-end");
    }
    internal void Register(string name,Func<string,ProcessStartInfo> profile,bool unix=false){
        profiles.Add((name,profile,unix));
        foreach(var pane in Sessions)pane.Register(name,profile,unix);
    }
    internal bool Pick(string name,string shell){
        var pane=Current;
        if(pane==null||pane.Live||pane.Protected)pane=Add();
        return pane.Pick(name,shell);
    }
    internal async Task CheckInput(string target){
        var first=Current!;
        var pending=first.RunCheck(target);
        var second=Add();
        Safe.Check(Current==second&&first.Live&&Sessions.Count()==2,"Tab isolation");
        var sibling=second.RunCheck(target,83);
        Safe.Check(first.RunningId>0&&second.RunningId>0&&first.RunningId!=second.RunningId,"Separate process IDs");
        await sibling;
        await pending;
        Remove(second);Safe.Check(Current==first&&!first.IsDisposed,"Sibling tab lost");
    }
    internal static string EventName(Guid key)=>@"Local\SharedSetup-Return-"+key.ToString("N");
    internal static ProcessStartInfo LocalShell(string mode){
        if(mode=="CMD")return new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cmd.exe"),"/d /q /k chcp 65001");
        var info=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"PowerShell","7","pwsh.exe"));
        if(!File.Exists(info.FileName))info.FileName=Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe");
        info.WorkingDirectory=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach(string part in new[]{"-NoLogo","-NoProfile","-NonInteractive","-Command","-"})info.ArgumentList.Add(part);
        return info;
    }
    // A one-way request to leave, never a command or a data pipe into the elevated process.
    internal static int AdminWindow(Guid key){
        if(!Elevated)return 5;
        using var request=EventWaitHandle.OpenExisting(EventName(key));
        using var form=new Form{Text="SharedSetup   /   PowerShell   ·   Administrator",MinimumSize=new Size(485,490),Size=new Size(835,645),StartPosition=FormStartPosition.CenterScreen,Font=new Font("Segoe UI",10)};
        string T(string en,string de,string tr)=>System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch{"de"=>de,"tr"=>tr,_=>en};
        var pane=new TerminalPane(Environment.MachineName,T,_=>{},true);
        form.Controls.Add(pane);
        pane.Register(Environment.MachineName,LocalShell);
        pane.Pick(Environment.MachineName,"PowerShell");
        using var timer=new System.Windows.Forms.Timer{Interval=250};
        timer.Tick+=(_,_)=>{
            if(!request.WaitOne(0))return;
            if(pane.Protected){form.Text="Administrator · "+T("Finish command to return","Zum Wechsel Befehl beenden","Önce komutu bitirin");return;}
            timer.Stop();form.Close();
        };
        pane.ReturnRequested+=()=>form.Close();
        form.FormClosing+=(_,e)=>{if(e.CloseReason==CloseReason.UserClosing&&pane.Protected)e.Cancel=true;};
        form.Shown+=(_,_)=>{pane.Open();timer.Start();};
        Application.Run(form);return 0;
    }
}

using System.Diagnostics;
using System.Text.RegularExpressions;
namespace SharedSetup;

// Each client uses Windows credentials and its own RDP session. Only preferences go to disk.
sealed class RdpSurface:AxHost
{
    internal const string ClassId="A3BC03A0-041D-42E3-AD22-882B7865C9C5";
    internal RdpSurface():base(ClassId){Dock=DockStyle.Fill;}
    dynamic Client=>GetOcx()!;
    internal int SessionState=>(int)Client.Connected;
    internal void Join(string host,bool open=true){
        Safe.Check(Regex.IsMatch(host,@"\A[a-zA-Z0-9][a-zA-Z0-9.-]{0,200}\z"),"RDP host");
        dynamic c=Client;
        c.Server=host;
        c.DesktopWidth=1366;c.DesktopHeight=768;c.ColorDepth=32;
        dynamic adv=c.AdvancedSettings9;
        adv.EnableCredSspSupport=true;
        adv.AuthenticationLevel=1;
        adv.SmartSizing=true;
        adv.RedirectDrives=false;
        adv.RedirectClipboard=false;
        adv.RedirectPrinters=false;
        adv.RedirectSmartCards=false;
        if(open)c.Connect();
    }
    internal void DetachSession(){if(SessionState!=0)Client.Disconnect();}
    internal void RaiseDesktop(){Client.FullScreen=true;}
}
sealed class NodeView : Panel
{
    readonly Label message=new(){Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,ForeColor=MatrixSkin.Soft,BackColor=MatrixSkin.Night};
    readonly Panel viewport=new(){Dock=DockStyle.Fill,Padding=new Padding(1)};
    readonly Button eye;
    readonly Button expand;
    readonly string target;
    readonly string key;
    readonly Form dialog;
    readonly Func<string,string,string,string> translate;
    readonly Action<string> report;
    readonly Action fallback;
    RdpSurface? client;
    bool enabled;
    bool attempted;
    internal string NodeName{get;}
    bool displayed=true;
    internal void Display(bool show){
        displayed=show;Visible=show;
        if(!show){Release();attempted=false;}
    }
    internal readonly Button Heading;
    static readonly Color ink=MatrixSkin.Surface;
    static readonly Color mint=Color.FromArgb(63,225,182);
    static string Pref(string key)=>"rdp-"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)))+".json";
    internal static void Forget(string host)=>Network.Save(Pref(host+"|"+host),new[]{false});
    internal static bool Wanted(string key)=>Network.Read<bool[]>(Pref(key)) is [true];
    public NodeView(Form owner,string name,string address,Action select,Action open,Action<string> info,Func<string,string,string,string> t,ToolTip tips,bool test){
        NodeName=name;dialog=owner;target=address;key=name+"|"+address;report=info;fallback=open;translate=t;
        Width=310;Height=185;BackColor=MatrixSkin.Surface;Padding=new Padding(8,3,8,7);Margin=new Padding(0,0,10,0);
        var bar=new Panel{Dock=DockStyle.Top,Height=37};
        Button Icon(string glyph,string label){
            var b=new Button{Dock=DockStyle.Right,Width=40,Text=glyph,FlatStyle=FlatStyle.Flat,ForeColor=MatrixSkin.Mint,Font=new Font("Segoe MDL2 Assets",13),AccessibleName=label};
            b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=Color.FromArgb(22,79,58);
            tips.SetToolTip(b,label);return b;
        }
        eye=Icon("\uE7B3",t("Toggle live RDP","Live-RDP ein / aus","Canlı RDP"));
        expand=Icon("\uE740",t("Open desktop","Desktop maximieren","Masaüstünü aç"));
        var title=new Button{Text=name,Dock=DockStyle.Fill,AutoEllipsis=true,FlatStyle=FlatStyle.Flat,ForeColor=Color.White,TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Segoe UI Semibold",11)};
        title.FlatAppearance.BorderSize=0;title.Click+=(_,_)=>select();
        bar.Controls.AddRange([title,eye,expand]);
        Heading=new Button{Dock=DockStyle.Bottom,Height=47,FlatStyle=FlatStyle.Flat,Font=new Font("Segoe UI",8.7f),TextAlign=ContentAlignment.MiddleLeft,BackColor=ink,ForeColor=mint};
        Heading.FlatAppearance.BorderSize=0;Heading.Click+=(_,_)=>select();
        viewport.Controls.Add(message);message.Click+=(_,_)=>select();
        Controls.AddRange([viewport,Heading,bar]);
        eye.Enabled=expand.Enabled=address.Length>0;
        eye.Click+=(_,_)=>{
            try{
                if(!enabled && MessageBox.Show(owner,name+" · "+t("Connect via RDP now and on reopening? Windows may lock the target screen.",
                    "RDP jetzt und beim nächsten Öffnen verbinden? Windows kann den Bildschirm am Ziel-PC sperren.","Şimdi ve sonraki açılışta RDP bağlansın mı? Hedef ekran kilitlenebilir."),
                    "SharedSetup Network",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                Network.Save(Pref(key),new[]{!enabled});
                enabled=!enabled;attempted=false;
                if(!enabled)Release();
                UpdateView(true);
            }catch(Exception ex){report(ex.Message);}
        };
        expand.Click+=(_,_)=>{
            try{
                select();
                if(client?.SessionState==1){client.RaiseDesktop();return;}
                if(client?.SessionState==2){report("RDP · "+t("Connecting","Verbindet…","Bağlanıyor"));return;}
                fallback();
            }catch(Exception ex){report(ex.Message);}
        };
        enabled=!test && eye.Enabled && Wanted(key);
        UpdateView(false);
    }
    void Release(){
        if(client==null)return;
        try{client.DetachSession();}catch(Exception){}
        client.Dispose();client=null;
    }
    string detail="";
    internal void Brief(string summary,int apps){
        detail=summary==""?"":"\n"+summary;
        if(!enabled)UpdateView(false);
    }
    internal void Compact(bool collapse){
        viewport.Visible=!collapse;
    }
    internal void UpdateView(bool connect){
        if(IsDisposed)return;
        eye.BackColor=enabled?Color.FromArgb(0,110,101):ink;
        eye.Text=enabled?"\uE7B3":"\uED1A";
        message.Text=!eye.Enabled?translate("Local PC","Lokaler PC","Yerel PC"):enabled?"RDP · "+translate("Sign in / reconnect","Anmelden / erneut verbinden","Oturum aç"):"RDP  ·  "+translate("Preview off","Vorschau aus","Önizleme kapalı");
        if(!enabled)message.Text+=detail;
        if(!displayed||!enabled||!connect||!dialog.Visible||dialog.WindowState==FormWindowState.Minimized)return;
        try{
            if(!attempted){
                attempted=true;
                client=new();
                viewport.Controls.Add(client);client.BringToFront();client.CreateControl();
                client.Join(target);
            }
            if(client!=null && client.SessionState==0)Release();
        }catch(Exception ex){Release();report("RDP · "+ex.Message);}
    }
    internal static void CheckControl(Form owner){
        using var sample=new RdpSurface();
        owner.Controls.Add(sample);sample.CreateControl();
        sample.Join("localhost",false);
        Safe.Check(sample.SessionState==0,"ActiveX not ready");
    }
    protected override void Dispose(bool disposing){if(disposing)Release();base.Dispose(disposing);}
}

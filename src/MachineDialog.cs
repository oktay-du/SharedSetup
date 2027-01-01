using System.Globalization;
using System.Security.Principal;

namespace SharedSetup;

// Machine policy is never part of a package's install, update or removal.
sealed class MachineDialog:Form
{
    readonly ComboBox language=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=130};
    readonly TextBox details=new(){Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,
        BackColor=Color.FromArgb(21,40,43),ForeColor=Color.WhiteSmoke,BorderStyle=BorderStyle.None,Font=new Font("Consolas",10)};
    readonly Button allow=new(){AutoSize=true},remove=new(){AutoSize=true},close=new(){AutoSize=true};
    readonly Button packages=new(){AutoSize=true,ForeColor=Color.Black,BackColor=Color.Aquamarine};
    readonly MachineStore store=new();
    readonly bool editable;
    string? pin,active;
    string T(string en,string de,string tr)=>language.SelectedIndex switch{1=>de,2=>tr,_=>en};
    public MachineDialog(bool manage,int? lang=null){
        using var id=WindowsIdentity.GetCurrent();
        editable=manage&&new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        Font=new Font("Segoe UI",10);
        StartPosition=FormStartPosition.CenterScreen;
        ClientSize=new Size(810,550);
        MinimumSize=new Size(620,480);
        Padding=new Padding(20);
        BackColor=Color.FromArgb(13,26,28);
        ForeColor=Color.WhiteSmoke;
        var top=new FlowLayoutPanel{Dock=DockStyle.Top,Height=50};
        var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=66,AutoScroll=true};
        top.Controls.Add(language);
        top.Controls.Add(packages);
        packages.Click+=(_,_)=>{using var dialog=new PythonPackages(language.SelectedIndex);dialog.ShowDialog(this);};
        bottom.Controls.AddRange([close,allow,remove]);
        Controls.AddRange([details,top,bottom]);
        foreach(var b in new[]{close,allow,remove}){
            b.ForeColor=Color.Black;
            b.BackColor=Color.WhiteSmoke;
            b.Padding=new Padding(5);
        }
        allow.BackColor=Color.Aquamarine;
        close.Click+=(_,_)=>Close();
        allow.Click+=(_,_)=>Confirm(false);
        remove.Click+=(_,_)=>Confirm(true);
        CancelButton=close;
        language.Items.AddRange(["English","Deutsch","Türkçe"]);
        language.SelectedIndexChanged+=(_,_)=>Reload();
        language.SelectedIndex=lang??CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch{"de"=>1,"tr"=>2,_=>0};
    }
    void Reload(){
        Text="SharedSetup v5 · "+T("Machine Python","Python für alle Benutzer","Sistem Python");
        close.Text=T("Close","Schließen","Kapat");
        packages.Text=T("Check Pythons…","Pythons prüfen…","Python ortamlarını denetle…");
        allow.Text=T("Approve for all users…","Für alle Benutzer freigeben…","Tüm kullanıcılar için onayla…");
        remove.Text=T("Revoke…","Widerrufen…","İptal et…");
        allow.Enabled=remove.Enabled=false;
        active=pin=null;
        var lines=new List<string>{
            T("Machine policy for participating applications. No Python or model will run.",
            "Maschinenfreigabe für teilnehmende Apps. Python und Modelle werden nicht gestartet.",
            "Katılan uygulamalar için makine ilkesi. Python veya model başlatılmaz."),
            T("Package versions and file hashes only. Runtime tests remain separate.",
            "Paketversionen und Dateihashes. Laufzeittests erfolgen separat.",
            "Paket sürümleri ve dosya özetleri. Çalışma zamanı testleri ayrıdır."),""};
        if(!editable)lines.Add(T("Read only. To change policy, run the trusted engine as administrator:",
            "Nur Ansicht. Für Änderungen die geprüfte Engine als Administrator ausführen:",
            "Salt okunur. Değişiklik için güvenilir motoru yönetici olarak çalıştırın:")+
            "\r\nSharedSetup.exe --python-ui\r\n");
        try{
            var json=store.Get(Approval.Key);
            if(json!=null)active=PythonPlan.Digest(json);
            var owner=store.Get(Approval.Owner);
            remove.Enabled=editable&&active!=null&&owner?.StartsWith(active+":",StringComparison.Ordinal)==true;
            lines.Add("HKLM · PythonApproval · "+(active??"—"));
            var plan=PythonRoles.Inspect();
            pin=plan.Pin;
            bool compatible=plan.Compatibility.All(x=>store.Get(x.Key) is not string v || v==x.Value);
            bool foreign=owner==null&&plan.Compatibility.Keys.All(k=>store.Get(k)!=null);
            if(foreign)lines.Add(T("Disable the pre-existing legacy adapter first.","Zuerst den bestehenden Altadapter deaktivieren.","Önce eski bağdaştırıcıyı kapatın."));
            bool pending=owner!=null && owner.StartsWith(pin+":",StringComparison.Ordinal) && active==null;
            allow.Enabled=editable && compatible && !foreign && active==null && (owner==null||pending);
            string state=json==plan.Json?"approved":json==null?"missing":"invalid";
            lines.Add($"Windows x64 · CPython 3.14.11 · GIL + JIT · {state}");
            lines.Add("AI · Torch 2.17.0.dev20261228+cu135");
            lines.Add("Training · Torch 2.14.1+cu132 · Unsloth 2026.12.17 · Zoo 2026.12.14");
            lines.Add("SHA-256 · "+pin);
            lines.Add("");
            foreach(var pair in plan.Compatibility)lines.Add(pair.Key+"  "+pair.Value);
            lines.Add("");
            lines.Add(T("Includes nine MultiTunnelDL compatibility values.","Enthält neun MultiTunnelDL-Kompatibilitätswerte.",
                "Dokuz MultiTunnelDL uyumluluk değeri içerir."));
            if(!compatible)lines.Add(T("Conflicting compatibility values.","Abweichende Kompatibilitätswerte.","Uyumluluk değerleri çakışıyor."));
        }catch(Exception ex){lines.Add(ex.Message);}
        details.Lines=lines.ToArray();
    }
    void Confirm(bool revoke){
        string? digest=revoke?active:pin;
        if(!editable||digest==null)return;
        var question=revoke?T("Revoke managed approval for all users?","Verwaltete Freigabe für alle Benutzer widerrufen?","Tüm kullanıcıların onayı iptal edilsin mi?"):
            T("Approve these Python paths and hashes for all users?","Diese Python-Pfade und Hashes für alle Benutzer freigeben?","Bu Python yolları ve özetleri tüm kullanıcılar için onaylansın mı?");
        if(MessageBox.Show(this,question+"\n"+digest,Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        try{Approval.Command([revoke?"--python-revoke":"--python-approve",digest,"--confirm"]);}
        catch(Exception ex){MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error);}
        Reload();
    }
    internal void Exercise(){
        Show();
        foreach(int i in new[]{0,1,2}){
            language.SelectedIndex=i;
            Application.DoEvents();
            Safe.Check(!allow.Enabled&&!remove.Enabled && details.Text.Contains("PythonApproval"));
        }
        Close();
    }
}

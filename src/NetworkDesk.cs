using System.Diagnostics;
namespace SharedSetup;
partial class NetworkDialog
{
    static readonly Color Ink=MatrixSkin.Surface,Sea=Color.FromArgb(12,82,60),Canvas=MatrixSkin.Night;
    readonly List<NodeView> views=[];
    readonly Dictionary<string,string> addresses=new(StringComparer.OrdinalIgnoreCase);
    readonly Label count=new(){AutoSize=true,ForeColor=Sea,Margin=new Padding(8,9,0,0)};
    readonly ComboBox order=new(){Width=176,DropDownStyle=ComboBoxStyle.DropDownList};
    List<string[]> raw=[];
    int column=2;
    bool reverse;
    bool updating;
    bool testing;
    int[] orderKeys=[2,1,0,4,5,3,6,7];
    static void PaintButton(Button b,bool accent=false){
        b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;
        b.BackColor=accent?Sea:Color.White;b.ForeColor=accent?Color.White:Ink;
        b.FlatAppearance.MouseOverBackColor=accent?Color.FromArgb(0,128,119):MatrixSkin.Line;
        b.Cursor=Cursors.Hand;b.Padding=new Padding(6,1,6,1);b.Margin=new Padding(2,2,5,2);
    }
    Button Make(string title,Action click,bool accent=false){
        var b=new Button{Text=title,AutoSize=true,Height=35,MinimumSize=new Size(65,34)};
        PaintButton(b,accent);
        b.Click+=(_,_)=>{try{click();}catch(Exception e){note.Text=e.Message;}};
        return b;
    }
    void Table(FlowLayoutPanel row){
        grid.RowHeadersVisible=false;grid.AutoGenerateColumns=false;grid.MultiSelect=false;grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.ColumnHeadersHeight=36;grid.EnableHeadersVisualStyles=false;
        grid.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{BackColor=Ink,ForeColor=Color.White,SelectionBackColor=Ink,Font=new Font("Segoe UI Semibold",9.6f)};
        grid.DefaultCellStyle=new DataGridViewCellStyle{BackColor=MatrixSkin.Surface,ForeColor=MatrixSkin.Paper,
            SelectionBackColor=Color.FromArgb(21,83,60),SelectionForeColor=Color.White,Padding=new Padding(5,0,5,0)};
        grid.RowsDefaultCellStyle=grid.DefaultCellStyle.Clone();
        grid.BackgroundColor=MatrixSkin.Night;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor=MatrixSkin.Line;
        grid.ColumnHeadersDefaultCellStyle.ForeColor=MatrixSkin.Mint;
        grid.RowTemplate.Height=30;grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;grid.GridColor=MatrixSkin.Line;
        grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(10,33,30);grid.AlternatingRowsDefaultCellStyle.ForeColor=MatrixSkin.Paper;
        string[] labels=["PC",T("Group","Gruppe","Grup"),"App",T("Version","Version","Sürüm"),T("Startup","Autostart","Başlangıç"),"Status",T("Path","Pfad","Yol"),T("Package","Paket","Paket")];
        grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.None;
        int[] widths=[86,138,238,135,118,144,480,230];
        for(int i=0;i<labels.Length;i++)grid.Columns.Add(new DataGridViewTextBoxColumn{Name="col"+i,HeaderText=labels[i],SortMode=DataGridViewColumnSortMode.Programmatic,Width=widths[i]});
        order.Items.AddRange(orderKeys.Select(k=>labels[k]).ToArray());order.SelectedIndex=0;
        order.SelectedIndexChanged+=(_,_)=>{if(!updating && order.SelectedIndex>=0)SortRows(orderKeys[order.SelectedIndex],false);};
        grid.ColumnHeaderMouseClick+=(_,a)=>{if(a.Button==MouseButtons.Left&&a.ColumnIndex>=0)SortRows(a.ColumnIndex,column==a.ColumnIndex&&!reverse);};
        row.Controls.Add(order);row.Controls.Add(count);
        row.Controls.Add(new Label{AutoSize=true,Text=T("Click a column to sort  ↑ ↓","Zum Sortieren auf einen Spaltentitel klicken  ↑ ↓","Sıralamak için sütuna tıklayın  ↑ ↓"),Margin=new Padding(18,9,0,0),ForeColor=Color.SlateGray});
    }
    void SortRows(int index,bool desc){
        var before=grid.CurrentRow?.Tag as string;
        int scroll=grid.FirstDisplayedScrollingRowIndex;
        int left=grid.HorizontalScrollingOffset;
        column=index;reverse=desc;
        var cmp=StringComparer.CurrentCultureIgnoreCase;
        var shown=raw.Where(r=>r.Any(s=>s.Contains(filter.Text,StringComparison.OrdinalIgnoreCase)));
        var sorted=desc?shown.OrderByDescending(r=>r[index],cmp):shown.OrderBy(r=>r[index],cmp);
        var data=sorted.ThenBy(r=>r[2],cmp).ThenBy(r=>r[0],cmp).ThenBy(r=>r[1],cmp).ThenBy(r=>r[6],cmp).ToArray();
        updating=true;grid.SuspendLayout();
        try{
            order.SelectedIndex=Array.IndexOf(orderKeys,index);
            grid.Rows.Clear();
            int focus=-1;
            var entries=new DataGridViewRow[data.Length];
            for(int i=0;i<data.Length;i++){
                var r=data[i];
                var row=new DataGridViewRow();
                row.CreateCells(grid,r.Cast<object>().ToArray());
                row.Tag=string.Join("\t",r[0],r[1],r[2],r[6]);
                if(before==(string)row.Tag)focus=i;
                row.DefaultCellStyle.ForeColor=MatrixSkin.Paper;
                if(r[5]=="Teilverfügbar"||r[5]=="Partial")row.Cells[5].Style.ForeColor=Color.DarkOrange;
                entries[i]=row;
            }
            if(entries.Length>0)grid.Rows.AddRange(entries);
            if(focus>=0)grid.CurrentCell=grid[0,focus];else grid.ClearSelection();
            if(scroll>=0 && scroll<entries.Length)grid.FirstDisplayedScrollingRowIndex=scroll;
            grid.HorizontalScrollingOffset=left;
            foreach(DataGridViewColumn c in grid.Columns)c.HeaderCell.SortGlyphDirection=c.Index==index?(desc?SortOrder.Descending:SortOrder.Ascending):SortOrder.None;
            count.Text=data.Length+"  ·  "+data.Select(x=>x[0]).Distinct().Count()+" PC";
        }finally{grid.ResumeLayout();updating=false;}
    }
    void SetupPanel(string target,bool dependencies){
        var cfg=Network.Config();
        bool local=target==cfg.Local;
        var node=target==cfg.Peer||local?Network.Live(target):extra.GetValueOrDefault(target);
        var win=local||target==cfg.Peer?null:FleetHost.Read().SingleOrDefault(x=>x.Alias==target && x.Kind=="Windows");
        using var dlg=new Form{Text="SharedSetup Network   /   "+target,StartPosition=FormStartPosition.CenterParent,
            Font=Font,BackColor=Canvas,ClientSize=new Size(820,610),MinimumSize=new Size(720,550),ShowInTaskbar=false};
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(19),ColumnCount=1,RowCount=5};
        foreach(int h in new[]{53,62,0,78,56})layout.RowStyles.Add(new(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
        layout.ColumnStyles.Add(new(SizeType.Percent,100));dlg.Controls.Add(layout);
        void Header(int idx,string msg,bool dark=false)=>layout.Controls.Add(new Label{Text=msg,Dock=DockStyle.Fill,ForeColor=dark?Ink:Color.DarkSlateGray,TextAlign=ContentAlignment.MiddleLeft,Font=dark?new Font("Segoe UI Semibold",16):Font},0,idx);
        string address=addresses.GetValueOrDefault(target,"");
        Header(0,target+"   /   "+(dependencies?T("SSH & prerequisites","SSH und Voraussetzungen","SSH ve gereksinimler"):T("Installer","Installer","Kurulum")),true);
        var list=new FlowLayoutPanel{AutoScroll=true,BackColor=MatrixSkin.Surface,Padding=new Padding(12),Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false};
        layout.Controls.Add(list,0,2);
        var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft};
        layout.Controls.Add(buttons,0,4);
        buttons.Controls.Add(Make(T("Close","Schließen","Kapat"),()=>dlg.Close()));
        void Explain(string s)=>list.Controls.Add(new Label{AutoSize=true,MaximumSize=new Size(670,0),Text=s,Margin=new Padding(5,9,4,9),ForeColor=Ink});
        void Shell(string uri){
            using var p=Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});
        }
        if(dependencies){
            Header(1,T("Run the setup steps on the target. Each PC keeps its own SSH keys.","Einrichtung am Ziel-PC durchführen. SSH-Schlüssel bleiben auf dem jeweiligen Gerät.","Hedef bilgisayarda kurun. SSH anahtarları yerel kalır."));
            Explain("01    Windows OpenSSH Client + Server   ·   "+(node==null?"?":T("Connected","Verbunden","Bağlı")));
            if(local){
                Explain(T("Check sshd after installing OpenSSH. Verify the host key before pairing.","Nach der OpenSSH-Installation sshd prüfen. Vor der Kopplung den Hostschlüssel abgleichen.","SSH anahtarını kontrol edin."));
                list.Controls.Add(Make("Dienste  /  sshd",()=>Shell("services.msc")));
                list.Controls.Add(Make(T("Set up SSH","SSH einrichten","SSH kur"),()=>Shell("ms-settings:optionalfeatures")));
                Explain("02    PowerShell 7  ·  SharedSetup Network  ·  "+(HomeInstall.Ready()?"OK":"△"));
                list.Controls.Add(Make(T("Install dependencies","Abhängigkeiten installieren","Bağımlılıkları kur"),()=>NetworkPrereqs.Ensure(dlg)));
                var permission=new CheckBox{AutoSize=true,Text=T("Allow the paired PC to install the six listed releases","Gekoppeltem PC die sechs hier aufgeführten Releases erlauben","Eşlenen bilgisayara altı sürüm için izin ver"),Checked=HomeInstall.Allowed()};
                permission.Click+=(_,_)=>{
                    try{
                        if(permission.Checked&&MessageBox.Show(dlg,cfg.Peer+"\n"+string.Join("\n",ReleaseItem.All.Select(a=>a.Name+" "+a.Version))+"\n"+
                            T("Allow installations and optional launch under this Windows account?","Installation und optionalen Start unter diesem Windows-Konto zulassen?","Bu hesapta kurulum ve başlatmaya izin verilsin mi?"),
                            Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){permission.Checked=false;return;}
                        HomeInstall.Authorize(permission.Checked);
                    }catch(Exception err){permission.Checked=HomeInstall.Allowed();MessageBox.Show(dlg,err.Message);}
                };
                list.Controls.Add(permission);
                list.Controls.Add(Make(T("Remote Desktop settings","Remotedesktop-Einstellungen","Uzak masaüstü"),()=>Shell("ms-settings:remotedesktop")));
            }else{
                Explain(T("Use the desktop to approve SSH, run a current setup with Network selected and enable installation on the target.",
                    "Öffne den Ziel-PC per RDP. Dort SSH einrichten, ein aktuelles Setup mit Network starten und im Heimnetz die Installation freigeben.",
                    "Hedefte SSH ve Network kurup yüklemeyi onaylayın."));
                list.Controls.Add(Make("SharedSetup-Network.exe   ↓",()=>{
                    using var save=new SaveFileDialog{FileName="SharedSetup-Network.exe",Filter="Windows|*.exe",OverwritePrompt=true};
                    if(save.ShowDialog(dlg)!=DialogResult.OK)return;
                    Safe.Check(!Package.Packed(),"Open the installed hub");
                    Safe.Root(Path.GetDirectoryName(save.FileName)!);
                    Safe.Plain(save.FileName);
                    Safe.Check(!Safe.Eq.Equals(Path.GetFullPath(save.FileName),Package.Self));
                    File.Copy(Package.Self,save.FileName,false);
                    Safe.Check(Safe.Hash(Package.Self)==Safe.Hash(save.FileName));
                    Explain("SHA-256 · "+Safe.Hash(save.FileName));
                }));
                Explain(T("Copy this helper to the Windows target and open it there.","Dieser eigenständige Helfer enthält keine Kopplung. Auf den Windows-Ziel-PC kopieren und dort öffnen.","Yardımcıyı Windows hedefine kopyalayıp orada açın."));
                if(address!="")list.Controls.Add(Make("RDP  ↗  "+target,()=>OpenRdp(address)));
            }
            Header(3,T("Partial means SharedSetup could not verify the connection or a dependency.","Teilverfügbar bedeutet, dass die Verbindung oder eine Voraussetzung noch ungeprüft ist.","Kısmi: bağlantı veya bileşen doğrulanmadı."));
        }else{
            Header(1,node==null?"○  Offline  ·  "+target:!node.Ready?"△  "+T("Check prerequisites","Voraussetzungen prüfen","Gereksinimleri denetle"):!node.Permitted?
                T("Enable installs on the target under Dependencies.","Am Ziel unter Abhängigkeiten die Installationsfreigabe einschalten.","Hedefte kuruluma izin verin."):"●  "+target+"   ·   GitHub Releases   /   SHA-256");
            var boxes=new Dictionary<ReleaseItem,CheckBox>();
            foreach(var a in ReleaseItem.All){
                var row=new FlowLayoutPanel{Width=690,Height=44,WrapContents=false};
                var present=node?.Products.FirstOrDefault(x=>x.Id==a.Id);
                var check=new CheckBox{Width=310,Height=35,Text=a.Name+"  "+a.Version,Enabled=present==null && node is {Ready:true,Permitted:true}};
                boxes.Add(a,check);
                row.Controls.Add(check);
                var url=new LinkLabel{AutoSize=true,Text="GitHub  ↗",Margin=new Padding(7,8,7,0),LinkColor=MatrixSkin.Mint};
                url.LinkClicked+=(_,_)=>Shell(a.Url);
                row.Controls.Add(url);
                var copy=new LinkLabel{AutoSize=true,Text=T("Copy","Kopieren","Kopyala"),LinkColor=MatrixSkin.Mint,Margin=new Padding(4,8,7,0)};
                copy.LinkClicked+=(_,_)=>{try{Clipboard.SetText(a.Url);}catch(Exception err){MessageBox.Show(dlg,err.Message);}};
                row.Controls.Add(copy);
                row.Controls.Add(new Label{AutoSize=true,Text=present==null?"SHA-256  "+a.Hash[..10]+"…":"✓  "+present.Version,Margin=new Padding(10,8,0,0)});
                list.Controls.Add(row);
            }
            var run=new CheckBox{AutoSize=true,Text=T("Launch after the installation queue","Nach den Installationen starten","Kurulumdan sonra başlat")};
            list.Controls.Add(run);
            Header(3,T("New installations only. Review licenses before confirming. Settings on existing PCs are preserved.",
                "Nur Neuinstallationen. Prüfe vor dem Bestätigen die Lizenzen in den verlinkten Releases. Bestehende Installationen werden übersprungen.",
                "Yalnızca yeni kurulum. Lisansları kontrol edin."));
            buttons.Controls.Add(Make(T("Install","Installieren","Kur"),async ()=>{
                var picked=boxes.Where(k=>k.Value.Checked && k.Value.Enabled).Select(k=>k.Key).ToArray();
                if(picked.Length==0)return;
                string msg=target+"\n\n"+string.Join("\n",picked.Select(x=>x.Name+"  "+x.Version))+"\n\n"+T("Accept licenses and install?","Lizenzen akzeptieren und installieren?","Lisansları kabul edip yükle?")+(run.Checked?"\n+ "+run.Text:"");
                if(MessageBox.Show(dlg,msg,Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                try{
                buttons.Enabled=false;list.Enabled=false;dlg.ControlBox=false;
                foreach(var item in picked){
                    var op=run.Checked?"setup-start":"setup";
                    if(win!=null)await win.Queue(item.Id,op);
                    else Network.Enqueue(target,item.Id,op);
                    boxes[item].Checked=false;boxes[item].Enabled=false;
                }
                note.Text=target+" · "+picked.Length+" "+T("queued","eingereiht","sırada");
                dlg.Close();
                }catch(Exception ex){if(!dlg.IsDisposed)MessageBox.Show(dlg,ex.Message);}
                finally{if(!dlg.IsDisposed){buttons.Enabled=true;list.Enabled=true;dlg.ControlBox=true;}}
            },true));
            buttons.Controls.Add(Make(T("Select all","Alle auswählen","Tümünü seç"),()=>{foreach(var c in boxes.Values)c.Checked=c.Enabled;}));
        }
        if(testing){
            dlg.Show(this);
            Application.DoEvents();
            Safe.Check(dependencies||list.Controls.OfType<FlowLayoutPanel>().Count()==6);
            dlg.Close();
        }else dlg.ShowDialog(this);
    }
    static void OpenRdp(string address){
        Safe.Check(System.Text.RegularExpressions.Regex.IsMatch(address,@"\A[a-zA-Z0-9][a-zA-Z0-9_.-]{0,201}\z"),"RDP host?");
        var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"mstsc.exe")){UseShellExecute=true};
        start.ArgumentList.Add("/v:"+address);start.ArgumentList.Add("/f");
        using var p=Process.Start(start);
    }
}

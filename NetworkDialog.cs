using System.Diagnostics;
namespace SharedSetup;
partial class NetworkDialog:Form
{
    readonly ComboBox pc=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=152};
    readonly ComboBox product=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=235};
    readonly Label state=new(){Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
    readonly TextBox filter=new(){Width=250};
    readonly DataGridView grid=new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,
        AllowUserToResizeRows=false,RowHeadersVisible=false,AutoGenerateColumns=true,BackgroundColor=Color.White,
        BorderStyle=BorderStyle.None,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells,SelectionMode=DataGridViewSelectionMode.FullRowSelect};
    readonly Label note=new(){Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft};
    readonly System.Windows.Forms.Timer tick=new(){Interval=2000};
    readonly List<Button> actions=new();
    readonly int lang;
    string T(string en,string de,string tr)=>lang switch{1=>de,2=>tr,_=>en};
    string selection=>pc.Text;
    string? last;
    string[] ids=[];
    readonly Dictionary<string,Snapshot> extra=new(StringComparer.OrdinalIgnoreCase);
    public NetworkDialog(string id="suite",int lang=1){
        this.lang=lang;
        testing=Environment.GetCommandLineArgs().Contains("--network-check");
        var cfg=Network.Config();
        Text="SharedSetup 4.5  ·  "+T("Home network","Heimnetz","Ev ağı")+"  ·  "+cfg.Local;
        StartPosition=FormStartPosition.CenterScreen;
        MinimumSize=new Size(1000,725);
        Size=new Size(1660,1010);
        Font=new Font("Segoe UI",10);
        Size=new Size(Math.Min(Width,Screen.FromControl(this).WorkingArea.Width),Math.Min(Height,Screen.FromControl(this).WorkingArea.Height));
        BackColor=Canvas;ForeColor=Ink;
        var panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=9,Padding=new Padding(14)};
        var split=new SplitContainer{Dock=DockStyle.Fill,Orientation=Orientation.Vertical,Size=ClientSize,SplitterWidth=8,
            BackColor=MatrixSkin.Line,FixedPanel=FixedPanel.None,SplitterDistance=(int)(ClientSize.Width*.69),Panel1MinSize=567,Panel2MinSize=321};
        Controls.Add(split);split.Panel1.Controls.Add(panel);
        panel.Padding=new Padding(12,8,7,9);
        panel.ColumnStyles.Add(new(SizeType.Percent,100));
        foreach(int size in new[]{48,212,48,42,0,1,29,53,0})
            panel.RowStyles.Add(new(size==0?SizeType.Percent:SizeType.Absolute,size==0?100:size));
        FlowLayoutPanel Row(int idx){
            var box=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoScroll=true};
            panel.Controls.Add(box,0,idx);return box;
        }
        var tiles=new List<Button>();
        var history=new ListBox{Dock=DockStyle.Fill,HorizontalScrollbar=true,IntegralHeight=false};

        var fleetTiles=new Dictionary<FleetHost,Button>();
        var chooseHost=new ComboBox{Width=170,DropDownStyle=ComboBoxStyle.DropDownList};
        bool polling=false;
        long lastPoll=0;
        var hints=new ToolTip{AutoPopDelay=12000};
        FormClosed+=(_,_)=>hints.Dispose();
        var first=Row(0);
        first.WrapContents=true;
        first.Controls.Add(new Label{Text="◈  "+T("Home network","Heimnetz","Ev ağı"),Font=new Font("Segoe UI Semibold",13),AutoSize=true,ForeColor=Sea,Margin=new Padding(1,2,18,0)});
        first.Controls.Add(new Label{Text=T("Target PC","Ziel-PC","Hedef PC"),AutoSize=true,Margin=new Padding(4,8,7,0)});
        pc.Items.AddRange(new[]{cfg.Local,cfg.Peer,"Auto"}.Where(v=>v!="Fleet").ToArray());
        pc.SelectedItem="Auto";
        first.Controls.Add(pc);
        pc.AccessibleName=T("Target PC","Ziel-PC","Hedef PC");
        first.Controls.Add(product);
        string destination=cfg.Destination;
        if(destination=="" && File.Exists(Network.FileAt("return-host.txt")))destination=File.ReadAllText(Network.FileAt("return-host.txt")).Trim();
        string paired=destination.Contains('@')?destination.Split('@')[1]:"";
        void ButtonFor(FlowLayoutPanel row,string label,string verb){
            var b=new Button{Text=label,AutoSize=true,MinimumSize=new Size(107,35),Tag=verb};
            hints.SetToolTip(b,Workbench.Catalog.Single(x=>x.Id==verb).Help);
            b.Click+=(_,_)=>Dispatch(verb);PaintButton(b);row.Controls.Add(b);actions.Add(b);
        }
        ButtonFor(first,Workbench.Catalog.Single(x=>x.Id=="check").Title(lang),"check");
        ButtonFor(first,Workbench.Catalog.Single(x=>x.Id=="verify").Title(lang),"verify");
        ButtonFor(first,Workbench.Catalog.Single(x=>x.Id=="cpu").Title(lang),"cpu");
        void SelectNode(string name){chooseHost.SelectedIndex=0;pc.SelectedItem=name;}
        var cards=Row(1);
        cards.WrapContents=false;
        var remote=Row(7);
        void Card(string name,string host,Action select){
            addresses[name]=host;
            var view=new NodeView(this,name,host,select,()=>OpenRdp(host),msg=>note.Text=msg,T,hints,testing);
            views.Add(view);cards.Controls.Add(view);
            tiles.Add(view.Heading);
        }
        foreach(var name in new[]{cfg.Local,cfg.Peer}.Where(x=>x!="Fleet")){
            Card(name,name==cfg.Local?"":paired,()=>SelectNode(name));
        }


        var statusView=Row(8);panel.RowStyles[8].Height=0;panel.RowStyles[8].SizeType=SizeType.Absolute;
        statusView.WrapContents=false;

        chooseHost.Items.Add("↑  "+T("Target PC","Ziel-PC","Hedef PC"));
        chooseHost.SelectedIndex=0;
        remote.Controls.Add(chooseHost);
        try{
            foreach(var host in FleetHost.Read()){
                if(host.Alias==cfg.Local|| host.Alias==cfg.Peer || host.Alias=="Auto")continue;
                chooseHost.Items.Add(host.Alias);
                Button tile;
                if(host.Kind=="Windows"){
                    var view=new NodeView(this,host.Alias,host.Address,()=>chooseHost.SelectedItem=host.Alias,()=>OpenRdp(host.Address),msg=>note.Text=msg,T,hints,testing);
                    addresses[host.Alias]=host.Address;
                    views.Add(view);cards.Controls.Add(view);tile=view.Heading;
                }else{
                    tile=new Button{Width=202,Height=78,FlatStyle=FlatStyle.Flat,Text=host.Alias+" · "+host.Kind+"\n…",TextAlign=ContentAlignment.MiddleLeft,ForeColor=Ink};
                    tile.Click+=(_,_)=>chooseHost.SelectedItem=host.Alias;
                    statusView.Controls.Add(tile);panel.RowStyles[8].Height=96;
                }
                fleetTiles[host]=tile;
            }
        }catch(Exception err){note.Text=err.Message;}


        async void RefreshFleet(){
            if(polling||Network.Now-lastPoll<22)return;
            polling=true;
            lastPoll=Network.Now;
            using var slots=new SemaphoreSlim(4);
            var work=fleetTiles.Select(async kv=>{
                await slots.WaitAsync();
                try{
                    string result=await kv.Key.Status();
                    if(kv.Key.Kind=="Windows" && !IsDisposed){
                        extra.Remove(kv.Key.Alias);
                        if(result.StartsWith("●")){
                            Snapshot? status=null;
                            try{status=await kv.Key.Inventory();}catch(Exception){}
                            if(status!=null)extra[kv.Key.Alias]=status;
                            result=status==null?"△  "+T("Partial · Install Network","Teilverfügbar · Network einrichten","Kısmi · Network kur"):
                                (status.Ready?"●  ": "△  ")+status.Products.Length+"/6   ·   "+status.Activity+"   ·   "+status.Mining;
                        }
                    }
                    if(!IsDisposed){
                        kv.Value.BackColor=kv.Key.Kind=="Windows"?Ink:result.StartsWith("●")?MatrixSkin.Surface:MatrixSkin.Night;
                        kv.Value.Text=kv.Key.Alias+" · "+kv.Key.Kind+"  "+DateTime.Now.ToString("HH:mm:ss")+"\n"+result;
                    }
                }catch(Exception){if(!IsDisposed)kv.Value.Text=kv.Key.Alias+" · ?";}
                finally{slots.Release();}
            });
            await Task.WhenAll(work);
            polling=false;
        }
        pc.SelectedIndexChanged+=(_,_)=>chooseHost.SelectedIndex=0;

        chooseHost.SelectedIndexChanged+=(_,_)=>{
            note.Text=chooseHost.SelectedIndex>0?"SSH → "+chooseHost.Text+"   ·   "+T("Linux uses the login shell","Linux verwendet die Anmeldeshell","Linux giriş kabuğunu kullanır"):"";
            foreach(Control ctl in remote.Controls)if(ctl is Button b && b.Tag is string k)
                b.Enabled=chooseHost.SelectedIndex==0 || k=="PowerShell" || fleetTiles.Keys.Any(f=>f.Alias==chooseHost.Text && f.Kind=="Windows");
            Render();
        };

        Action<string>? terminalPick=null;
        foreach(var kind in new[]{"PowerShell","CMD","Settings","RDP","Help"}){
            string label=kind switch{
                "Settings"=>T("System info","PC-Einstellungen","Sistem bilgisi"),
                "Help"=>T("Quick Assist","Schnellhilfe","Hızlı Yardım"),
                "RDP"=>"Remote Desktop",
                "PowerShell"=>"SSH / PowerShell",_=>kind+" · SSH"};
            var button=new Button{Tag=kind,Text=label,AutoSize=true,Height=37};
            button.Click+=(_,_)=>{
                try{
                    if(kind is "PowerShell" or "CMD"){terminalPick?.Invoke(kind);return;}
                    if(chooseHost.SelectedIndex>0){
                        var pick=fleetTiles.Keys.Single(f=>f.Alias==chooseHost.Text);
                        if(kind=="Help" || kind=="RDP"){
                            Safe.Check(pick.Kind=="Windows","Windows only");
                            if(kind=="RDP" && MessageBox.Show(this,pick.Alias+" · RDP?",Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes){
                                using var view=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                                    Path.Combine(Environment.SystemDirectory,"mstsc.exe"),"/prompt /v:"+pick.Address){UseShellExecute=true});
                            }
                            if(kind=="Help")FleetDesk.Open(cfg.Local,kind);
                        }else pick.Terminal(kind);
                        return;
                    }
                    Safe.Check(pc.Text!="Auto",T("Select PC","PC auswählen","PC seçin"));
                    var peer=pc.Text==cfg.Peer;
                    if(kind=="Help")MessageBox.Show(this,T("Open Quick Assist on both devices. Enter the code and approve on the other screen.",
                        "Schnellhilfe auf beiden PCs öffnen. Code eingeben und am Ziel-PC bestätigen.",
                        "Her iki bilgisayarda Hızlı Yardım açın."),Text);
                    if(kind=="RDP" && peer && MessageBox.Show(this,pc.Text+" · "+T("Windows may lock the local desktop. Connect?","Windows kann den lokalen Bildschirm sperren. Verbinden?","Yerel ekran kilitlenebilir. Bağlan?"),
                        Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                    FleetDesk.Open(pc.Text,kind);
                }catch(Exception ex){note.Text=ex.Message;}
            };
            remote.Controls.Add(button);
        }
        var guide=new Button{Text=T("All commands","Alle Befehle","Tüm komutlar"),AutoSize=true,Height=36};
        guide.Click+=(_,_)=>{
            string help=Network.FileAt("Commands.html");
            if(File.Exists(help)){
                using var process=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(help){UseShellExecute=true});
            }else MessageBox.Show(this,string.Join("\n\n",Workbench.Catalog.Select(op=>op.Title(lang)+" · apps_"+op.Id+"\n"+op.Help)),Text);
        };
        remote.Controls.Add(guide);
        var controls=Row(2);
        ButtonFor(controls,Workbench.Catalog.Single(x=>x.Id=="start").Title(lang),"start");
        ButtonFor(controls,Workbench.Catalog.Single(x=>x.Id=="enable").Title(lang),"enable");
        ButtonFor(controls,Workbench.Catalog.Single(x=>x.Id=="disable").Title(lang),"disable");
        ButtonFor(controls,Workbench.Catalog.Single(x=>x.Id=="scan").Title(lang),"scan");
        string Target()=>chooseHost.SelectedIndex>0?chooseHost.Text:pc.Text;
        string? ChooseTarget(){
            using var select=new Form{Text=T("Choose a target","Ziel-PC auswählen","Hedef seçin"),ClientSize=new Size(405,300),StartPosition=FormStartPosition.CenterParent,BackColor=Canvas,ShowInTaskbar=false,Font=Font};
            var stack=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(17)};
            select.Controls.Add(stack);
            string? picked=null;
            foreach(var name in addresses.Keys){
                var button=Make(name+"   ·   "+(name==cfg.Local?T("Local","Hier","Yerel"):name==cfg.Peer?"Windows  /  SSH":"Fleet  /  Windows"),
                    ()=>{picked=name;chooseHost.SelectedIndex=0;if(pc.Items.Contains(name))pc.SelectedItem=name;else chooseHost.SelectedItem=name;select.Close();});
                button.Width=330;button.AutoSize=false;button.Height=44;
                stack.Controls.Add(button);
            }
            select.ShowDialog(this);
            return picked;
        }
        void OpenSetup(bool dep){
            if(Target()=="Auto"){var selected=ChooseTarget();if(selected==null)return;}
            SetupPanel(Target(),dep);
        }
        controls.Controls.Add(Make("Installer  ↗",()=>OpenSetup(false),true));
        controls.Controls.Add(Make(T("Set up SSH","SSH einrichten","SSH kur"),()=>{
            if(Target()=="Auto"){var selected=ChooseTarget();if(selected==null)return;}
            if(Target()==cfg.Local){SetupPanel(cfg.Local,true);return;}
            var win=fleetTiles.Keys.SingleOrDefault(x=>x.Alias==Target());
            if(MessageBox.Show(this,Target()+"\n"+T("Test the saved SSH host key and sign in interactively?","Gespeicherten SSH-Hostschlüssel prüfen und interaktiv anmelden?","SSH anahtarını doğrula ve bağlan?"),
                "OpenSSH",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            if(win!=null)win.Terminal("PowerShell");
            else FleetDesk.Open(Target(),"PowerShell");
        }));
        controls.Controls.Add(Make(T("Install dependencies","Abhängigkeiten installieren","Bağımlılıkları kur"),()=>OpenSetup(true)));
        controls.WrapContents=false;
        foreach(Control v in controls.Controls)if(v is Button btn1)btn1.MinimumSize=new Size(67,32);
        void Adapt(){
            controls.WrapContents=true;
            remote.WrapContents=true;
            first.WrapContents=true;
            foreach(var (bar,idx,h) in new[]{(first,0,47),(controls,2,47),(remote,7,49)}){
                if(!IsHandleCreated)continue;
                int usable=Math.Max(490,panel.ClientSize.Width-panel.Padding.Horizontal-16);
                int rows=1,line=0;
                foreach(Control c in bar.Controls){
                    if(!c.Visible)continue;
                    int occupied=c.Width+c.Margin.Horizontal;
                    if(line+occupied>usable){line=0;rows++;}
                    line+=occupied;
                }
                panel.RowStyles[idx].Height=h*rows;
            }
        }
        panel.Resize+=(_,_)=>Adapt();
        Shown+=(_,_)=>Adapt();
        cards.AutoScroll=true;
        var fold=Make(T("▾  PCs","▾  PCs","▾  PC"),()=>{});
        fold.MinimumSize=new Size(64,32);fold.Margin=new Padding(2);
        remote.Controls.Add(fold);
        var pickViews=Make("▦  "+T("View","Ansicht","Görünüm"),()=>{});
        remote.Controls.Add(pickViews);
        const string layoutFile="dashboard-views.json";
        DashboardViews layout=new(null,false);
        if(!testing)try{layout=Network.Read<DashboardViews>(layoutFile)??layout;}catch(Exception ex){note.Text=ex.Message;}
        var manual=new Dictionary<string,NodeView>(StringComparer.OrdinalIgnoreCase);
        bool AllowedHost(string host)=>!string.IsNullOrWhiteSpace(host)&&host.Length<=200
            && System.Text.RegularExpressions.Regex.IsMatch(host,@"\A[A-Za-z0-9][A-Za-z0-9.-]*\z")
            && Uri.CheckHostName(host) is UriHostNameType.Dns or UriHostNameType.IPv4
            && !addresses.ContainsKey(host)&&!addresses.Values.Contains(host,StringComparer.OrdinalIgnoreCase)
            && !host.Equals(Environment.MachineName,StringComparison.OrdinalIgnoreCase)&&!host.Equals("localhost",StringComparison.OrdinalIgnoreCase);
        void AddManual(string host){
            if(!AllowedHost(host)||manual.ContainsKey(host)||manual.Count>=60)return;
            var view=new NodeView(this,host,host,()=>note.Text=host+" · RDP",()=>OpenRdp(host),msg=>note.Text=msg,T,hints,testing);
            view.Heading.Text=T("Desktop only","Nur Desktop","Yalnız masaüstü")+"  ·  RDP";
            views.Add(view);cards.Controls.Add(view);manual.Add(host,view);
        }
        foreach(string host in (layout.Extra??[]).Take(60))AddManual(host);
        var included=views.Where(v=>layout.Names==null||layout.Names.Contains(v.NodeName,StringComparer.OrdinalIgnoreCase)).ToHashSet();
        bool reduced=layout.Reduced,resizing=false;
        void SaveViews(){
            if(testing)return;
            try{Network.Save(layoutFile,new DashboardViews(included.Count==views.Count?null:included.Select(v=>v.NodeName).ToArray(),reduced,manual.Keys.ToArray()));}
            catch(Exception err){note.Text=err.Message;}
        }
        void ApplyViews(){
            foreach(var v in views)v.Display(included.Contains(v));
            pickViews.Text="▦  "+T("View","Ansicht","Görünüm")+"  "+included.Count+"/"+views.Count;
            fold.Enabled=included.Count>0;
            ScaleCards();Adapt();
        }
        pickViews.Click+=(_,_)=>{
            using var dlg=new Form{Text=T("PC previews","PC-Vorschau","PC önizleme"),StartPosition=FormStartPosition.CenterParent,Size=new Size(525,470),MinimumSize=new Size(470,360),Font=Font};
            var list=new CheckedListBox{Dock=DockStyle.Fill,CheckOnClick=true,IntegralHeight=false};
            foreach(var v in views)list.Items.Add(v.NodeName,included.Contains(v));
            var buttons=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=52};
            foreach(bool all in new[]{true,false})buttons.Controls.Add(Make(all?T("All","Alle","Hepsi"):T("None","Keine","Hiçbiri"),()=>{
                for(int i=0;i<list.Items.Count;i++)list.SetItemChecked(i,all);
            }));
            buttons.Controls.Add(Make("OK",()=>dlg.DialogResult=DialogResult.OK,true));
            buttons.Controls.Add(Make(T("Cancel","Abbrechen","İptal"),()=>dlg.DialogResult=DialogResult.Cancel));
            var row=new FlowLayoutPanel{Dock=DockStyle.Top,Height=50,WrapContents=false,AutoScroll=true};
            var field=new TextBox{Width=200,MaxLength=200,Margin=new Padding(5,9,5,0),PlaceholderText="PC-Name / IPv4"};
            var options=new HashSet<string>(manual.Keys,StringComparer.OrdinalIgnoreCase);
            var remove=Make(T("Remove","Entfernen","Kaldır"),()=>{
                if(list.SelectedItem is string name && options.Remove(name))list.Items.Remove(name);
            });
            remove.Enabled=false;
            list.SelectedIndexChanged+=(_,_)=>remove.Enabled=list.SelectedItem is string name&&options.Contains(name);
            row.Controls.AddRange([field,Make("+ RDP",()=>{
                string host=field.Text.Trim();
                if(!AllowedHost(host)||options.Count>=60||!options.Add(host)){
                    MessageBox.Show(dlg,T("Check the host name or duplicate.","PC-Namen und doppelte Einträge prüfen.","Bilgisayar adını kontrol edin."));return;
                }
                list.SelectedIndex=list.Items.Add(host,true);field.Clear();
            }),remove]);
            dlg.Controls.AddRange([list,buttons,row,new Label{Dock=DockStyle.Top,Height=66,Text=T("Select visible PCs. Hiding a PC disconnects its preview. The eye controls automatic RDP.","Sichtbare PCs wählen. Ausblenden trennt die Vorschau. Das Auge steuert die automatische RDP-Verbindung.","Görünür bilgisayarları seçin. Gizlemek önizlemeyi kapatır. Göz otomatik RDP'yi yönetir.")}]);
            if(dlg.ShowDialog(this)!=DialogResult.OK)return;
            foreach(var pair in manual.Where(x=>!options.Contains(x.Key)).ToArray()){
                pair.Value.Display(false);views.Remove(pair.Value);manual.Remove(pair.Key);
                cards.Controls.Remove(pair.Value);pair.Value.Dispose();
                try{NodeView.Forget(pair.Key);}catch(Exception ex){note.Text=ex.Message;}
            }
            foreach(var host in options)AddManual(host);
            var names=list.CheckedItems.Cast<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            included=views.Where(v=>names.Contains(v.NodeName)).ToHashSet();
            SaveViews();ApplyViews();
        };

        void ScaleCards(){
            if(resizing||cards.ClientSize.Width<80)return;
            resizing=true;
            try{
                int lanes=Math.Clamp(included.Count,1,Math.Max(1,cards.ClientSize.Width/240));
                int span=Math.Clamp((cards.ClientSize.Width-6)/lanes-10,230,620);
                int depth=reduced?0:Math.Clamp((span-16)*9/16,74,Math.Clamp(panel.ClientSize.Height/4,95,258));
                cards.SuspendLayout();
                foreach(var view in included){
                    view.Width=span;view.Height=depth+93;view.Compact(reduced);
                }
                panel.RowStyles[1].Height=included.Count==0?0:depth+106+(lanes<included.Count?SystemInformation.HorizontalScrollBarHeight:0);
                fold.Text=(reduced?"▸":"▾")+"  PCs";
            }finally{cards.ResumeLayout();resizing=false;}
        }
        ApplyViews();
        fold.Click+=(_,_)=>{reduced=!reduced;SaveViews();ScaleCards();Adapt();};
        filter.AccessibleName=T("Search","Software suchen","Ara");
        filter.PlaceholderText=filter.AccessibleName;
        product.AccessibleName="App";
        cards.Resize+=(_,_)=>ScaleCards();
        Shown+=(_,_)=>ScaleCards();
        split.SplitterMoved+=(_,_)=>ScaleCards();

        FormClosed+=(_,_)=>{foreach(var view in views)view.Dispose();};
        foreach(Control item in remote.Controls)if(item is Button btn)PaintButton(btn);

        history.BackColor=Ink;history.ForeColor=Color.FromArgb(188,227,233);history.BorderStyle=BorderStyle.None;history.Font=new Font("Consolas",9.6f);
        note.ForeColor=Sea;
        var search=Row(3);
        filter.PlaceholderText=T("Search software or path","Software oder Pfad suchen","Uygulama veya yol ara");
        search.Controls.Add(filter);
        Table(search);
        panel.Controls.Add(grid,0,4);

        panel.RowStyles[5].SizeType=SizeType.Absolute;panel.RowStyles[5].Height=0;
        var showConsole=Make("▤  "+T("Terminal","Konsole","Terminal"),()=>split.Panel2Collapsed=false,true);
        var terminal=new RightTerminal(history,T,()=>split.Panel2Collapsed=true,cfg.Local);
        split.Panel2.Controls.Add(terminal);
        first.Controls.Add(showConsole);
        showConsole.Visible=false;
        split.Layout+=(_,_)=>{if(Visible&&showConsole.Visible!=split.Panel2Collapsed){showConsole.Visible=split.Panel2Collapsed;Adapt();}};
        split.SplitterMoved+=(_,_)=>Adapt();
        var ssh=new Func<string,ProcessStartInfo>(dest=>{
            Safe.Check(System.Text.RegularExpressions.Regex.IsMatch(dest,@"\A[a-zA-Z0-9_][a-zA-Z0-9._-]{0,80}@[a-zA-Z0-9][a-zA-Z0-9.-]{0,200}\z"),"SSH user@host");
            var login=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"OpenSSH","ssh.exe"));
            foreach(var a in new[]{"-T","-o","StrictHostKeyChecking=yes","-o","BatchMode=yes","-o","ClearAllForwardings=yes","-o","ForwardAgent=no","-o","ConnectTimeout=8",dest})login.ArgumentList.Add(a);
            return login;
        });
        static string WinShell(string mode)=>mode=="CMD"?"cmd.exe /d /q /k chcp 65001":"powershell.exe -NoLogo -NoProfile -NonInteractive -Command -";
        terminal.Register(cfg.Local,RightTerminal.LocalShell);
        if(cfg.Peer!="Fleet")terminal.Register(cfg.Peer,mode=>{
            var p=ssh(destination);p.ArgumentList.Add(WinShell(mode));return p;
        });
        foreach(var f in fleetTiles.Keys)terminal.Register(f.Alias,mode=>{
            var p=f.Connection(true);
            if(f.Kind=="Windows")p.ArgumentList.Add(WinShell(mode));
            return p;
        },f.Kind!="Windows");
        foreach(Control b in remote.Controls){
            if(b is not Button act || act.Tag is not ("PowerShell" or "CMD"))continue;
            act.Text=act.Tag is "CMD"?"CMD  →":"PowerShell  →";
        }
        FormClosing+=(_,e)=>{if(!e.Cancel&&e.CloseReason==CloseReason.UserClosing&&!terminal.CanExit())e.Cancel=true;};
        void OpenEmbedded(string mode){
            if(Target()=="Auto"&&ChooseTarget()==null)return;
            split.Panel2Collapsed=false;
            terminal.Pick(Target(),mode);
        }
        terminalPick=OpenEmbedded;
        panel.Controls.Add(note,0,6);
        void Render(){
            try{
                RefreshFleet();
                foreach(var view in views)view.UpdateView(true);
                var all=new[]{Network.Live(cfg.Local),Network.Live(cfg.Peer)};
                for(int i=0;i<tiles.Count;i++){
                    var node=all[i];
                    var tile=tiles[i];
                    string name=i==0?cfg.Local:cfg.Peer;
                    string descr=node==null?"":node.Products.Count(a=>a.Running)+" "+T("running","aktiv","etkin")+"   /   "+node.Products.Count(a=>a.Startup)+" "+T("startup","Autostart","otomatik");
                    views[i].Brief(descr,node?.Products.Length??0);
                    tile.BackColor=selection==name?Sea:Ink;
                    tile.ForeColor=selection==name?Color.White:node==null?Color.LightSlateGray:MatrixSkin.Mint;
                    tile.Text=node==null?"○  Offline":(node.Ready?"●  Online":"△  "+T("Partial","Teilverfügbar","Kısmi"))+"    "+node.Products.Length+"/6   ·   "+
                        DateTimeOffset.FromUnixTimeSeconds(node.Time).LocalDateTime.ToString("HH:mm:ss")+"   "+node.Activity+
                        "\n"+(node.Products.Any(a=>a.Id=="mining-fleet"&&a.Running)?"Fleet ●":"Fleet ○")+"   ·   Miner "+node.Mining+"   ·   "+(node.Permitted?T("Install allowed","Setup erlaubt","İzinli"):T("View","Lesen","İzle"));
                }
                var current=chooseHost.SelectedIndex>0?chooseHost.Text:selection;
                var nodes=all.OfType<Snapshot>().Concat(extra.Values.Where(v=>Network.Now-v.Time<55)).Where(n=>current=="Auto"||n.Device==current).ToArray();
                var apps=nodes.SelectMany(n=>n.Products).DistinctBy(x=>x.Id).ToArray();
                if(!ids.SequenceEqual(apps.Select(a=>a.Id))){
                    var saved=product.SelectedIndex<0?id:ids[product.SelectedIndex];
                    ids=apps.Select(x=>x.Id).ToArray();
                    product.Items.Clear();product.Items.AddRange(apps.Select(a=>a.Name).ToArray());
                    if(ids.Length>0)product.SelectedIndex=Math.Max(0,Array.IndexOf(ids,saved));
                }
                foreach(var b in actions)b.Enabled=product.SelectedIndex>=0;
                var items=nodes.SelectMany(n=>n.Results.Select(r=>$"{DateTimeOffset.FromUnixTimeSeconds(r.Time).LocalDateTime:HH:mm:ss}   {n.Device}    {r.App}   {r.Verb}   {r.Status}    {r.Key.ToString("N")[..8]}")).OrderDescending().Take(32).ToArray();
                if(!history.Items.Cast<string>().SequenceEqual(items)){history.Items.Clear();history.Items.AddRange(items);}
                string key=current+"|"+filter.Text+string.Join("|",nodes.Select(x=>x.Ready.ToString()+x.Scan+string.Join("",x.Products.Select(p=>p.ToString()))));
                if(key==last)return;
                last=key;
                var rows=new List<string[]>();
                foreach(var n in nodes){
                    foreach(var x in n.Products)rows.Add([n.Device,"SharedSetup",x.Name,x.Version,x.Startup?"ON":"OFF",x.Running?"Running":"–",x.Entry,""]);
                    foreach(var x in n.Inventory)rows.Add([n.Device,x.Group,x.Name,x.Version,"",x.State=="Unknown"?"?":x.State,x.Path,x.Package]);
                }
                foreach(var row in rows.Where(row=>row[1]=="SharedSetup" && nodes.Any(n=>n.Device==row[0]&&!n.Ready)))
                    row[5]=T("Partial","Teilverfügbar","Kısmi");
                raw=rows;
                SortRows(column,reverse);
            }catch(Exception e){note.Text=e.Message;}
        }
        async void Dispatch(string verb){
            if(product.SelectedIndex<0)return;
            if(chooseHost.SelectedIndex==0 && selection=="Auto" && verb is "start" or "enable" or "disable"){
                var saved=ids[product.SelectedIndex];
                if(ChooseTarget()==null)return;
                int index=Array.IndexOf(ids,saved);
                if(index<0){note.Text=T("App unavailable","App fehlt am Ziel","Uygulama eksik");return;}
                product.SelectedIndex=index;
            }
            var target=chooseHost.SelectedIndex>0?chooseHost.Text:selection;
            var windows=fleetTiles.Keys.FirstOrDefault(x=>x.Alias==target && x.Kind=="Windows");
            var name=product.Text;
            var app=ids[product.SelectedIndex];
            if(verb is "enable" or "disable" or "start"){
                var question=verb=="start"?T("Start now?","Jetzt starten?","Şimdi başlat?"):verb=="enable"?
                    T("Start at login?","Bei der Anmeldung starten?","Oturum açıldığında başlat?"):
                    T("Remove login shortcut?","Autostart-Verknüpfung entfernen?","Başlangıç bağlantısını kaldır?");
                if(MessageBox.Show(this,target+" · "+name+"\n"+question,Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            }
            try{note.Text="→ "+(windows==null?Network.Enqueue(target,app,verb)[..12]:await windows.Queue(app,verb))+" · "+verb;Render();}
            catch(Exception e){note.Text=e.Message;}
        }
        pc.SelectedIndexChanged+=(_,_)=>Render();
        filter.TextChanged+=(_,_)=>Render();
        tick.Tick+=(_,_)=>Render();
        Shown+=(_,_)=>{Render();tick.Start();};
        if(testing){
            embeddedTest=()=>{
                Safe.Check(terminal.Controls.Count>0 && split.Panel2.Controls.Count==1);
                Application.DoEvents();ScaleCards();int prior=views[0].Width;
                int distance=split.SplitterDistance;
                split.SplitterDistance=Math.Max(split.Panel1MinSize,distance-128);Application.DoEvents();ScaleCards();
                Safe.Check(views[0].Width<=prior || views[0].Width==230,"Preview scaling "+prior+"/"+views[0].Width+" "+cards.ClientSize.Width+" "+split.SplitterDistance);
                fold.PerformClick();Safe.Check(reduced);
                fold.PerformClick();Safe.Check(!reduced);
                split.SplitterDistance=distance;
                int origin=views.Count;
                foreach(string host in new[]{"first.invalid","second.invalid","third.invalid","third.invalid","--bad","bad/host","a@b"})AddManual(host);
                Safe.Check(views.Count==origin+3,"RDP targets");
                included.Clear();ApplyViews();
                Safe.Check(panel.RowStyles[1].Height==0&&views.All(v=>!v.Visible),"No previews");
                included.Add(views[0]);ApplyViews();
                Safe.Check(views.Count(v=>v.Visible)==1,"Single preview");
                included=views.ToHashSet();ApplyViews();
                Safe.Check(views.All(v=>v.Visible),"Restore previews");
                var session=terminal.CheckInput(cfg.Local);
                while(!session.IsCompleted){Application.DoEvents();Thread.Sleep(30);}
                session.GetAwaiter().GetResult();
                split.Panel2Collapsed=true;Application.DoEvents();
                split.Panel2Collapsed=false;
            };
        }
        FormClosed+=(_,_)=>tick.Dispose();
    }
    Action? embeddedTest;
    public void Exercise(){
        testing=true;
        Show();
        embeddedTest?.Invoke();
        NodeView.CheckControl(this);
        foreach(string host in new[]{Network.Config().Local,Network.Config().Peer,"Auto"}.Where(h=>h!="Fleet")){
            pc.SelectedItem=host;filter.Text="Blender";Application.DoEvents();
            Safe.Check(grid.Rows.Count>0 && product.Items.Count==6,"Missing live inventory "+host);
            filter.Text="";
        }
        pc.SelectedItem="Auto";
        Application.DoEvents();
        foreach(int k in Enumerable.Range(0,8))foreach(bool direction in new[]{false,true}){
            SortRows(k,direction);
            Safe.Check(grid.Rows.Count>0 && grid.Columns[k].HeaderCell.SortGlyphDirection==(direction?SortOrder.Descending:SortOrder.Ascending));
            for(int i=1;i<grid.Rows.Count;i++){
                string? a=grid.Rows[i-1].Cells[k].Value?.ToString();
                string? b=grid.Rows[i].Cells[k].Value?.ToString();
                Safe.Check(StringComparer.CurrentCultureIgnoreCase.Compare(a,b)*(direction?-1:1)<=0,"Sort");
            }
        }
        Safe.Check(views.Count>=1 && ReleaseItem.All.Length==6 && ReleaseItem.All.All(a=>Network.Ids.Contains(a.Id)));
        SetupPanel(Network.Config().Local,true);
        SetupPanel(Network.Config().Peer,false);
        SetupPanel(Network.Config().Peer,true);
        foreach(var a in ReleaseItem.All){
            Safe.Check(a.Hash.Length==64 && a.Url.StartsWith("https://github.com/") && a.Url.Contains("/releases/download/"));
            var req=new Request(Guid.NewGuid(),Network.Config().Local,a.Id,"setup",Network.Now+120);
            HomeInstall.Validate(Network.Config().Local,req);
            foreach(var bad in new[]{req with{App="invalid"},req with{Target="wrong"},req with{Expires=Network.Now-1},req with{Verb="execute"}}){
                bool refused=false;
                try{HomeInstall.Validate(Network.Config().Local,bad);}catch{refused=true;}
                Safe.Check(refused);
            }
        }
        SortRows(2,false);
        Safe.Check(grid.DefaultCellStyle.ForeColor.GetBrightness()>.65 && grid.DefaultCellStyle.BackColor.GetBrightness()<.31);
        Close();
    }
}

internal sealed record DashboardViews(string[]? Names,bool Reduced,string[]? Extra=null);

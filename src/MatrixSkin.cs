using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
namespace SharedSetup;

// Theme the application's own controls. Do not draw over remote pixels, prompts or native pickers.
static class MatrixSkin
{
    internal static readonly Color Night=Color.FromArgb(4,13,13),Surface=Color.FromArgb(8,25,24),
        Line=Color.FromArgb(24,62,54),Mint=Color.FromArgb(105,255,177),Paper=Color.FromArgb(221,246,236),Soft=Color.FromArgb(142,186,171);
    static readonly ConditionalWeakTable<Control,object> styled=new();
    static readonly List<WeakReference<Control>> layers=[];
    static readonly System.Windows.Forms.Timer pulse=new(){Interval=104};
    static bool initialized;
    internal static bool Motion=SystemInformation.IsMenuAnimationEnabled && !SystemInformation.HighContrast;

    static int frame;
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
    static void Frame(Form form){
        if(!form.IsHandleCreated || !OperatingSystem.IsWindowsVersionAtLeast(10,0,22000))return;
        int on=1,bg=0x100e06,fg=0xb1ff69;
        DwmSetWindowAttribute(form.Handle,20,ref on,4);
        DwmSetWindowAttribute(form.Handle,35,ref bg,4);
        DwmSetWindowAttribute(form.Handle,36,ref fg,4);
    }
    internal static void Start(){
        if(initialized||SystemInformation.HighContrast)return;
        initialized=true;
        Application.Idle+=(_,_)=>{
            foreach(var form in Application.OpenForms.OfType<Form>().ToArray())
                if(!form.IsDisposed && !styled.TryGetValue(form,out _))Apply(form);
        };
        pulse.Tick+=(_,_)=>{
            if(!Motion)return;
            frame++;
            for(int i=layers.Count-1;i>=0;i--){
                if(!layers[i].TryGetTarget(out var host) || host.IsDisposed){layers.RemoveAt(i);continue;}
                if(host.Visible&&host.FindForm()?.WindowState!=FormWindowState.Minimized)host.Invalidate(false);
            }
        };
        pulse.Start();
        Application.ApplicationExit+=(_,_)=>pulse.Dispose();
    }
    static void Style(Control c){
        if(c is AxHost)return;
        if(c is DataGridView g){
            g.BackgroundColor=Night;g.GridColor=Line;g.EnableHeadersVisualStyles=false;
            g.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(12,51,43);
            g.ColumnHeadersDefaultCellStyle.ForeColor=Mint;
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor=Line;
            g.DefaultCellStyle.BackColor=Surface;g.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(10,33,30);
            g.DefaultCellStyle.ForeColor=Paper;g.DefaultCellStyle.SelectionBackColor=Color.FromArgb(18,88,64);
            g.DefaultCellStyle.SelectionForeColor=Color.White;return;
        }
        if(c is Button b){
            b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=1;b.FlatAppearance.BorderColor=Line;
            b.FlatAppearance.MouseOverBackColor=Color.FromArgb(22,87,64);
            b.FlatAppearance.MouseDownBackColor=Color.FromArgb(21,96,72);
            bool primary=b.BackColor==Color.Aquamarine || b.BackColor==Color.FromArgb(0,108,100) || b.BackColor==Color.FromArgb(0,113,85);
            b.ForeColor=primary?Night:Mint;b.BackColor=primary?Mint:Surface;
            if(primary){b.FlatAppearance.MouseOverBackColor=Color.FromArgb(151,255,192);b.FlatAppearance.MouseDownBackColor=Color.MediumAquamarine;}
            return;
        }
        if(c is LinkLabel link){link.LinkColor=Mint;link.VisitedLinkColor=Soft;link.ActiveLinkColor=Color.White;}
        if(c is ComboBox drop && drop.DropDownStyle==ComboBoxStyle.DropDownList){
            drop.FlatStyle=FlatStyle.Flat;drop.DrawMode=DrawMode.OwnerDrawFixed;
            drop.BackColor=Surface;drop.ForeColor=Paper;drop.ItemHeight=Math.Max(drop.Font.Height+6,21);
            drop.DrawItem+=(_,evt)=>{
                bool selected=(evt.State&DrawItemState.Selected)!=0;
                using var brush=new SolidBrush(selected?Line:Surface);
                evt.Graphics.FillRectangle(brush,evt.Bounds);
                var rect=evt.Bounds;rect.X+=4;rect.Width-=4;
                string val=evt.Index>=0&&evt.Index<drop.Items.Count?drop.Items[evt.Index]?.ToString()??"":drop.Text;
                TextRenderer.DrawText(evt.Graphics,val,drop.Font,rect,selected?Mint:Paper,TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            };
            return;
        }
        if(c is TextBoxBase or ListBox or ComboBox or TreeView or ListView or CheckedListBox){
            c.ForeColor=Paper;c.BackColor=Color.FromArgb(4,19,17);
            if(c is ComboBox cb)cb.FlatStyle=FlatStyle.Flat;
            return;
        }
        if(c is Label or CheckBox or RadioButton or GroupBox){
            if(c.ForeColor!=Color.DarkOrange && c.ForeColor!=Color.OrangeRed && c.ForeColor!=Color.Red)
                c.ForeColor=c.Font.Bold?Mint:Paper;
            c.BackColor=Color.Transparent;
        }else if(c is Panel or Form or TabPage or UserControl){
            c.BackColor=Night;c.ForeColor=Paper;
        }
    }
    internal static void Apply(Control c){
        if(c.IsDisposed||c is AxHost||styled.TryGetValue(c,out _))return;
        styled.Add(c,new object());
        Style(c);
        if(c is Form form){Frame(form);form.HandleCreated+=(_,_)=>Frame(form);}
        if(c is TableLayoutPanel or FlowLayoutPanel or Form || c is Panel && c.Controls.Count>0 && c.Parent is Form){
            layers.Add(new(c));
            typeof(Control).GetProperty("DoubleBuffered",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)?.SetValue(c,true);
            c.Paint+=Pattern;
        }
        if(c is DataGridView or ListBox or ComboBox or TextBoxBase or AxHost)return;
        c.ControlAdded+=(_,args)=>{if(args.Control!=null)Apply(args.Control);};
        foreach(Control child in c.Controls)Apply(child);
    }
    const string Glyphs="01ｳｻﾊｷﾐﾋｰｦﾗﾓｼﾅﾏｹﾜﾀﾘﾖｵﾈﾘﾃﾕｱｲ0123456789Z=:*";
    static void Pattern(object? sender,PaintEventArgs e){
        if(sender is not Control c||c.ClientSize.Height<12)return;
        int m=Math.Max(11,14*c.DeviceDpi/96);
        var g=e.Graphics;
        g.TextRenderingHint=TextRenderingHint.SingleBitPerPixelGridFit;
        using var font=new Font("MS Gothic",m-2,FontStyle.Regular,GraphicsUnit.Pixel);
        using var pen=new SolidBrush(Line);
        int height=c.ClientSize.Height;
        int period=height+m*14;
        for(int x=5,i=0;x<c.ClientSize.Width;x+=m*2,i++){
            int y=(int)(((long)i*i*193+frame*(3+i%5)+(long)i*461)%period);
            for(int a=0;a<11;a++){
                int h=y-a*m;
                if(h<0||h>=height || x>e.ClipRectangle.Right||x+m<e.ClipRectangle.Left)continue;
                int level=(a==0?114:52-a*4);
                pen.Color=Color.FromArgb(4,level,level*2/3);
                g.DrawString(Glyphs[(int)(((long)i*139+frame/6+a*13)%Glyphs.Length)].ToString(),font,pen,x,h,StringFormat.GenericTypographic);
            }
        }
    }
}

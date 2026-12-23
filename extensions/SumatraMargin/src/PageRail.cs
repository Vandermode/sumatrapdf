using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MarginReader {
 internal class RailColors {
    public string background {get;set;}
    public string past {get;set;}
    public string upcoming {get;set;}
    public string active {get;set;}
    public string hover {get;set;}
    public static Color Read(string hex){
        if(hex==null || !System.Text.RegularExpressions.Regex.IsMatch(hex,"^#[a-fA-F0-9]{6}$"))throw new FormatException();
        return ColorTranslator.FromHtml(hex);
    }
    public void Validate(){Read(background);Read(past);Read(upcoming);Read(active);Read(hover);}
 }
 internal class RailStyle {
    public int spacing {get;set;}
    public int length {get;set;}
    public int activeLength {get;set;}
    public int thickness {get;set;}
    public int top {get;set;}
    public int hoverDelay {get;set;}
    public bool preview {get;set;}
    public RailColors light {get;set;}
    public RailColors dark {get;set;}
    public void Validate(){
        light.Validate();dark.Validate();
        if(spacing<6 || spacing>32 || length<3 || length>16 || activeLength<length || activeLength>18 ||
           thickness<1 || thickness>4 || top<6 || top>130 || hoverDelay<60 || hoverDelay>1800)throw new FormatException();
    }
 }
 // Neither window takes keyboard focus. Only a click on the rail navigates.
 internal class PassiveWindow : Form {
    public PassiveWindow(){
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
        DoubleBuffered=true; AutoScaleMode=AutoScaleMode.None;TabStop=false;
    }
    protected override CreateParams CreateParams {
        get{var cp=base.CreateParams;cp.ExStyle|=0x08000000|0x80;return cp;}
    }
    protected override bool ShowWithoutActivation {get{return true;}}
    protected override void WndProc(ref Message m){
        if(m.Msg==0x21){m.Result=new IntPtr(3);return;}
        base.WndProc(ref m);
    }
 }
 internal sealed class PageCard : PassiveWindow {
    public Bitmap Picture;
    public string Label;
    public bool Dark;
    public int Pad,Footer;
    public PageCard(){Text="Page preview";}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.Clear(Dark?Color.FromArgb(36,41,42):Color.White);
        using(var pen=new Pen(Dark?Color.FromArgb(67,76,78):Color.FromArgb(207,215,216)))
            g.DrawRectangle(pen,0,0,Width-1,Height-1);
        if(Picture!=null){
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.DrawImage(Picture,new Rectangle(Pad,Pad,Width-2*Pad,Height-Pad-Footer));
        }
        var box=new Rectangle(0,Height-Footer,Width,Footer);
        using(var font=new Font("Segoe UI",Math.Max(10,Footer*0.435f),FontStyle.Regular,GraphicsUnit.Pixel))
            TextRenderer.DrawText(g,Label,font,box,Dark?Color.WhiteSmoke:Color.FromArgb(51,63,65),
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}
        base.WndProc(ref m);
    }
 }
 internal sealed partial class PageRail : PassiveWindow {
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string name,string caption);
    [StructLayout(LayoutKind.Sequential)]struct CopyData { public IntPtr code; public int size; public IntPtr data; }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessageTimeout(IntPtr h,int m,IntPtr wp,ref CopyData copy,uint flags,uint timeout,out IntPtr answer);
    readonly IntPtr frame;
    readonly HashSet<int> notes=new HashSet<int>();
    public Action<int> NotesClicked;
    public string Document {get{return file;}}
    public int CurrentPage {get{return page;}}
    public void SetNotes(string path,IEnumerable<int> pages){
        if(!String.Equals(file,path,StringComparison.OrdinalIgnoreCase))return;
        notes.Clear();
        foreach(int p in pages)if(p>0 && p<=count)notes.Add(p);
        Invalidate();
    }
    readonly int pid;
    readonly Timer hoverDelay=new Timer();
    readonly PageCard card=new PageCard();
    RailStyle style;
    RailColors colors;
    bool dark,rendering;
    string file="",title="";
    int page,count,over,version,margin,ticks,wheel;
    float scale=1;
    Rectangle area;
    Bitmap cached;
    int cachedPage;
    string cachedFile;
    long modified;
    public PageRail(IntPtr owner){
        frame=owner;pid=Native.Pid(owner);Text="Pages";Cursor=Cursors.Hand;
        hoverDelay.Tick+=delegate{ShowPage();};
        Reload();
    }
    public void Reload(){
        try{
            var next=Program.Json().Deserialize<RailStyle>(File.ReadAllText(Path.Combine(Program.Home,"ui","rail.json")));
            next.Validate();style=next;hoverDelay.Interval=style.hoverDelay;SetTheme(dark);LeavePage();
        }catch(Exception ex){Program.Failure(ex);}
    }
    void SetTheme(bool value){
        dark=value;colors=value?style.dark:style.light;BackColor=RailColors.Read(colors.background);
        card.Dark=value;card.Invalidate();Invalidate();
    }
    int Dip(int n){return Math.Max(1,(int)Math.Round(n*scale));}
    public void ClearDocument(){
        file="";title="";page=count=0;notes.Clear();
        if(cached!=null){cached.Dispose();cached=null;}
        SuspendRail();
    }
    public void SuspendRail(){if(Visible)Hide();LeavePage();}
    public void UpdatePage(string path,string caption,int p,int n){
        if(file!=path || title!=caption || count!=n){ClearDocument();file=path;title=caption;count=n;}
        if(page!=p){page=p;Invalidate();}
    }
    public void Place(string caption,bool isDark){
        if(style==null || page<1 || count<1 || title!=caption){SuspendRail();return;}
        IntPtr canvas=FindWindowEx(frame,IntPtr.Zero,"SUMATRA_PDF_CANVAS",null);
        if(canvas==IntPtr.Zero || !Native.IsWindowVisible(canvas) || Native.Pid(canvas)!=pid){SuspendRail();return;}
        var r=Native.Area(canvas);
        scale=Math.Max(1f,Native.GetDpiForWindow(frame)/96f);
        if(r.Width<Dip(90) || r.Height<Dip(100)){SuspendRail();return;}
        if(isDark!=dark)SetTheme(isDark);
        margin=Dip(9);
        int top=Math.Min(Dip(style.top),r.Height/4);
        int available=r.Height-top-Dip(28)-margin;
        int span=(int)Math.Min(available,Math.Round((count-1d)*style.spacing*scale));
        // Very long PDFs keep one continuous page scale with a bounded number of marks.
        int total=Math.Min(count,1+(int)Math.Floor(span/(5.0*scale)));
        var place=new Rectangle(r.Left+Dip(1),r.Top+top-margin,Dip(notes.Count==0?21:34),span+margin*2+1);
        if(Bounds!=place || r!=area || ticks!=total){area=r;ticks=total;LeavePage();Bounds=place;Invalidate();}
        if(!Visible)Show(new Owner(frame));
    }
    int Pos(int i,int n){return margin+(int)Math.Round((Height-2*margin-1d)*(i-1)/Math.Max(1,n-1));}
    int At(int y){
        double fraction=(y-margin)/(double)Math.Max(1,Height-2*margin-1);
        return 1+(int)Math.Round(Math.Min(1d,Math.Max(0d,fraction))*(count-1));
    }
    void Mark(Graphics g,int y,int len,Color color){
        int w=Dip(len),h=Dip(style.thickness),x=Width-(Dip(21)+w)/2;
        using(var brush=new SolidBrush(color))g.FillRectangle(brush,x,y-h/2,w,h);
    }
    protected override void OnPaint(PaintEventArgs e){
        if(count<1 || colors==null)return;
        var g=e.Graphics;
        int active=Pos(page,count),hot=over==0?-100:Pos(over,count);
        var past=RailColors.Read(colors.past);var upcoming=RailColors.Read(colors.upcoming);
        for(int i=1;i<=ticks;i++){
            int y=Pos(i,ticks);
            if(Math.Abs(y-active)<Dip(3) || Math.Abs(y-hot)<Dip(3))continue;
            Mark(g,y,style.length,y<active?past:upcoming);
        }
        Mark(g,active,style.activeLength,RailColors.Read(colors.active));
        if(over>0)Mark(g,hot,style.activeLength,RailColors.Read(colors.hover));
        if(notes.Count==0)return;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        int x=Dip(8),d=Dip(3);
        using(var ink=new SolidBrush(RailColors.Read(colors.hover))){
            var drawn=new HashSet<int>();
            foreach(int p in notes){
                int y=Pos(p,count);
                if(!drawn.Add(y) || (notes.Contains(page) && Math.Abs(y-active)<Dip(9)))continue;
                g.FillEllipse(ink,x-d,y-d,d*2,d*2);
            }
            // A small speech bubble replaces the dot for the current page.
            if(notes.Contains(page)){
                int w=Dip(6),h=Dip(5);
                g.FillEllipse(ink,x-w,active-h,2*w,2*h);
                g.FillPolygon(ink,new[]{new Point(x-d,active),new Point(x-h,active+w),new Point(x+d,active+d)});
                using(var fill=new SolidBrush(BackColor)){
                    int a=Dip(1);
                    for(int i=-1;i<=1;i++)g.FillEllipse(fill,x+i*d-a,active-a,2*a,2*a);
                }
            }
        }
    }
    int NoteAt(int x,int y){
        if(notes.Count==0 || x>Dip(15))return 0;
        if(notes.Contains(page) && Math.Abs(y-Pos(page,count))<=Dip(6))return page;
        int best=0,dist=Dip(5)+1;
        foreach(int p in notes){
            int delta=Math.Abs(y-Pos(p,count));
            if(delta<dist){best=p;dist=delta;}
        }
        return best;
    }
    void LeavePage(){
        if(over==0 && !card.Visible && !hoverDelay.Enabled)return;
        version++;over=0;wheel=0;hoverDelay.Stop();card.Hide();card.Picture=null;Invalidate();
    }
    void Hover(int p){
        if(p==over || count==0)return;
        version++;over=p;hoverDelay.Stop();card.Hide();card.Picture=null;Invalidate();hoverDelay.Start();
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);int note=NoteAt(e.X,e.Y);Hover(note>0?note:At(e.Y));
    }
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);LeavePage();}
    protected override void OnMouseWheel(MouseEventArgs e){
        base.OnMouseWheel(e);wheel+=e.Delta;
        int delta=wheel/120;
        if(delta!=0){wheel%=120;Hover(Math.Max(1,Math.Min(count,(over>0?over:At(e.Y))-delta)));}
    }
    bool Valid(){
        return !IsDisposed && Visible && count>0 && Native.Pid(frame)==pid && Native.Title(frame)==title &&
            !Native.IsIconic(frame) && Native.IsWindowVisible(frame) && file.IndexOfAny(new[]{'"','\r','\n'})<0;
    }
    protected override void OnMouseClick(MouseEventArgs e){
        base.OnMouseClick(e);
        if(e.Button!=MouseButtons.Left || !Valid())return;
        int note=NoteAt(e.X,e.Y);
        if(note>0 && NotesClicked!=null){LeavePage();NotesClicked(note);return;}
        int p=over>0?over:At(e.Y);
        if(p>=1 && p<=count && Navigate(frame,file,p,null)){page=p;Invalidate();}
        LeavePage();
    }
    internal static string SearchTerm(string text){
        if(String.IsNullOrWhiteSpace(text))return "";
        // GotoPageWord uses raw DDE quoted strings, with no escape syntax. Never pass a
        // quote or a control character. A short first line also works for cross-page text.
        var lines=Regex.Split(text.Trim(),"[\"\\r\\n\\x00-\\x1f]+");
        string term=lines.FirstOrDefault(s=>s.Trim().Length>=6)??lines[0];
        term=Regex.Replace(term.Trim(),@"\s+"," ");
        if(term.Length>240)term=term.Substring(0,240).TrimEnd();
        return term;
    }
    internal static bool Navigate(IntPtr frame,string file,int p,string quote){
        if(p<=0 || String.IsNullOrEmpty(file) || file.IndexOfAny(new[]{'"','\r','\n','\0'})>=0)return false;
        string term=SearchTerm(quote);
        string arg=term==""?"[GotoPage(\""+file+"\","+p+")]":"[GotoPageWord(\""+file+"\","+p+",\""+term+"\")]";
        var info=new CopyData{code=new IntPtr(0x44646557),size=(arg.Length+1)*2,data=Marshal.StringToHGlobalUni(arg)};
        try{
            IntPtr result;
            // Sumatra requires a null wParam for this documented command channel.
            return SendMessageTimeout(frame,0x4A,IntPtr.Zero,ref info,0x22,750,out result)!=IntPtr.Zero && result!=IntPtr.Zero;
        }finally{Marshal.FreeHGlobal(info.data);}
    }
    void Display(Bitmap image){
        card.Picture=image;card.Label=notes.Contains(over)?"Page "+over+"  ·  View notes":"Page "+over+" of "+count;card.Pad=Dip(7);card.Footer=Dip(29);
        int maxH=Math.Min(Dip(204),area.Height-2*card.Pad-card.Footer-Dip(12));
        int maxW=Math.Min(Dip(158),area.Width-Width-2*card.Pad-Dip(12));
        int w=maxW,h=0;
        if(image!=null){
            double ratio=Math.Min(maxW/(double)image.Width,maxH/(double)image.Height);
            w=Math.Max(1,(int)Math.Round(image.Width*ratio));h=Math.Max(1,(int)Math.Round(image.Height*ratio));
        }
        int height=h+card.Footer+(image!=null?card.Pad:0);
        int y=Math.Max(area.Top+Dip(3),Math.Min(Top+Pos(over,count)-height/2,area.Bottom-height-Dip(4)));
        card.Bounds=new Rectangle(Right+Dip(4),y,w+2*card.Pad,height);
        card.Invalidate();
        if(!card.Visible)card.Show(this);
    }
    async void ShowPage(){
        hoverDelay.Stop();
        if(!Valid() || over==0)return;
        if(rendering){hoverDelay.Start();return;}
        if(!style.preview){Display(null);return;}
        var selected=over;var path=file;var serial=version;
        if(path.StartsWith(@"\\",StringComparison.Ordinal)){Display(null);return;}
        long change;
        try{change=File.GetLastWriteTimeUtc(path).Ticks;}catch{Display(null);return;}
        if(cached!=null && cachedFile==path && cachedPage==selected && modified==change){Display(cached);return;}
        Display(null);rendering=true;
        try{
            int w=Dip(225),h=Dip(294);
            var pic=await Task.Run(()=>DrawPage(path,selected,w,h));
            if(pic==null)return;
            if(serial!=version || !Valid()){pic.Dispose();return;}
            if(cached!=null)cached.Dispose();
            cached=pic;cachedFile=path;cachedPage=selected;modified=change;Display(pic);
        }catch{}finally{rendering=false;}
    }
    // Local thumbnail renderer. No page data goes to the chat process.
    static Bitmap DrawPage(string path,int p,int w,int h){
        string tool=Path.Combine(Path.GetDirectoryName(Native.ReaderExe),"sumatrapdf-tool.exe");
        if(!File.Exists(tool) || !File.Exists(path))return null;
        var si=new ProcessStartInfo(tool,"draw -q -w "+w+" -h "+h+" -F png -o - \""+path+"\" "+p){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true
        };
        using(var proc=Process.Start(si))
        using(var buffer=new MemoryStream()){
            try{
                var err=proc.StandardError.ReadToEndAsync();
                var bytes=proc.StandardOutput.BaseStream.CopyToAsync(buffer);
                if(!proc.WaitForExit(4200) || proc.ExitCode!=0 || !Task.WaitAll(new Task[]{err,bytes},1200) || buffer.Length<24)return null;
                buffer.Position=0;
                using(var img=Image.FromStream(buffer))return new Bitmap(img);
            }finally{if(!proc.HasExited)proc.Kill();}
        }
    }
    protected override void Dispose(bool disposing){
        if(disposing){version++;hoverDelay.Dispose();card.Dispose();if(cached!=null)cached.Dispose();}
        base.Dispose(disposing);
    }
 }
}

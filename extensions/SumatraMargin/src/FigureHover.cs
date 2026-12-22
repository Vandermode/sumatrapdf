using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MarginReader {
 internal sealed class FigureCard : PassiveWindow {
    FigureImage image;
    FigureStyle style;
    Rectangle area, content;
    Point origin;
    float scale,zoom;
    int footer;
    bool dark;
    public FigureCard(){Text="Figure preview";}
    protected override CreateParams CreateParams {
        get{var cp=base.CreateParams;cp.ClassStyle|=0x20000;return cp;} // CS_DROPSHADOW
    }
    int D(float n){return (int)Math.Round(n*scale);}
    static GraphicsPath Rounded(RectangleF r,float radius){
        var path=new GraphicsPath();
        float d=2*radius;
        path.AddArc(r.X,r.Y,d,d,180,90);
        path.AddArc(r.Right-d,r.Y,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
        path.AddArc(r.X,r.Bottom-d,d,d,90,90);
        path.CloseFigure();return path;
    }
    public bool Display(IntPtr owner,Rectangle canvas,Point pointer,float dpi,FigureImage source,FigureStyle options,bool isDark){
        area=Rectangle.Intersect(Screen.FromPoint(pointer).WorkingArea,canvas);
        scale=dpi;origin=pointer;style=options;image=source;dark=isDark;zoom=1;
        if(!Place()){Dismiss();return false;}
        if(!Visible)Show(new Owner(owner));
        Invalidate();return true;
    }
    bool Place(){
        int pad=D(9),margin=D(6),offset=D(style.gap);
        footer=style.display=="label"?D(24):0;
        int below=area.Bottom-origin.Y-offset-margin,above=origin.Y-area.Top-offset-margin;
        int maxW=Math.Min(D(style.width*zoom),area.Width-2*(margin+pad));
        int maxH=Math.Min(D(style.height*zoom),Math.Max(above,below)-2*pad-footer);
        if(maxW<D(100) || maxH<D(65))return false;
        var bmp=image.picture;
        double k=Math.Min(maxW/(double)bmp.Width,maxH/(double)bmp.Height);
        k=Math.Min(1,k);
        int w=(int)Math.Round(bmp.Width*k),h=(int)Math.Round(bmp.Height*k);
        if(w<24 || h<12)return false;
        int outerW=w+2*pad,outerH=h+2*pad+footer;
        int x=Math.Max(area.Left+margin,Math.Min(origin.X-outerW/2,area.Right-margin-outerW));
        int y=outerH<=below ? origin.Y+offset : origin.Y-offset-outerH;
        content=new Rectangle(pad,pad,w,h);
        Bounds=new Rectangle(x,y,outerW,outerH);
        using(var r=Rounded(new RectangleF(0,0,Width,Height),D(10)))Region=new Region(r);
        Invalidate();return true;
    }
    public void Dismiss(){
        if(Visible)Hide();
        image=null;
    }
    protected override void OnMouseWheel(MouseEventArgs e){
        if(image!=null && (ModifierKeys&Keys.Control)==Keys.Control){
            zoom=Math.Max(0.6f,Math.Min(1.8f,zoom*(e.Delta>0?1.17f:1f/1.17f)));
            Place();
        }
        base.OnMouseWheel(e);
    }
    protected override void OnPaint(PaintEventArgs e){
        Graphics g=e.Graphics;
        g.Clear(dark?Color.FromArgb(37,39,42):Color.White);
        if(image==null || image.picture==null)return;
        var bmp=image.picture;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode=PixelOffsetMode.Half;
        using(var attributes=new ImageAttributes()){
            attributes.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(bmp,content,0,0,bmp.Width,bmp.Height,GraphicsUnit.Pixel,attributes);
        }
        if(footer>0){
            using(var font=new Font("Segoe UI",D(12),FontStyle.Regular,GraphicsUnit.Pixel))
                TextRenderer.DrawText(g,"Figure "+image.info.number,font,
                    new Rectangle(0,content.Bottom+D(3),Width,footer),dark?Color.Gainsboro:Color.FromArgb(91,101,111),
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
        }
        float line=Math.Max(1,scale);
        using(var border=new Pen(dark?Color.FromArgb(77,81,86):Color.FromArgb(210,216,221),line))
        using(var path=Rounded(new RectangleF(line/2,line/2,Width-line,Height-line),D(10)))
            g.DrawPath(border,path);
    }
 }

 // Look only at a hand cursor over the foreground reader's own document
 // canvas. There is no global input hook and no synthetic clicks or keystrokes.
 internal class FigurePointer {
    [StructLayout(LayoutKind.Sequential)]struct CursorData{public int size,flags;public IntPtr handle;public Point point;}
    [DllImport("user32.dll")]static extern bool GetCursorInfo(ref CursorData data);
    [DllImport("user32.dll")]static extern IntPtr LoadCursor(IntPtr instance,IntPtr id);
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr w,int cmd);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string name,string title);
    [DllImport("user32.dll")]static extern bool ShowWindowAsync(IntPtr h,int cmd);
    readonly IntPtr hand=LoadCursor(IntPtr.Zero,new IntPtr(32649));
    public virtual IntPtr Foreground(int pid){
        IntPtr w=Native.GetForegroundWindow();
        return w!=IntPtr.Zero && Native.Pid(w)==pid && !Native.IsIconic(w) &&
            Native.Class(w)=="SUMATRA_PDF_FRAME" ? w : IntPtr.Zero;
    }
    public virtual IntPtr AtLink(IntPtr frame,out Point p){
        var c=new CursorData{size=Marshal.SizeOf(typeof(CursorData))};
        p=Point.Empty;
        if(!GetCursorInfo(ref c) || c.flags!=1 || c.handle!=hand || Control.MouseButtons!=MouseButtons.None)return IntPtr.Zero;
        p=c.point;
        var w=WindowFromPoint(p);
        return Native.GetParent(w)==frame && Native.Pid(w)==Native.Pid(frame) &&
            Native.Class(w)=="SUMATRA_PDF_CANVAS"?w:IntPtr.Zero;
    }
    public virtual bool OverCard(FigureCard card){
        return card.Visible && card.Bounds.Contains(Cursor.Position) && WindowFromPoint(Cursor.Position)==card.Handle;
    }
    public virtual bool Read(ReaderLink link,Action<string> reply){return link.AskHover(reply);}
    public static void CancelNative(IntPtr frame,IntPtr canvas,int pid){
        if(Native.Pid(frame)!=pid || Native.GetParent(canvas)!=frame || Native.Pid(canvas)!=pid)return;
        // WM_MOUSELEAVE cancels the outstanding native timer for this link.
        // If a slow render lost the race, hide only this frame's old preview.
        Native.PostMessage(canvas,0x02A3,IntPtr.Zero,IntPtr.Zero);
        IntPtr popup=IntPtr.Zero;
        while((popup=FindWindowEx(IntPtr.Zero,popup,"SumatraPDFRefHover",null))!=IntPtr.Zero){
            if(Native.Pid(popup)!=pid || !Native.IsWindowVisible(popup))continue;
            var owner=GetWindow(popup,4);
            if(owner==frame || owner==canvas)ShowWindowAsync(popup,0);
        }
    }
 }

 // One watcher per reader process. The regular panel may host the watcher,
 // or --figures can attach to a reader that is already open, without a panel.
 internal sealed class FigureHover : IDisposable {
    readonly int pid;
    readonly System.Threading.Mutex gate;
    readonly Process host;
    readonly FigurePointer pointer;
    readonly Timer timer=new Timer{Interval=42};
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly FigureCard card=new FigureCard();
    readonly string prefs=Path.Combine(Program.LocalData,@"SumatraPDF\SumatraPDF-settings.txt");
    readonly bool ownLoop;
    IntPtr frame,canvas;
    FigureStyle style;
    ReaderLink link;
    FigureImage image;
    FigurePoint last;
    DateTime configTime,scriptTime,prefsTime;
    long changeCheck,entered,leaveAt,checkAt;
    Point position;
    Rectangle canvasArea;
    string title;
    float scale;
    int generation;
    bool disposed,rendering,ready,dark,permitted,confirmed;
    // Optional interactive shortcut. Start the official reader normally and
    // also handle its forwarding a launch to an existing reader process.
    public static int OpenReader(){
        if(!File.Exists(Native.ReaderExe))return 0;
        using(var p=Process.Start(new ProcessStartInfo(Native.ReaderExe){
            UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(Native.ReaderExe)
        })){
            try{p.WaitForInputIdle(3500);}catch(InvalidOperationException){}
            for(int i=0;i<32;i++){
                var w=Native.GetForegroundWindow();
                if(Native.Class(w)=="SUMATRA_PDF_FRAME"){
                    int owner=Native.Pid(w);
                    if(String.Equals(Native.Exe(owner),Native.ReaderExe,StringComparison.OrdinalIgnoreCase))return owner;
                }
                if(i>=6 && !p.HasExited)return p.Id;
                System.Threading.Thread.Sleep(55);
            }
        }
        return 0;
    }
    public static FigureHover Attach(int pid,bool ownLoop){
        if(pid<1 || !String.Equals(Native.Exe(pid),Native.ReaderExe,StringComparison.OrdinalIgnoreCase) ||
           FileVersionInfo.GetVersionInfo(Native.ReaderExe).FileVersion!="3.7.0.26039")return null;
        bool first;
        var mutex=new System.Threading.Mutex(false,@"Local\SumatraMargin-Figures-"+pid,out first);
        if(!first){mutex.Dispose();return null;}
        try{return new FigureHover(pid,new FigurePointer(),mutex,ownLoop);}
        catch{mutex.Dispose();return null;}
    }
    internal FigureHover(int process,FigurePointer input,System.Threading.Mutex mutex,bool standalone){
        pid=process;host=Process.GetProcessById(pid);pointer=input;gate=mutex;ownLoop=standalone;
        timer.Tick+=delegate{
            try{Tick();}
            catch{Reset();timer.Interval=350;}
        };
        timer.Start();
    }
    void Refresh(){
        changeCheck=clock.ElapsedMilliseconds+1200;
        DateTime config=File.GetLastWriteTimeUtc(FigureStyle.FileName),js=File.GetLastWriteTimeUtc(FigureImage.Script);
        if(style==null || config!=configTime || js!=scriptTime){
            var s=FigureStyle.Read();
            Reset();DropImage();style=s;configTime=config;scriptTime=js;
        }
        DateTime time=File.GetLastWriteTimeUtc(prefs);
        if(time==prefsTime)return;
        bool enabled=false,disabled=false,night=false;
        using(var f=new FileStream(prefs,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        using(var reader=new StreamReader(f,Encoding.UTF8,true)){
            for(int i=0;i<550;i++){
                string line=reader.ReadLine();
                if(line==null || line.StartsWith("FileStates [") || line.StartsWith("SessionData ["))break;
                if(line.StartsWith("CitationHoverDelay = ")){
                    int delay;
                    enabled=int.TryParse(line.Substring(line.IndexOf('=')+1).Trim(),out delay) && delay>=0;
                }
                if(line=="DisableLinks = true")disabled=true;
                if(line=="Theme = Margin Dark" || line=="Theme = Dark")night=true;
            }
        }
        prefsTime=time;dark=night;permitted=enabled && !disabled;
        if(!permitted){Reset();DropImage();}
    }
    void DropImage(){
        card.Dismiss();
        if(image!=null){image.Dispose();image=null;}
    }
    void Reset(){
        if(canvas!=IntPtr.Zero || ready || card.Visible){
            ++generation;card.Dismiss();last=null;ready=confirmed=false;
            canvas=IntPtr.Zero;leaveAt=0;
        }
    }
    void ReleaseLink(){
        if(link!=null){link.Dispose();link=null;}
    }
    void Tick(){
        if(disposed)return;
        if(host.HasExited){
            Dispose();
            if(ownLoop)Application.ExitThread();
            return;
        }
        long now=clock.ElapsedMilliseconds;
        var active=pointer.Foreground(pid);
        if(frame!=active){
            Reset();ReleaseLink();frame=active;
        }
        if(active==IntPtr.Zero){timer.Interval=350;return;}
        if(now>=changeCheck)Refresh();
        if(!permitted || style==null || !style.enabled){Reset();timer.Interval=330;return;}
        timer.Interval=42;
        if(card.Visible && pointer.OverCard(card)){
            if(Native.Title(frame)!=title || Native.Area(canvas)!=canvasArea)Reset();
            else leaveAt=0;
            return;
        }
        Point pt;
        IntPtr at=pointer.AtLink(frame,out pt);
        if(at==IntPtr.Zero){
            if(card.Visible){
                if(leaveAt==0)leaveAt=now+145;
                if(leaveAt>now)return;
            }
            Reset();return;
        }
        leaveAt=0;
        string caption=Native.Title(frame);
        if(caption.IndexOf(".pdf",StringComparison.OrdinalIgnoreCase)<0){Reset();return;}
        var bounds=Native.Area(at);
        if(at!=canvas || caption!=title || bounds!=canvasArea){
            Reset();
            canvas=at;canvasArea=bounds;title=caption;
            position=pt;entered=now;checkAt=now+55;
            scale=Math.Max(1f,Native.GetDpiForWindow(frame)/96f);
        }else if(pt!=position){
            position=pt;confirmed=false;
            checkAt=now;
            if(!ready && !card.Visible){
                // Crossing a link on the way to another paragraph must not
                // spawn the PDF tool. Wait for the cursor to settle first.
                entered=now;
                checkAt=now+55;
            }
        }
        if(link!=null && link.Stale)ReleaseLink();
        if(now>=checkAt && !rendering){
            if(link==null)link=new ReaderLink(frame);
            if(link.Free){
                var seq=generation;
                checkAt=now+325;
                QueryPosition(seq,pt);
            }
        }
        if(ready && confirmed && image!=null && !card.Visible && now-entered>=style.delay){
            card.Display(frame,canvasArea,pt,scale,image,style,dark);
        }
    }
    void QueryPosition(int seq,Point pt){
        pointer.Read(link,delegate(string data){
            if(disposed || seq!=generation || pt!=position || !Here())return;
            try{
                var q=FigurePoint.FromReply(data,title);
                if(q==null){Reset();return;}
                if(image!=null && image.Matches(q) && File.GetLastWriteTimeUtc(q.file).Ticks==image.origin.stamp){
                    if(!confirmed)FigurePointer.CancelNative(frame,canvas,pid);
                    ready=confirmed=true;last=q;return;
                }
                if(ready || card.Visible){card.Dismiss();ready=confirmed=false;entered=clock.ElapsedMilliseconds;last=null;}
                if(q.SamePoint(last))return;
                last=q;
                Render(q,seq);
            }catch{Reset();}
        });
    }
    bool Here(){
        Point p;
        return canvas!=IntPtr.Zero && pointer.Foreground(pid)==frame && pointer.AtLink(frame,out p)==canvas &&
            p==position && Native.Title(frame)==title && Native.Area(canvas)==canvasArea;
    }
    async void Render(FigurePoint q,int seq){
        if(rendering)return;
        rendering=true;
        var options=style;var dpi=scale;
        FigureImage result=null;
        try{
            result=await Task.Run(delegate{return FigureImage.Render(q,options,dpi);});
            if(disposed || seq!=generation || !Here() || result==null)return;
            // Recheck page and PDF coordinates after the asynchronous render.
            // A scroll can put a different link under a stationary pointer.
            DropImage();image=result;result=null;
            checkAt=0;
            if(link!=null && link.Free){checkAt=clock.ElapsedMilliseconds+325;QueryPosition(seq,position);}
        }catch{}
        finally{if(result!=null)result.Dispose();rendering=false;}
    }
    public void Dispose(){
        if(disposed)return;
        disposed=true;
        timer.Stop();timer.Dispose();Reset();DropImage();card.Dispose();
        ReleaseLink();host.Dispose();if(gate!=null)gate.Dispose();
    }
 }
}

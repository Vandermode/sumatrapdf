using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

namespace MarginReader {
 // The native reader's accessibility provider exposes line rectangles in screen
 // coordinates. Query only the visible page of this canvas, only when a note is present.
 internal sealed class PassagePins : IDisposable {
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string name,string caption);
    [DllImport("user32.dll")]static extern int GetScrollPos(IntPtr window,int bar);
    readonly IntPtr frame;
    readonly int pid;
    readonly Action<Citation> open;
    readonly List<Pin> pins=new List<Pin>();
    readonly Wash wash=new Wash();
    string state="";
    bool disposed,working;
    int generation;
    Citation focus;
    DateTime until;
    sealed class Spot {
        public Citation note;
        public Rectangle[] lines;
        public int left;
    }
    sealed class Pin : PassiveWindow {
        public Citation note;
        public Pin(){Text="Go to discussion";Cursor=Cursors.Hand;}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            float u=Width/24f;
            g.ScaleTransform(u,u);
            g.Clear(Color.FromArgb(14,124,107));
            using(var pen=new Pen(Color.White,1.55f)){
                pen.LineJoin=LineJoin.Round;
                using(var path=new GraphicsPath()){
                    path.AddLine(8,6,16,6);path.AddArc(14,6,4,4,-90,90);
                    path.AddLine(18,8,18,14);path.AddArc(14,12,4,4,0,90);
                    path.AddLines(new[]{new Point(16,16),new Point(12,16),new Point(8,19),new Point(8,16)});
                    path.AddArc(6,12,4,4,90,90);path.AddLine(6,14,6,8);path.AddArc(6,6,4,4,180,90);
                    g.DrawPath(pen,path);
                }
                g.DrawLine(pen,9,10,15,10);g.DrawLine(pen,9,13,13,13);
            }
        }
    }
    // Transient and click-through. Never change PDF annotations or the current selection.
    sealed class Wash : PassiveWindow {
        public Wash(){Text="Quoted passage";BackColor=Color.FromArgb(252,203,44);Opacity=.27;}
        protected override CreateParams CreateParams {
            get{var p=base.CreateParams;p.ExStyle|=0x20;return p;}
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}
            base.WndProc(ref m);
        }
    }
    public PassagePins(IntPtr owner,Action<Citation> onClick){frame=owner;pid=Native.Pid(owner);open=onClick;}
    public void Reveal(int page,string text){
        Reset();
        focus=new Citation{page=page,text=text};
        until=DateTime.UtcNow.AddMilliseconds(2000);
    }
    public void Reset(){
        generation++;state="";focus=null;
        foreach(var pin in pins)if(pin.Visible)pin.Hide();
        if(wash.Visible)wash.Hide();
    }
    static string Viewport(IntPtr canvas){
        return Native.Area(canvas).ToString()+"/"+GetScrollPos(canvas,0)+"/"+GetScrollPos(canvas,1);
    }
    public void Tick(){
        if(wash.Visible && DateTime.UtcNow>=until){wash.Hide();focus=null;}
        if(state!="" && (Native.Pid(surface)!=pid || Viewport(surface)!=bounds))Reset();
    }
    IntPtr surface;
    string bounds;
    public async void Update(string file,int page,string zoom,IEnumerable<Citation> notes,int gutter){
        if(disposed || working)return;
        if(focus!=null && DateTime.UtcNow>=until)focus=null;
        var wanted=notes.Where(n=>n.page==page).ToList();
        if(focus!=null && focus.page==page)wanted.Insert(0,focus);
        if(wanted.Count==0){if(state!="")Reset();return;}
        IntPtr canvas=FindWindowEx(frame,IntPtr.Zero,"SUMATRA_PDF_CANVAS",null);
        if(canvas==IntPtr.Zero || Native.Pid(canvas)!=pid || !Native.IsWindowVisible(canvas)){Reset();return;}
        string view=Viewport(canvas);
        string next=file+"\n"+page+"/"+zoom+"/"+view+"/"+gutter;
        if(next==state)return;
        foreach(var pin in pins)if(pin.Visible)pin.Hide();
        if(wash.Visible)wash.Hide();
        surface=canvas;bounds=view;state=next;
        int serial=++generation;working=true;
        try{
            var spots=await Task.Run(()=>Locate(canvas,pid,file,page,wanted));
            if(disposed || generation!=serial || !Native.IsWindowVisible(frame) || Native.IsIconic(frame)
               || Native.Pid(canvas)!=pid || view!=Viewport(canvas))return;
            Place(spots,Native.Area(canvas),gutter);
        }catch{} // The native page jump and the rail work without UI Automation.
        finally{working=false;}
    }
    static List<Spot> Locate(IntPtr canvas,int pid,string file,int page,List<Citation> notes){
        var result=new List<Spot>();
        var root=AutomationElement.FromHandle(canvas);
        if(root.Current.ProcessId!=pid)return result;
        var doc=root.FindFirst(TreeScope.Children,new PropertyCondition(AutomationElement.AutomationIdProperty,"Document"));
        if(doc==null || doc.Current.ProcessId!=pid || !String.Equals(doc.Current.Name,Path.GetFileName(file),StringComparison.OrdinalIgnoreCase))return result;
        var pattern=(TextPattern)doc.GetCurrentPattern(TextPattern.Pattern);
        var seen=new HashSet<string>();
        // Never walk the document tree or request text for offscreen pages.
        foreach(var visible in pattern.GetVisibleRanges()){
            var child=visible.GetChildren().FirstOrDefault();
            if(child==null || child.Current.Name!="Page "+page)continue;
            int left=(int)child.Current.BoundingRectangle.Left;
            foreach(var q in notes){
                if(String.IsNullOrWhiteSpace(q.text) || !seen.Add(q.text))continue;
                if(seen.Count>32)break;
                string term=PageRail.SearchTerm(q.text);
                var match=q.text.Length<=3000?visible.FindText(q.text,false,false):null;
                if(match==null && term!="")match=visible.FindText(term,false,true);
                if(match==null)continue;
                var lines=match.GetBoundingRectangles().Where(r=>!r.IsEmpty && r.Width>0 && r.Height>0)
                    .Select(r=>new Rectangle((int)r.Left,(int)r.Top,(int)Math.Ceiling(r.Width),(int)Math.Ceiling(r.Height))).ToArray();
                if(lines.Length>0)result.Add(new Spot{note=q,lines=lines,left=left});
            }
        }
        return result;
    }
    void Place(List<Spot> spots,Rectangle clip,int gutter){
        int size=(int)Math.Round(21*Math.Max(1,Native.GetDpiForWindow(frame)/96f));
        int used=0;var owner=new Owner(frame);
        foreach(var spot in spots){
            if(focus!=null && spot.note.text==focus.text && DateTime.UtcNow<until){
                var region=new Region();region.MakeEmpty();var box=Rectangle.Empty;
                foreach(var r in spot.lines){
                    Rectangle line=Rectangle.Intersect(clip,r);
                    if(line.IsEmpty)continue;
                    box=box.IsEmpty?line:Rectangle.Union(box,line);
                    region.Union(line);
                }
                if(!box.IsEmpty){
                    region.Translate(-box.X,-box.Y);wash.Bounds=box;wash.Region=region;wash.Show(owner);
                }else region.Dispose();
            }
            var first=spot.lines[0];
            int x=Math.Max(clip.Left+gutter+3,spot.left+5);
            var pos=new Rectangle(x,first.Top+(first.Height-size)/2,size,size);
            if(!clip.Contains(pos) || pos.Right+4>first.Left || pins.Any(p=>p.Visible && p.Bounds.IntersectsWith(pos)))continue;
            if(used==pins.Count){
                var button=new Pin();
                button.Click+=delegate{if(!disposed && button.Visible && Native.Pid(frame)==pid)open(button.note);};
                pins.Add(button);
            }
            Pin pin=pins[used++];pin.note=spot.note;pin.Bounds=pos;
            using(var path=new GraphicsPath()){path.AddEllipse(0,0,size,size);pin.Region=new Region(path);}
            pin.Show(owner);
        }
    }
    public void Dispose(){
        disposed=true;generation++;wash.Dispose();foreach(var pin in pins)pin.Dispose();
    }
 }
}

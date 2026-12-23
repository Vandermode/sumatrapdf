using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
namespace MarginReader {
 internal class Owner : IWin32Window {
    public IntPtr Handle{get;private set;}
    public Owner(IntPtr h){Handle=h;}
 }
 internal partial class Panel : Form {
    readonly IntPtr frame;
    readonly int pid;
    readonly bool knownVersion;
    IntPtr slot;
    WebView2 view;
    readonly System.Windows.Forms.Timer tracker=new System.Windows.Forms.Timer();
    readonly Dictionary<string,Source> sources=new Dictionary<string,Source>();
    readonly Dictionary<string,string> byTitle=new Dictionary<string,string>();
    readonly HashSet<string> openedByUs=new HashSet<string>();
    readonly HashSet<string> activeDocs=new HashSet<string>();
    readonly Queue<object> pending=new Queue<object>();
    readonly Dictionary<string,CancellationTokenSource> jobs=new Dictionary<string,CancellationTokenSource>();
    PageRail rail;
    bool useRail=true,watching;
    Source current;
    bool ready,requested,attach,active,stopping,detached;
    DateTime deadline;
    DateTime lastRead;
    ReaderLink reader;
    string lastTitle="";
    const string Host="margin.sumatra.local";
    const string Page="https://margin.sumatra.local/index.html";
    public Panel(IntPtr hwnd){
        frame=hwnd;pid=Native.Pid(frame);
        knownVersion=FileVersionInfo.GetVersionInfo(Native.ReaderExe).FileVersion=="3.7.0.26039";
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None; Text="Ask Codex · SumatraPDF";
        BackColor=Color.FromArgb(252,252,252);
        tracker.Interval=110; tracker.Tick+=delegate{Follow();}; tracker.Start();
    }
    void AddBrowser(){
        view=new WebView2();
        view.Dock=DockStyle.Fill;view.DefaultBackgroundColor=BackColor; Controls.Add(view);
    }
    protected override CreateParams CreateParams {
        get{var cp=base.CreateParams;cp.ExStyle|=0x80;return cp;}
    }
    protected override bool ShowWithoutActivation {get{return !requested;}}
    bool IsHost(){return Native.IsWindow(frame) && Native.Pid(frame)==pid;}
    bool IsCurrent(string title){return current!=null && title==current.title;}
    public void Present(Source src){
        if(!IsHost() || src.title!=Native.Title(frame))return;
        if(!watching){Watch();watching=true;}
        if(src.pagesOnly)useRail=rail==null || !useRail;
        if(useRail && rail==null){rail=new PageRail(frame);rail.NotesClicked=OpenNotes;}
        if(!useRail && rail!=null){rail.ClearDocument();railPath="";}
        tracker.Interval=useRail||active?110:900;
        lastRead=DateTime.MinValue;
        if(src.pagesOnly){Follow();return;}
        idleVersion++;
        bool oversized=src.quote.Length>96000;
        if(oversized)src.quote="";
        bool reopen=!activeDocs.Contains(src.key) || !Visible;
        if(pins!=null && current!=null && current.key!=src.key)pins.Reset();
        current=src;
        sources[src.key]=new Source{key=src.key,file=src.file,page=src.page,title=src.title,quote=""};
        byTitle[src.title]=src.key;lastTitle=src.title;
        active=true; requested=true;
        activeDocs.Add(src.key);
        Post(new {type="source",id=src.key,file=Path.GetFileName(src.file),page=src.page,first=src.first,last=src.last,quote=src.quote,oversized=oversized,reopen=reopen});
        src.quote="";
        if(view==null){AddBrowser();InitializeBrowser();}
        slot=Native.FindPanel(frame);detached=false;
        if(slot==IntPtr.Zero && knownVersion && IsCurrent(Native.Title(frame))){
            if(!attach && Native.PostMessage(frame,0x111,new IntPtr(432),IntPtr.Zero))openedByUs.Add(src.key);
            attach=true;
            deadline=DateTime.UtcNow.AddSeconds(5);
        } else {attach=false;detached=slot==IntPtr.Zero;}
        Follow();
    }
    void Follow(){
        if(stopping)return;
        if(!IsHost()){Shutdown();return;}
        if(!Native.IsWindowVisible(frame) || Native.IsIconic(frame)){if(Visible)Hide();if(rail!=null)rail.SuspendRail();return;}
        if(pins!=null)pins.Tick();
        var title=Native.Title(frame);
        if(title!=lastTitle){
            lastTitle=title;attach=false;requested=false;railPath="";if(pins!=null)pins.Reset();
            if(rail!=null)rail.ClearDocument();
            lastRead=DateTime.MinValue;
            string k;
            if(!IsCurrent(title) && byTitle.TryGetValue(title,out k) && sources.ContainsKey(k)){
                current=sources[k];
                Post(new {type="switch",id=k});
                active=activeDocs.Contains(k);detached=false;
            }
            slot=IntPtr.Zero;
        }
        TrackDocument(title);
        CheckCodexReturn();
        if(!active || !IsCurrent(title)){if(Visible)Hide();return;}
        if(slot==IntPtr.Zero || !Native.IsWindowVisible(slot) || Native.Pid(slot)!=pid || Native.GetParent(slot)!=frame)slot=Native.FindPanel(frame);
        Rectangle rect;
        if(slot!=IntPtr.Zero){
            rect=Native.Area(slot);attach=false;detached=false;
        }else if((attach && DateTime.UtcNow>=deadline)||detached){
            // Unknown reader builds get a docked overlay without sending any command.
            attach=false;detached=true;openedByUs.Remove(current.key);
            var outer=Native.Area(frame);
            float dpi=Math.Max(1f,Native.GetDpiForWindow(frame)/96f);
            int width=Math.Min((int)(410*dpi),Math.Max((int)(270*dpi),outer.Width/2));
            rect=Rectangle.FromLTRB(outer.Right-width-(int)(7*dpi),outer.Top+(int)(113*dpi),outer.Right-(int)(7*dpi),outer.Bottom-(int)(10*dpi));
        }else{
            if(Visible)Hide();
            return;
        }
        if(!ready)return;
        if(rect.Width<100 || rect.Height<100){if(Visible)Hide();return;}
        if(Bounds!=rect)Bounds=rect;
        if(!Visible){
            var focus=Native.GetForegroundWindow();
            if(focus!=IntPtr.Zero && Native.Pid(focus)!=pid && focus!=Handle)requested=false;
            // Reloading a saved PDF can briefly destroy the dock or clear the foreground.
            // Reattach to the reader's visible dock without activating the panel.
            if(!requested && Native.Pid(focus)!=pid && !(focus==IntPtr.Zero && slot!=IntPtr.Zero && activeDocs.Contains(current.key)))return;
            Show(new Owner(frame));
        }
        if(requested){
            requested=false;Activate();view.Focus();Post(new {type="focus"});
        }
    }
    void TrackDocument(string title){
        if(!knownVersion || (!active && !useRail && activeDocs.Count==0))return;
        if(title.IndexOf(".pdf",StringComparison.OrdinalIgnoreCase)<0){
            if(rail!=null)rail.SuspendRail();
            return;
        }
        bool track=useRail && rail!=null;
        if(track)rail.Place(title,currentPalette=="dark");
        int interval=track?210:750;
        if((DateTime.UtcNow-lastRead).TotalMilliseconds<interval)return;
        IntPtr fg=Native.GetForegroundWindow();
        bool foreground=fg==frame || fg==Handle || (fg!=IntPtr.Zero && Native.Pid(fg)==Native.Pid(Handle));
        if(!foreground && lastRead!=DateTime.MinValue)return;
        lastRead=DateTime.UtcNow;
        try{
            if(reader!=null && reader.Stale){reader.Dispose();reader=null;}
            if(reader==null)reader=new ReaderLink(frame);
            if(!reader.Free)return;
            reader.Ask(false,delegate(string msg){
                if(stopping || !IsHost() || title!=Native.Title(frame) || Native.IsIconic(frame) || !Native.IsWindowVisible(frame))return;
                string path=ReaderLink.PathOf(msg);
                if(!path.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase) || !Path.IsPathRooted(path))return;
                string name=Path.GetFileName(path);
                if(!title.StartsWith(name+" - ",StringComparison.OrdinalIgnoreCase) && !title.StartsWith(path+" - ",StringComparison.OrdinalIgnoreCase) && !title.EndsWith(" - "+name,StringComparison.OrdinalIgnoreCase))return;
                var m=System.Text.RegularExpressions.Regex.Match(msg,@"(?m)^page: (\d+)\r?\npageCount: (\d+)");
                int page,n;
                if(!m.Success || !int.TryParse(m.Groups[1].Value,out page) || !int.TryParse(m.Groups[2].Value,out n) || page<1 || page>n)return;
                if(rail!=null && useRail){
                    rail.UpdatePage(path,title,page,n);
                    TrackNotes(path);
                    rail.Place(title,currentPalette=="dark");
                }
                if(current==null)return;
                if(!String.Equals(path,current.file,StringComparison.OrdinalIgnoreCase)){
                    string key=Source.Digest(path);
                    if(activeDocs.Contains(key) && sources.ContainsKey(key)){
                        current=sources[key];current.title=title;byTitle[title]=key;
                        active=true;detached=false;slot=IntPtr.Zero;
                        if(pins!=null)pins.Reset();
                        Post(new{type="switch",id=key});
                    }else if(Native.GetForegroundWindow()==frame && active && IsCurrent(title)){
                        active=false;Hide();
                    }
                    return;
                }
                // Saving can also update the caption. DDE has just confirmed the full path.
                if(activeDocs.Contains(current.key) && !IsCurrent(title)){
                    current.title=title;sources[current.key].title=title;byTitle[title]=current.key;
                }
                if(!active && activeDocs.Contains(current.key) && IsCurrent(title))active=true;
                if(!active || !IsCurrent(title))return;
                UpdatePins(path,page,msg);
                if(page==current.page)return;
                current.page=page;sources[current.key].page=page;
                Post(new{type="page",id=current.key,page=page});
            });
        }catch{}
    }
    void Dismiss(){
        if(current==null)return;
        activeDocs.Remove(current.key);
        active=false;requested=false;attach=false;Hide();
        if(openedByUs.Remove(current.key) && IsHost() && IsCurrent(Native.Title(frame)) && Native.FindPanel(frame)!=IntPtr.Zero && knownVersion)
            Native.PostMessage(frame,0x111,new IntPtr(646),IntPtr.Zero);
    }
    protected override void OnFormClosing(FormClosingEventArgs e){
        if(e.CloseReason==CloseReason.UserClosing && !stopping && IsHost()){e.Cancel=true;Dismiss();return;}
        base.OnFormClosing(e);
    }
    void Shutdown(){
        if(stopping)return;
        stopping=true;tracker.Stop();tracker.Dispose();
        Unwatch();
        if(rail!=null)rail.Dispose();
        if(pins!=null)pins.Dispose();
        if(reader!=null)reader.Dispose();
        foreach(var c in jobs.Values)c.Cancel();
        foreach(var c in reads.Values)c.Cancel();
        Hide();if(view!=null)view.Dispose();Application.ExitThread();
    }
    async void InitializeBrowser(){
        try{
            var opts=new CoreWebView2EnvironmentOptions("--disable-extensions --disable-background-networking");
            var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Program.Data,"Browser"),opts);
            if(stopping)return;
            await view.EnsureCoreWebView2Async(env);
            if(stopping)return;
            var web=view.CoreWebView2;
            var s=web.Settings;
            s.AreDevToolsEnabled=false;s.AreHostObjectsAllowed=false;s.AreDefaultContextMenusEnabled=false;
            s.AreDefaultScriptDialogsEnabled=false;s.IsStatusBarEnabled=false;s.IsZoomControlEnabled=false;
            s.AreBrowserAcceleratorKeysEnabled=false;s.IsWebMessageEnabled=true;
            web.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
            web.WebResourceRequested+=LocalResource;
            web.NavigationStarting+=delegate(object sender,CoreWebView2NavigationStartingEventArgs e){if(e.Uri!=Page)e.Cancel=true;};
            web.FrameNavigationStarting+=delegate(object sender,CoreWebView2NavigationStartingEventArgs e){e.Cancel=true;};
            web.NewWindowRequested+=delegate(object sender,CoreWebView2NewWindowRequestedEventArgs e){e.Handled=true;};
            web.PermissionRequested+=delegate(object sender,CoreWebView2PermissionRequestedEventArgs e){e.State=CoreWebView2PermissionState.Deny;};
            web.DownloadStarting+=delegate(object sender,CoreWebView2DownloadStartingEventArgs e){e.Cancel=true;};
            web.WebMessageReceived+=Message;
            web.Navigate(Page);
        }catch(Exception e){Program.Failure(e);Dismiss();Shutdown();}
    }
    void Post(object msg){
        if(stopping)return;
        if(!ready){pending.Enqueue(msg);return;}
        try{
            var codec=Program.Json();codec.MaxJsonLength=Int32.MaxValue;
            view.CoreWebView2.PostWebMessageAsJson(codec.Serialize(msg));
        }
        catch(Exception e){Program.Failure(e);}
    }
    internal sealed class Query {
        public string op{get;set;}
        public string id{get;set;}
        public string prompt{get;set;}
        public string model{get;set;}
        public string effort{get;set;}
        public string context{get;set;}
        public string state{get;set;}
        public string thread{get;set;}
        public string target{get;set;}
        public int page{get;set;}
    }
    async void Message(object sender,CoreWebView2WebMessageReceivedEventArgs e){
        if(stopping || e.Source!=Page)return;
        try{
            var q=Program.Json().Deserialize<Query>(e.WebMessageAsJson);
            if(q==null)return;
            if(q.op=="ready"){
                if(ready)return;
                ready=true;
                Post(new {type="config",palette=currentPalette,preferred=Agent.Preferred(),models=Agent.Models().Select(x=>new {id=x.Key,label=x.Value}).ToArray()});
                var saved=snapshot;snapshot=null;
                if(saved!=null)Post(new{type="restore",state=saved});
                while(pending.Count>0)Post(pending.Dequeue());
                Follow();
                return;
            }
            if(q.op=="reload"){BeginInvoke(new Action(delegate{ReloadView(q.state,q.context=="idle");}));return;}
            if(q.op=="close"){Dismiss();return;}
            if(q.id==null || current==null)return;
            if(current.key!=q.id && !(q.op=="bind" && sources.ContainsKey(q.id))){
                if(q.op=="send")Post(new{type="error",id=q.id,text="Return to the original PDF to send this message."});
                else Post(new{type="readError",id=q.id,op=q.op,text="Return to the original PDF and try again."});
                return;
            }
            CancellationTokenSource cancel;
            if(q.op=="stop"){if(jobs.TryGetValue(q.id,out cancel))cancel.Cancel();return;}
            if(jobs.ContainsKey(q.id) && q.op!="jump")return;
            if(q.op!="send"){await ReadingAction(q);return;}
            if(!Visible || !IsHost() || !IsCurrent(Native.Title(frame))){
                Post(new{type="error",id=q.id,text="The PDF changed. Check your selection and try again."});return;
            }
            var doc=sources[q.id];
            if(string.IsNullOrWhiteSpace(q.prompt) || q.prompt.Length>100000){
                Post(new{type="error",id=q.id,text="Shorten the selection or message and try again."});return;
            }
            cancel=new CancellationTokenSource();
            jobs[q.id]=cancel;
            Agent.Reply reply=null;string error=null;
            Paper paper;papers.TryGetValue(q.id,out paper);
            IProgress<string> progress=new Progress<string>(delegate(string v){
                CancellationTokenSource currentJob;
                if(jobs.TryGetValue(q.id,out currentJob) && currentJob==cancel)Post(new{type="progress",id=q.id,text=v});
            });
            try{
                if(paper==null || reads.ContainsKey(q.id) || !await ConfirmDocument(doc,0))
                    throw new Agent.UserError("Return to this PDF and refresh before sending.");
                reply=await Task.Run(()=>SendToPaper(paper,q,cancel.Token,progress.Report));
                StorePassages(q.id,ReadingTurn.Parse(q.prompt).quotes,true);
                Remember(q.id,paper,paper.Read());
            }catch(OperationCanceledException){error="Stopped.";}
            catch(Exception exc){error=exc is Agent.UserError?exc.Message:"Could not finish the request. Check the Codex CLI and try again.";}
            finally{jobs.Remove(q.id);cancel.Dispose();}
            if(error==null)Post(new{type="answer",id=q.id,text=reply.text,thread=reply.session});
            else{
                bool stale=false;
                if(paper!=null)try{
                    var links=paper.Read();
                    stale=links.active!=q.thread && q.thread!="" || !paper.Unchanged();
                    if(!stale)Remember(q.id,paper,links);
                }catch{stale=true;}
                Post(new{type="error",id=q.id,text=error,stale=stale});
            }
            if(!stopping && jobs.Count==0){
                if(Visible && uiDirty)debounce.Start();
                if(!Visible)ScheduleRelease();
            }
        }catch(Exception exc){Program.Failure(exc);}
    }
 }
}

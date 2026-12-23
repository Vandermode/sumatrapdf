using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MarginReader {
 internal partial class Panel {
    readonly Dictionary<string,Paper> papers=new Dictionary<string,Paper>();
    readonly Dictionary<string,string> cursors=new Dictionary<string,string>();
    readonly Dictionary<string,CancellationTokenSource> reads=new Dictionary<string,CancellationTokenSource>();
    readonly Dictionary<string,Task<Paper>> lookingUp=new Dictionary<string,Task<Paper>>();
    async Task<Paper> Identify(string id,string path){
        Task<Paper> existing;
        if(lookingUp.TryGetValue(id,out existing))return await existing;
        Paper cached;papers.TryGetValue(id,out cached);
        var reading=Task.Run(()=>cached!=null && cached.Unchanged()?cached:new Paper(path));
        lookingUp.Add(id,reading);
        try{return await reading;}finally{lookingUp.Remove(id);}
    }
    readonly Dictionary<string,List<Citation>> passages=new Dictionary<string,List<Citation>>();
    PassagePins pins;
    void StorePassages(string id,IEnumerable<Citation> quotes,bool append){
        List<Citation> items;
        if(!append || !passages.TryGetValue(id,out items))passages[id]=items=new List<Citation>();
        items.AddRange(quotes);
        if(current!=null && current.key==id){
            if(pins!=null)pins.Reset();
            lastRead=DateTime.MinValue;
        }
    }
    void UpdatePins(string path,int page,string msg){
        List<Citation> items;
        if(!Visible || !passages.TryGetValue(current.key,out items) || items.Count==0)return;
        if(pins==null)pins=new PassagePins(frame,delegate(Citation q){
            if(current!=null && Visible && IsCurrent(Native.Title(frame)))Post(new{type="note",id=current.key,page=q.page,text=q.text});
        });
        string zoom=Regex.Match(msg,@"(?m)^zoom: ([^\r\n]+)").Groups[1].Value;
        pins.Update(path,page,zoom,items,rail!=null && rail.Visible?rail.Width:0);
    }
    string railPath="",returning="";
    bool away;
    static int[] Marked(Links links){
        var t=links.Find(links.active);
        return t==null?new int[0]:t.pages;
    }
    void Remember(string id,Paper paper,Links links){
        if(stopping)return;
        papers[id]=paper;
        if(rail!=null)rail.SetNotes(paper.file,Marked(links));
        Post(new{type="binding",id=id,fingerprint=paper.key,thread=links.active,
             links=links.threads.Select(t=>new{id=t.id,touched=t.touched}).ToArray()});
    }
    // Pages alone may show saved marks, but never launches Codex or a WebView.
    async void TrackNotes(string path){
        if(path==railPath)return;
        railPath=path;
        string id=Source.Digest(path);
        if(reads.ContainsKey(id) || !Directory.Exists(Path.Combine(Program.Data,"Papers")))return;
        try{
            var paper=await Identify(id,path);
            if(stopping || rail==null || rail.Document!=path || reads.ContainsKey(id) || jobs.ContainsKey(id))return;
            if(!papers.ContainsKey(id))papers[id]=paper;
            rail.SetNotes(path,Marked(paper.Read()));
        }catch{} // A missing or temporarily locked index must not break page navigation.
    }
    void OpenNotes(int page){
        if(stopping || rail==null || rail.Document=="")return;
        var path=rail.Document;string id=Source.Digest(path);
        if(!Visible || !active || current==null || current.key!=id)
            Present(new Source{file=path,key=id,page=rail.CurrentPage,title=Native.Title(frame),quote=""});
        Post(new{type="note",id=id,page=page});
    }
    void CheckCodexReturn(){
        if(returning=="" || !Visible)return;
        IntPtr fg=Native.GetForegroundWindow();
        if(fg!=frame && fg!=Handle && Native.Pid(fg)!=Native.Pid(Handle)){away=true;return;}
        if(!away || current==null || current.key!=returning || reads.ContainsKey(returning) || jobs.ContainsKey(returning))return;
        Post(new{type="refresh",id=returning});returning="";away=false;
    }
    async Task<bool> ConfirmDocument(Source doc,int page){
        if(stopping || !Visible || current==null || doc.key!=current.key || !IsHost() || !IsCurrent(Native.Title(frame)))return false;
        if(!knownVersion)return page==0;
        // A title is not a unique identity: different folders can contain identically named PDFs.
        var response=new TaskCompletionSource<string>();
        using(var link=new ReaderLink(frame)){
            if(!link.Ask(false,s=>response.TrySetResult(s)))return false;
            if(await Task.WhenAny(response.Task,Task.Delay(1000))!=response.Task)return false;
            string msg=response.Task.Result;
            if(!String.Equals(ReaderLink.PathOf(msg),doc.file,StringComparison.OrdinalIgnoreCase))return false;
            int count;
            return !stopping && current.key==doc.key && (page==0 ||
                (int.TryParse(Regex.Match(msg,@"(?m)^pageCount: (\d+)").Groups[1].Value,out count) && page>=1 && page<=count));
        }
    }
    internal static Agent.Reply SendToPaper(Paper paper,Query q,CancellationToken stop,Action<string> progress){
        using(paper.Lock()){
            paper.Verify();
            Links links=paper.Read();links.Check(q.thread);
            var previous=links.Find(links.active);
            if(previous!=null){
                // Some CLI versions start a fresh chat when resume cannot find the old one.
                using(var history=new CodexHistory(stop))history.Verify(previous.id);
            }
            var pages=ReadingTurn.Parse(q.prompt).Pages().ToArray();
            paper.Verify();stop.ThrowIfCancellationRequested();
            string reference=paper.ReferenceKey;
            bool mention=previous==null || previous.pathKey!=reference;
            var reply=Agent.Answer(paper.file,q.prompt,q.model,q.effort,links.active,mention,stop,progress,delegate(string thread){
                // The link survives cancellation, closing the reader, and an interrupted first answer.
                if(previous==null){links.Select(thread);paper.Save(links);}
            });
            var entry=links.Select(reply.session);
            entry.pages=entry.pages.Concat(pages).Distinct().OrderBy(p=>p).ToArray();
            entry.pathKey=reference;paper.Save(links);
            return reply;
        }
    }
    internal static TurnPage LoadHistory(Paper paper,Query q,string cursor,CancellationToken stop,out Links links){
        paper.Verify();
        links=paper.Read();
        bool link=q.op=="link",reset=q.op=="reset",older=q.op=="more" || q.op=="all";
        if(q.op!="bind")links.Check(q.thread);
        string id=link?Paper.ThreadId(q.target):reset?"":links.active;
        var result=new TurnPage();
        if(id!=""){
            using(var client=new CodexHistory(stop)){
                client.Verify(id);
                if(q.op=="all")result.turns=client.All(id,cursor);
                else result=client.Page(id,older?cursor:null);
            }
        }
        stop.ThrowIfCancellationRequested();
        var item=links.Find(id);
        var pages=result.turns.Where(t=>t.answer!="").SelectMany(t=>t.Pages());
        if(item!=null && (older || result.cursor!=""))pages=pages.Concat(item.pages);
        var marks=pages.Distinct().OrderBy(p=>p).ToArray();
        if(reset || link || (item!=null && !item.pages.SequenceEqual(marks))){
            using(paper.Lock()){
                paper.Verify();
                var latest=paper.Read();latest.Check(links.active);
                if(reset || link)latest.Select(id);
                if(id!="")latest.Find(id).pages=marks;
                paper.Save(latest);links=latest;
            }
        }
        return result;
    }
    async Task SaveNotes(Paper paper,Query q,CancellationToken token){
        string text=await Task.Run(delegate{
            paper.Read().Check(q.thread);
            using(var client=new CodexHistory(token)){
                client.Verify(q.thread);
                return CodexHistory.Markdown(paper.file,q.thread,client.All(q.thread,null));
            }
        });
        if(stopping || !Visible || current.key!=q.id)return;
        using(var save=new SaveFileDialog{Title="Export reading notes",Filter="Markdown (*.md)|*.md",
          FileName=Path.GetFileNameWithoutExtension(paper.file)+" - Notes.md",DefaultExt="md",OverwritePrompt=true,RestoreDirectory=true}){
            if(save.ShowDialog(this)!=DialogResult.OK)return;
            if(!Path.GetExtension(save.FileName).Equals(".md",StringComparison.OrdinalIgnoreCase))throw new Agent.UserError("Choose a Markdown (.md) file.");
            await Task.Run(()=>File.WriteAllText(save.FileName,text,new UTF8Encoding(false)));
            Post(new{type="notice",id=q.id,text="Notes exported"});
        }
    }
    async Task ReadingAction(Query q){
        var doc=sources[q.id];
        if(q.op=="jump"){
            if(q.page>0 && await ConfirmDocument(doc,q.page) && PageRail.Navigate(frame,doc.file,q.page,q.prompt)){
                if(pins!=null && !String.IsNullOrEmpty(q.prompt))pins.Reveal(q.page,q.prompt);
                lastRead=DateTime.MinValue;return;
            }
            Post(new{type="notice",id=q.id,text="Reopen this PDF to jump to the passage."});return;
        }
        if(reads.ContainsKey(q.id))return;
        var cancel=new CancellationTokenSource();reads.Add(q.id,cancel);
        Paper paper;papers.TryGetValue(q.id,out paper);
        try{
            if(q.op=="bind"){
                paper=await Identify(q.id,doc.file);
                Remember(q.id,paper,paper.Read());
            }
            if(paper==null)throw new Agent.UserError("Refresh this PDF to reconnect the chat.");
            if(q.op=="open" || q.op=="export" || q.op=="earlier"){
                await Task.Run(()=>paper.Verify());
                if(stopping || current==null || current.key!=q.id){Post(new{type="done",id=q.id});return;}
                if(q.op=="open"){
                    paper.Read().Check(q.thread);
                    Process.Start(new ProcessStartInfo("codex://threads/"+Paper.ThreadId(q.thread)){UseShellExecute=true});
                    returning=q.id;away=false;
                }else if(q.op=="export")await SaveNotes(paper,q,cancel.Token);
                else{
                    var matches=await Task.Run(delegate{using(var c=new CodexHistory(cancel.Token))return c.Earlier(paper.file);});
                    Post(new{type="earlier",id=q.id,matches=matches});
                }
                Post(new{type="done",id=q.id});return;
            }
            if(q.op!="bind" && q.op!="link" && q.op!="reset" && q.op!="more" && q.op!="all")return;
            string cursor;cursors.TryGetValue(q.id,out cursor);
            Links links=null;
            var page=await Task.Run(()=>LoadHistory(paper,q,cursor,cancel.Token,out links));
            if(stopping)return;
            StorePassages(q.id,page.turns.Where(t=>t.answer!="").SelectMany(t=>t.quotes),q.op=="more" || q.op=="all");
            cursors[q.id]=page.cursor;
            Remember(q.id,paper,links);
            // Bound WebView messages even when Notes requests many pages at once.
            const int batchSize=12;
            for(int i=0;i<page.turns.Count-batchSize;i+=batchSize)
                Post(new{type="historyChunk",id=q.id,turns=page.turns.GetRange(i,batchSize)});
            int tail=page.turns.Count==0?0:(page.turns.Count-1)/batchSize*batchSize;
            Post(new{type="history",id=q.id,op=q.op,turns=page.turns.Skip(tail).ToArray(),more=page.cursor!=""});
        }catch(Exception ex){
            if(stopping)return;
            string message=ex is Agent.UserError?ex.Message:q.op=="open"?"Check that the Codex desktop app is installed.":
                q.op=="export"?"Could not export this chat. Try another location.":"Could not load this chat. Check Codex CLI and refresh.";
            Post(new{type="readError",id=q.id,op=q.op,text=message});
        }finally{
            reads.Remove(q.id);cancel.Dispose();
            if(!stopping && reads.Count==0){
                if(Visible && uiDirty)debounce.Start();
                if(!Visible)ScheduleRelease();
            }
        }
    }
 }
}

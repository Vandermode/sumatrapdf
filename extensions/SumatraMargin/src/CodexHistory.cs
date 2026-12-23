using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace MarginReader {
 internal sealed class Citation {
    public int page,end;
    public string text;
 }
 internal sealed class ReadingTurn {
    public string key,question="",answer="",error="";
    public List<Citation> quotes=new List<Citation>();
    static readonly Regex reference=new Regex(@"^> \*\*pp?\. ([1-9]\d{0,6})(?:[–-]([1-9]\d{0,6}))?\*\*$");
    public static ReadingTurn Parse(string raw){
        var t=new ReadingTurn();
        var lines=raw.Replace("\r\n","\n").Replace('\r','\n').Split('\n');
        int start=0;
        if(lines.Length>=3 && lines[0].StartsWith("@") && lines[0].EndsWith(".pdf",StringComparison.OrdinalIgnoreCase)
           && lines[1]=="" && Regex.IsMatch(lines[0],@"^@(?:[A-Za-z]:[\\/]|\\\\)"))start=2;
        // Recover only the Add to chat prefix. Everything following it is the user's own text.
        while(start+2<lines.Length){
            Match m=reference.Match(lines[start]);
            if(!m.Success)break;
            int p=int.Parse(m.Groups[1].Value),end=m.Groups[2].Success?int.Parse(m.Groups[2].Value):p;
            if(end<p)break;
            int j=start+1;
            var text=new List<string>();
            while(j<lines.Length && lines[j].StartsWith("> ",StringComparison.Ordinal))text.Add(lines[j++].Substring(2));
            if(text.Count==0 || j+1>=lines.Length || lines[j]!="")break;
            t.quotes.Add(new Citation{page=p,end=end,text=String.Join("\n",text)});
            start=j+1;
        }
        t.question=String.Join("\n",lines,start,lines.Length-start);
        return t;
    }
    public IEnumerable<int> Pages(){
        foreach(var q in quotes){
            yield return q.page;
            // Never allocate a huge rail index for a page range typed by hand.
            if(q.end-q.page<=128)for(int p=q.page+1;p<q.end;p++)yield return p;
            if(q.end>q.page)yield return q.end;
        }
    }
    public static ReadingTurn From(Map turn){
        var user=new List<string>();var replies=new List<string>();
        foreach(Map item in CodexHistory.Rows(turn,"items")){
            string kind=Agent.Value(item,"type");
            if(kind=="userMessage"){
                foreach(Map part in CodexHistory.Rows(item,"content")){
                    if(Agent.Value(part,"type")=="text")user.Add(Agent.Value(part,"text"));
                }
            }
            if(kind=="agentMessage" && Agent.Value(item,"phase")!="commentary")replies.Add(Agent.Value(item,"text"));
        }
        var t=Parse(String.Join("\n",user));
        t.key=Agent.Value(turn,"id");t.answer=String.Join("\n\n",replies).Trim();
        if(t.answer=="" && t.question=="" && t.quotes.Count==0)return null;
        if(t.answer==""){
            switch(Agent.Value(turn,"status")){
                case "inProgress":t.error="In progress in Codex. Refresh to see the reply.";break;
                case "interrupted":t.error="Stopped.";break;
                case "failed":t.error="This request failed in Codex.";break;
                default:t.error="No text response in this turn.";break;
            }
        }
        return t;
    }
 }
 internal sealed class TurnPage {
    public List<ReadingTurn> turns=new List<ReadingTurn>();
    public string cursor="";
 }
 // Short-lived stdio client. These are read-only history methods, never model turns.
 internal sealed class CodexHistory : IDisposable {
    readonly Process process;
    readonly StreamWriter input;
    readonly CancellationToken stop;
    readonly System.Web.Script.Serialization.JavaScriptSerializer codec=Program.Json();
    int serial;
    public CodexHistory(CancellationToken token){
        stop=token;stop.ThrowIfCancellationRequested();
        string dir=Path.Combine(Program.Data,"Session");
        Directory.CreateDirectory(dir);
        var si=new ProcessStartInfo(Agent.Codex(),"app-server --listen stdio://"){
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=dir,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=new UTF8Encoding(false)};
        si.EnvironmentVariables.Remove("CODEX_THREAD_ID");
        si.EnvironmentVariables.Remove("CODEX_INTERNAL_ORIGINATOR_OVERRIDE");
        process=new Process{StartInfo=si};
        try{
            process.Start();process.BeginErrorReadLine();
            input=new StreamWriter(process.StandardInput.BaseStream,new UTF8Encoding(false)){AutoFlush=true};
            codec.MaxJsonLength=Int32.MaxValue;
            Call("initialize",new{clientInfo=new{name="sumatra_margin",title="SumatraMargin",version="1.0.0"}});
            input.WriteLine(codec.Serialize(new{method="initialized",@params=new{}}));
        }catch{Dispose();throw;}
    }
    internal static IEnumerable<Map> Rows(Map obj,string name){
        object raw;
        if(obj!=null && obj.TryGetValue(name,out raw) && raw is IEnumerable)
            foreach(object item in (IEnumerable)raw)if(item is Map)yield return (Map)item;
    }
    Map Call(string method,object args){
        stop.ThrowIfCancellationRequested();
        int id=++serial;
        input.WriteLine(codec.Serialize(new{id=id,method=method,@params=args}));
        var timer=Stopwatch.StartNew();
        for(;;){
            var pending=process.StandardOutput.ReadLineAsync();
            while(!pending.Wait(100,stop)){
                if(timer.ElapsedMilliseconds>20000)throw new Agent.UserError("Codex history timed out. Refresh to try again.");
            }
            if(pending.Result==null)throw new Agent.UserError("Codex closed before returning this chat. Refresh to try again.");
            Map reply=codec.Deserialize<Map>(pending.Result);
            object messageId;
            if(reply==null || !reply.TryGetValue("id",out messageId) || !id.Equals(messageId))continue;
            var result=Agent.Child(reply,"result");
            if(result==null)throw new Agent.UserError(method=="thread/read"
                ?"Codex cannot open this local thread. Check its ID and Codex profile, or start a new chat."
                :"Could not read this chat. Check your Codex CLI version and refresh.");
            return result;
        }
    }
    public void Verify(string id){
        string threadId=Paper.ThreadId(id);
        var result=Call("thread/read",new{threadId=threadId});
        if(Agent.Value(Agent.Child(result,"thread"),"id")!=threadId)throw new Agent.UserError("The local Codex thread could not be verified.");
    }
    public TurnPage Page(string id,string cursor){
        var result=Call("thread/turns/list",new{threadId=Paper.ThreadId(id),sortDirection="desc",itemsView="full",
            limit=16,cursor=String.IsNullOrEmpty(cursor)?null:cursor});
        if(!result.ContainsKey("data"))throw new Agent.UserError("Codex returned no history data.");
        var page=new TurnPage{cursor=Agent.Value(result,"nextCursor")};
        foreach(var row in Rows(result,"data")){
            var t=ReadingTurn.From(row);
            if(t!=null)page.turns.Add(t);
        }
        page.turns.Reverse();
        return page;
    }
    public List<ReadingTurn> All(string id,string cursor){
        var pages=new List<TurnPage>();var seen=new HashSet<string>();
        do{
            if(!seen.Add(cursor))throw new Agent.UserError("History changed during loading. Refresh and try again.");
            TurnPage page=Page(id,cursor);pages.Add(page);cursor=page.cursor;
        }while(cursor!="");
        pages.Reverse();
        return pages.SelectMany(p=>p.turns).ToList();
    }
    // Explicit import only. Limit lookups to CLI sessions in this companion's working directory.
    public List<object> Earlier(string path){
        string dir=Path.Combine(Program.Data,"Session"),cursor=null;
        var found=new List<object>();var seen=new HashSet<string>();
        do{
            if(!seen.Add(cursor))break;
            var result=Call("thread/list",new{cwd=dir,sourceKinds=new[]{"exec"},limit=50,cursor=cursor,archived=false});
            foreach(var row in Rows(result,"data")){
                var preview=Agent.Value(row,"preview").Replace("\r","");
                if(!String.Equals(Agent.Value(row,"cwd"),dir,StringComparison.OrdinalIgnoreCase) ||
                   !preview.StartsWith("@"+path+"\n\n",StringComparison.OrdinalIgnoreCase))continue;
                var question=ReadingTurn.Parse(preview).question.Trim();
                found.Add(new{id=Paper.ThreadId(Agent.Value(row,"id")),label=question.Length>100?question.Substring(0,100)+"…":question});
            }
            cursor=Agent.Value(result,"nextCursor");
        }while(cursor!="" && found.Count<25);
        return found;
    }
    public static string Markdown(string file,string id,IEnumerable<ReadingTurn> turns){
        var text=new StringBuilder();
        text.Append("# ").AppendLine(Path.GetFileName(file)).AppendLine();
        text.Append("[Open in Codex](codex://threads/").Append(Paper.ThreadId(id)).AppendLine(")").AppendLine();
        foreach(var t in turns){
            var pages=t.quotes.Select(q=>q.page==q.end?"p. "+q.page:"pp. "+q.page+"–"+q.end).Distinct().ToArray();
            text.Append("## ").AppendLine(pages.Length>0?String.Join(", ",pages):"General").AppendLine();
            foreach(var q in t.quotes){
                text.Append("> **").Append(q.page==q.end?"p. "+q.page:"pp. "+q.page+"–"+q.end).AppendLine("**");
                text.Append("> ").AppendLine(q.text.Replace("\n","\n> ")).AppendLine();
            }
            text.AppendLine("### Question").AppendLine().AppendLine(t.question).AppendLine();
            text.AppendLine("### Codex").AppendLine().AppendLine(t.answer==""?t.error:t.answer).AppendLine();
        }
        return text.ToString();
    }
    public void Dispose(){
        try{if(input!=null)input.Dispose();}catch{}
        try{if(!process.HasExited && !process.WaitForExit(700))process.Kill();}catch{}
        process.Dispose();
    }
 }
}

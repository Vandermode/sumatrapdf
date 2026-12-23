using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace MarginReader {
 // Offline checks. Never start a model or inspect a real Codex profile.
 internal static class ThreadTests {
    static void Check(bool condition,string label){
        if(!condition)throw new InvalidOperationException(label);
    }
    static void Reject(Action f,string label){
        try{f();}catch(Agent.UserError){return;}
        throw new InvalidOperationException(label);
    }
    static void Main(string[] args){
        if(args.Length!=1 || !Path.GetFileName(args[0]).StartsWith("private-"))throw new InvalidOperationException();
        Program.Data=Path.GetFullPath(args[0]);
        Directory.CreateDirectory(Program.Data);
        string file=Path.Combine(Program.Data,"read.pdf"),other=Path.Combine(Program.Data,"relocated.pdf");
        File.WriteAllText(file,"%PDF-1.7\nSynthetic fixture\n%%EOF");
        var doc=new Paper(file);
        string id=Guid.NewGuid().ToString("D"),another=Guid.NewGuid().ToString("D");
        Check(Paper.ThreadId("  codex://threads/"+id+"/ ")==id,"deep link");
        Check(Paper.ThreadId(id)==id,"plain UUID");
        foreach(string val in new[]{"",Guid.Empty.ToString(),"https://example.org/"+id,"codex://threads/new","codex://threads/"+id+"?x",id+" --last"})
            Reject(()=>Paper.ThreadId(val),"invalid thread link");
        var q=new Panel.Query{op="bind",thread=""};Links links;
        Check(Panel.LoadHistory(doc,q,null,CancellationToken.None,out links).turns.Count==0,"empty document");
        Check(!File.Exists(doc.Index),"opening an unlinked PDF must not create a chat");
        using(doc.Lock()){
            Reject(()=>{using(doc.Lock()){}},"simultaneous writers");
            var first=links.Select(id);first.pathKey=doc.pathKey;first.pages=new[]{2,3,4};
            doc.Save(links);
        }
        File.Copy(file,other);
        var moved=new Paper(other);
        Check(moved.Read().active==id && moved.pathKey!=doc.pathKey,"same content in a different directory or name");
        Check(moved.Read().Find(id).pages.SequenceEqual(new[]{2,3,4}),"saved marks");
        Check(!File.ReadAllText(doc.Index).Contains("read.pdf"),"no plaintext path");
        File.AppendAllText(file,"updated");
        Reject(()=>doc.Verify(),"in-place change during a request");
        Check(new Paper(file).Read().active=="","different contents at the same path");
        Check(!new Paper(file).Index.Equals(doc.Index),"different identity");
        using(moved.Lock()){
            links=moved.Read();links.Select(another);moved.Save(links);
            Reject(()=>moved.Read().Check(id),"another window switched chats");
        }
        q.op="reset";q.thread=another;
        Panel.LoadHistory(moved,q,null,CancellationToken.None,out links);
        Check(moved.Read().active=="" && moved.Read().threads.Count==2,"new chat preserves both previous chats");
        string question="How does the linewidth change?\n\n量纲是什么？";
        string raw="@C:\\Books\\光学.pdf\r\n\r\n> **pp. 2–4**\n> first\n> \n> last\n\n> **p. 7**\n> second\n\n"+question;
        var t=ReadingTurn.Parse(raw);
        Check(t.question==question && t.quotes.Count==2 && t.quotes[0].text=="first\n\nlast","round-trip quotes");
        Check(t.Pages().SequenceEqual(new[]{2,3,4,7}),"spanning page range");
        Check(ReadingTurn.Parse("Normal\n\n> **p. 7**\n> text\n\nquestion").quotes.Count==0,"literal text");
        var result=new {id="turn",status="completed",items=new object[]{
            new{type="userMessage",content=new[]{new{type="text",text=raw}}},
            new{type="agentMessage",phase="commentary",text="working"},
            new{type="commandExecution",text="private tool result"},
            new{type="agentMessage",phase="final_answer",text="A final answer"}}};
        var map=Program.Json().Deserialize<Dictionary<string,object>>(Program.Json().Serialize(result));
        var parsed=ReadingTurn.From(map);
        Check(parsed.answer=="A final answer" && parsed.question==question,"only visible answer and question");
        string md=CodexHistory.Markdown(other,id,new[]{parsed,ReadingTurn.Parse("Other question")});
        Check(md.Contains("## pp. 2–4, p. 7") && md.Contains("## General") && md.Contains("codex://threads/"+id),"complete note export");
        Check(!md.Contains(Program.Data) && !md.Contains("C:\\Books") && !md.Contains("private tool"),"no internal data in export");
        string term=PageRail.SearchTerm("The quoted passage\")] [Open(\"malicious\")]");
        Check(term=="The quoted passage" && !term.Contains("\""),"DDE literal");
        Check(PageRail.SearchTerm("line one\nline two")=="line one","first line location");
        File.WriteAllText(moved.Index,"{bad");
        Reject(()=>moved.Read(),"corrupt index");
        Check(File.ReadAllText(moved.Index)=="{bad","never overwrite a corrupt file");
        Console.WriteLine("PASS  PDF identity, locks, thread switching, citation recovery, safe navigation and Markdown");
    }
 }
}

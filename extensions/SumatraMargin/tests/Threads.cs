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
    static void AnnotationSaves(){
        string root=Program.Data,live=Path.Combine(root,"paper saved 在线.pdf");
        File.Copy(Path.Combine(root,"original.pdf"),live);
        var doc=new Paper(live);
        Check(doc.key.StartsWith(PageIdentity.Prefix),"use the page identity");
        string id=Guid.NewGuid().ToString("D");
        var links=new Links();links.Select(Guid.NewGuid().ToString("D"));links.Select(id).pages=new[]{1,2};
        string prior=Path.Combine(Path.GetDirectoryName(doc.Index),PageIdentity.Exact(live)+".json");
        Directory.CreateDirectory(Path.GetDirectoryName(prior));
        File.WriteAllText(prior,Program.Json().Serialize(links));
        // The first open after upgrading may already include multiple edits.
        // Use an isolated link directory so we also exercise exact migration below.
        Program.Data=Path.Combine(root,"after-save");
        try{
            var changed=new Paper(Path.Combine(root,"replacement.pdf"));
            string dir=Path.GetDirectoryName(changed.Index);
            Directory.CreateDirectory(dir);
            File.Copy(prior,Path.Combine(dir,Path.GetFileName(prior)));
            Check(new Paper(changed.file).Read().active=="","reject a matching prefix with edited page contents");
            var annotated=new Paper(Path.Combine(root,"comment.pdf"));
            Check(annotated.key==doc.key && annotated.Read().active==id && annotated.Read().threads.Count==2,
                  "recover the original link after two incremental annotation saves");
        }finally{Program.Data=root;}
        doc=new Paper(live);
        Check(doc.Read().active==id && doc.Read().threads.Count==2,"adopt an original byte-hash link");
        foreach(string change in new[]{"highlight","comment","markup","rewrite"}){
            string reference=doc.ReferenceKey;
            File.Copy(Path.Combine(root,change+".pdf"),live,true);
            doc.Verify();
            Check(doc.Unchanged() && doc.ReferenceKey!=reference,"refresh file reference after "+change);
            var reopened=new Paper(live);
            Check(reopened.key==doc.key && reopened.Read().active==id && reopened.Read().threads.Count==2,"preserve old chats on "+change);
            Check(reopened.Read().Find(id).pages.SequenceEqual(new[]{1,2}),"retain notes after "+change);
            using(doc.Lock())Reject(()=>{using(reopened.Lock()){}},"same lock across saves");
        }
        var copy=Path.Combine(root,"moved.pdf");
        File.Copy(live,copy);
        Check(new Paper(copy).Read().active==id,"relocated annotated PDF");
        foreach(string update in new[]{"replacement","shorter"}){
            File.Copy(Path.Combine(root,update+".pdf"),live,true);
            Reject(()=>doc.Verify(),"reject changed pages on "+update);
            Check(new Paper(live).Read().active=="","isolate changed document on "+update);
        }
        Check(new Paper(copy).Read().active==id,"preserve the original book");
        Console.WriteLine("PASS  Old links, highlight, sticky note, underline, ink, free text, rewrite, hot save, rename and page edits");
    }
    static void Main(string[] args){
        if(args.Length!=2 || !Path.GetFileName(args[0]).StartsWith("private-"))throw new InvalidOperationException();
        Program.Data=Path.GetFullPath(args[0]);
        Program.Home=Path.GetFullPath(args[1]);
        if(File.Exists(Path.Combine(Program.Data,"original.pdf")))AnnotationSaves();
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

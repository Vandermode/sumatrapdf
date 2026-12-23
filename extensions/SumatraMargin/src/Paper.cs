using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MarginReader {
 // Only associations live here. Questions, answers and quoted passages stay in Codex.
 internal sealed class ThreadRef {
    public string id {get;set;}
    public string pathKey {get;set;}
    public string touched {get;set;}
    public int[] pages {get;set;}
 }
 internal sealed class Links {
    public int version {get;set;}
    public string active {get;set;}
    public List<ThreadRef> threads {get;set;}
    public Links(){version=1;active="";threads=new List<ThreadRef>();}
    public ThreadRef Find(string id){return threads.FirstOrDefault(t=>t.id==id);}
    public ThreadRef Select(string id){
        active=id;
        if(id=="")return null;
        var item=Find(id)??new ThreadRef{id=id,pathKey="",pages=new int[0]};
        threads.Remove(item);
        item.touched=DateTime.UtcNow.ToString("o");
        threads.Insert(0,item);
        return item;
    }
    public void Check(string expected){
        if(active!=expected)throw new Agent.UserError("This PDF switched chats in another window. Refresh before continuing.");
    }
 }
 internal sealed class Paper {
    public readonly string file,key,pathKey;
    sealed class Revision {
        public readonly long size,modified;
        public Revision(string file){
            var f=new FileInfo(file);
            if(!f.Exists)throw new Agent.UserError("The PDF is unavailable. Reopen it to continue.");
            size=f.Length;modified=f.LastWriteTimeUtc.Ticks;
        }
        public bool Matches(string file){
            var f=new FileInfo(file);
            return f.Exists && f.Length==size && f.LastWriteTimeUtc.Ticks==modified;
        }
    }
    volatile Revision revision;
    // Refer to the saved file again on the first follow-up after an edit or move.
    public string ReferenceKey {
        get{var v=revision;return Source.Digest(pathKey+"/"+v.size+"/"+v.modified);}
    }
    readonly string directory;
    internal string Index {get{return Path.Combine(directory,key+".json");}}
    public static string ThreadId(string input){
        string text=(input??"").Trim();
        const string prefix="codex://threads/";
        if(text.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))text=text.Substring(prefix.Length).TrimEnd('/');
        Guid id;
        if(!Guid.TryParseExact(text,"D",out id) || id==Guid.Empty)throw new Agent.UserError("Paste a local Codex thread ID or codex://threads/ link.");
        return id.ToString("D");
    }
    public Paper(string path){
        var f=new FileInfo(path);
        if(!f.Exists || !f.Extension.Equals(".pdf",StringComparison.OrdinalIgnoreCase))throw new Agent.UserError("Reopen the PDF to connect it.");
        file=f.FullName;
        pathKey=Source.Digest(file);
        directory=Path.Combine(Program.Data,"Papers",Source.Digest(Agent.ModelHome));
        Revision stamp;
        key=Identify(out stamp);
        revision=stamp;
        AdoptLegacyLink();
    }
    string Identify(out Revision stamp){
        // Some editors replace the file atomically. Never index a half-written revision.
        for(int attempt=0;attempt<3;attempt++){
            stamp=new Revision(file);
            string identity=PageIdentity.Pages(file)??PageIdentity.Exact(file);
            if(stamp.Matches(file))return identity;
        }
        throw new Agent.UserError("The PDF is still being saved. Try again in a moment.");
    }
    void AdoptLegacyLink(){
        // Earlier versions keyed links by all the file bytes. Migrate only a verified
        // exact match, preserving every linked thread and leaving the old file intact.
        if(!key.StartsWith(PageIdentity.Prefix,StringComparison.Ordinal) || File.Exists(Index) || !Directory.Exists(directory))return;
        if(!Directory.EnumerateFiles(directory,"*.json").Any(p=>Path.GetFileNameWithoutExtension(p).Length==64))return;
        string legacy=PageIdentity.LegacyIndex(file,directory,key);
        if(legacy==null || !Unchanged())return;
        using(Lock()){
            if(!File.Exists(Index))Save(ReadFile(legacy));
        }
    }
    public bool Unchanged(){return revision.Matches(file);}
    public void Verify(){
        if(Unchanged())return;
        // A Ctrl+S in the already-open reader must be as safe as a cold reopen.
        Revision saved;
        if(Identify(out saved)!=key)throw new Agent.UserError("The PDF pages changed. Refresh to open this version's chat.");
        revision=saved;
    }
    // The OS releases the per-content lock even if the panel exits during a request.
    public FileStream Lock(){
        Directory.CreateDirectory(directory);
        try{return new FileStream(Index+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None,1,FileOptions.DeleteOnClose);}
        catch(IOException){throw new Agent.UserError("Another window is updating this PDF. Wait for it to finish and refresh.");}
    }
    static void Validate(Links links){
        if(links==null || links.version!=1 || links.threads==null || links.active==null ||
           links.threads.Any(t=>t==null || t.id!=ThreadId(t.id) || t.pages==null || t.pages.Any(p=>p<1 || p>10000000)) ||
           (links.active!="" && links.Find(links.active)==null))throw new InvalidDataException();
    }
    public Links Read(){return ReadFile(Index);}
    static Links ReadFile(string path){
        try{
            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using(var text=new StreamReader(f,Encoding.UTF8)){
                var links=Program.Json().Deserialize<Links>(text.ReadToEnd());
                Validate(links);return links;
            }
        }catch(FileNotFoundException){return new Links();}
        catch(DirectoryNotFoundException){return new Links();}
        catch(Exception){throw new Agent.UserError("The local PDF link could not be read. The saved file has been left intact.");}
    }
    // Callers hold Lock() throughout the read/check/write transaction.
    public void Save(Links links){
        Validate(links);
        string tmp=Path.Combine(directory,Guid.NewGuid().ToString("N")+".tmp");
        try{
            byte[] bytes=Encoding.UTF8.GetBytes(Program.Json().Serialize(links));
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                f.Write(bytes,0,bytes.Length);f.Flush(true);
            }
            if(File.Exists(Index))File.Replace(tmp,Index,null);
            else File.Move(tmp,Index);
        }catch(Exception){throw new Agent.UserError("Could not save this PDF link. Check the available space and try again.");}
        finally{try{File.Delete(tmp);}catch{}}
    }
 }
}

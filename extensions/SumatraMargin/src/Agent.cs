using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
namespace MarginReader {
 internal static class Agent {
    internal class UserError:Exception { public UserError(string msg):base(msg){} }
    static string User=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    internal static readonly string ModelHome=Environment.GetEnvironmentVariable("CODEX_HOME")??Path.Combine(User,".codex");
    public static string Preferred(){
        try{
            foreach(string line in File.ReadLines(Path.Combine(ModelHome,"config.toml"))){
                if(line.TrimStart().StartsWith("["))break;
                var m=Regex.Match(line,"^\\s*model\\s*=\\s*\"([a-zA-Z0-9._-]+)\"");
                if(m.Success)return m.Groups[1].Value;
            }
        }catch{}
        return "";
    }
    public static Dictionary<string,string> Models(){
        var result=new Dictionary<string,string>();
        try{
            var cache=Program.Json().Deserialize<Dictionary<string,object>>(File.ReadAllText(Path.Combine(ModelHome,"models_cache.json"),Encoding.UTF8));
            foreach(var row in (IEnumerable)cache["models"]){
                var entry=row as Dictionary<string,object>;
                if(entry==null || !entry.ContainsKey("visibility") || (string)entry["visibility"]!="list")continue;
                string id=(string)entry["slug"];
                if(!Regex.IsMatch(id,@"^[A-Za-z0-9][A-Za-z0-9._-]{0,70}$"))continue;
                result[id]=entry.ContainsKey("display_name")?(string)entry["display_name"]:id;
            }
        }catch{}
        if(result.Count==0){string id=Preferred();if(id!="")result.Add(id,id);}
        return result;
    }
    internal static string Codex(){
        foreach(var path in new[]{Path.Combine(User,@".codex\bin\codex.exe"),Environment.GetEnvironmentVariable("CODEX_CLI_PATH",EnvironmentVariableTarget.User),Path.Combine(User,@".local\bin\codex.exe")}){
            if(!string.IsNullOrWhiteSpace(path) && Path.IsPathRooted(path) && Path.GetFileName(path).Equals("codex.exe",StringComparison.OrdinalIgnoreCase) && File.Exists(path))return path;
        }
        throw new UserError("Codex CLI was not found. Check CODEX_CLI_PATH.");
    }
    internal static string Value(Dictionary<string,object> data,string property){
        object value;
        if(data!=null && data.TryGetValue(property,out value))return value as string??"";
        return "";
    }
    internal static Dictionary<string,object> Child(Dictionary<string,object> data,string prop){
        object value;
        if(data!=null && data.TryGetValue(prop,out value))return value as Dictionary<string,object>;
        return null;
    }
    internal sealed class Reply {
        public string session;
        public string text;
    }
    // Codex owns document reading, conversation history and compaction.
    // Only a PDF mention and the user's new message are supplied to a turn.
    public static Reply Answer(string pdf,string prompt,string model,string effort,string session,bool mention,CancellationToken ct,Action<string> progress,Action<string> started){
        ct.ThrowIfCancellationRequested();
        if(!File.Exists(pdf) || !pdf.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase))throw new UserError("Reopen the PDF to reconnect it.");
        if(effort!="low" && effort!="medium" && effort!="high" && effort!="xhigh")effort="medium";
        string args="exec --json --color never --skip-git-repo-check --sandbox read-only -c model_reasoning_effort=\\\""+effort+"\\\"";
        if(!String.IsNullOrWhiteSpace(model)){
            if(!Models().ContainsKey(model))throw new UserError("Choose an available Codex model.");
            args+=" -m "+model;
        }
        Guid id;
        bool resume=Guid.TryParseExact(session,"D",out id);
        if(!resume && !String.IsNullOrEmpty(session))throw new UserError("Reconnect the Codex thread before sending.");
        if(resume)args+=" resume "+id.ToString("D");
        args+=" -";
        string dir=Path.Combine(Program.Data,"Session");
        Directory.CreateDirectory(dir);
        var si=new ProcessStartInfo(Codex(),args){ UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=dir,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=new UTF8Encoding(false),StandardErrorEncoding=new UTF8Encoding(false)};
        si.EnvironmentVariables.Remove("CODEX_THREAD_ID");
        si.EnvironmentVariables.Remove("CODEX_INTERNAL_ORIGINATOR_OVERRIDE");
        using(var p=new Process{StartInfo=si}){
            if(!p.Start())throw new UserError("Codex could not start.");
            Task output=null;
            try{
                var log=p.StandardError.ReadToEndAsync();
                string error="",answer="",thread=resume?session:"";
                bool failed=false,linked=false;
                Exception linkError=null;
                output=Task.Run(delegate{
                    string line;
                    var codec=Program.Json();
                    while((line=p.StandardOutput.ReadLine())!=null){
                        if(!line.StartsWith("{"))continue;
                        Dictionary<string,object> evt;
                        try{evt=codec.Deserialize<Dictionary<string,object>>(line);}catch{continue;}
                        string type=Value(evt,"type");
                        if(type=="thread.started"){
                            Guid parsed;
                            if(!linked && Guid.TryParse(Value(evt,"thread_id"),out parsed)){
                                thread=parsed.ToString("D");
                                if(resume && thread!=session)linkError=new UserError("Codex returned a different thread. The previous link was kept.");
                                else try{started(thread);linked=true;}catch(Exception exc){linkError=exc;}
                            }
                        }
                        if(type=="turn.failed"){failed=true;error=Value(Child(evt,"error"),"message");}
                        if(type=="error")error=Value(evt,"message");
                        if(type!="item.completed")continue;
                        var item=Child(evt,"item");
                        if(Value(item,"type")!="agent_message")continue;
                        var last=Value(item,"text");
                        if(Value(item,"phase")=="commentary")progress(last);
                        else answer=last;
                    }
                });
                var writer=Task.Run(delegate{
                    try{
                        using(var stream=p.StandardInput.BaseStream){
                            var bytes=Encoding.UTF8.GetBytes((resume && !mention?"":"@"+pdf+"\n\n")+prompt);
                            stream.Write(bytes,0,bytes.Length);stream.Flush();
                        }
                    }catch(IOException){}catch(ObjectDisposedException){}
                });
                while(!p.WaitForExit(120))ct.ThrowIfCancellationRequested();
                ct.ThrowIfCancellationRequested();
                if(!Task.WaitAll(new Task[]{output,writer,log},8000))throw new UserError("Codex did not finish returning its response.");
                if(linkError!=null)throw linkError;
                if(!linked && !failed && p.ExitCode==0)throw new UserError("Codex returned no thread ID. Reconnect the chat before continuing.");
                if(failed || p.ExitCode!=0 || String.IsNullOrWhiteSpace(answer)){
                    if(error.Contains("no rollout found"))throw new UserError("Codex could not find this session. Start a new chat to continue.");
                    if(error.Contains("429") || error.ToLowerInvariant().Contains("usage limit"))throw new UserError("Codex usage limit reached. Try a different model or wait and retry.");
                    throw new UserError("Codex could not finish this request. Check your CLI login, model and network.");
                }
                return new Reply{session=thread,text=answer};
            }finally{
                try{if(!p.HasExited){p.Kill();p.WaitForExit(3000);}}catch{}
                // Do not release the PDF lock while the thread-started callback is saving its ID.
                if(output!=null && !output.IsCompleted){
                    try{p.StandardOutput.Close();}catch{}
                    try{output.Wait();}catch{}
                }
            }
        }
    }
 }
}

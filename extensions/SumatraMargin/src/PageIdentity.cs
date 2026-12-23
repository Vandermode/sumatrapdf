using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace MarginReader {
 internal static class PageIdentity {
    internal const string Prefix="P2";
    static string Hex(byte[] bytes){return BitConverter.ToString(bytes).Replace("-","");}

    internal static string Exact(string file, int prefixBytes=0){
        using(var sha=SHA256.Create())
        using(var bytes=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,131072,FileOptions.SequentialScan))
        {
            if(prefixBytes==0)return Hex(sha.ComputeHash(bytes));
            var buffer=new byte[65536];
            while(prefixBytes>0){
                int n=bytes.Read(buffer,0,Math.Min(buffer.Length,prefixBytes));
                if(n==0)throw new EndOfStreamException();
                sha.TransformBlock(buffer,0,n,null,0);prefixBytes-=n;
            }
            sha.TransformFinalBlock(buffer,0,0);
            return Hex(sha.Hash);
        }
    }

    // Only used if the profile still has byte-based links. Sumatra's incremental
    // saves append a MuPDF header to the exact old file. Treat that boundary as
    // a hint only: verify BOTH the old byte hash and the current page identity.
    internal static string LegacyIndex(string file,string directory,string key){
        string path=Path.Combine(directory,Exact(file)+".json");
        if(File.Exists(path))return path;
        int start;
        string tail;
        using(var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        using(var reader=new BinaryReader(input)){
            // Limit work on unrelated PDFs and memory for reopening a confirmed prefix.
            if(input.Length>32*1024*1024)return null;
            start=Math.Max(0,(int)input.Length-1024*1024);
            input.Position=start;
            tail=Encoding.ASCII.GetString(reader.ReadBytes((int)input.Length-start));
        }
        int end=tail.Length;
        for(int i=0;i<4 && end>0;i++){
            end=tail.LastIndexOf("\n% Written by MuPDF",end-1,StringComparison.Ordinal);
            if(end<0 || start+end<8)break;
            int length=start+end;
            path=Path.Combine(directory,Exact(file,length)+".json");
            if(File.Exists(path) && Pages(file,length)==key)return path;
        }
        return null;
    }

    // Consume the normalized pages in bounded memory. Never retain a second
    // copy of the PDF or pass its contents to the WebView or the model.
    static string Digest(Stream input){
        var block=new byte[65536];
        int n=0;
        while(n<5){
            int read=input.Read(block,n,5-n);
            if(read==0)return null;
            n+=read;
        }
        if(Encoding.ASCII.GetString(block,0,n)!="%PDF-")return null;
        using(var sha=SHA256.Create()){
            sha.TransformBlock(block,0,n,null,0);
            int read;
            while((read=input.Read(block,0,block.Length))>0)sha.TransformBlock(block,0,read,null,0);
            sha.TransformFinalBlock(block,0,0);
            return Prefix+Hex(sha.Hash);
        }
    }

    internal static string Pages(string path,int prefixBytes=0){
        string tool=Path.Combine(Path.GetDirectoryName(Native.ReaderExe),"sumatrapdf-tool.exe");
        string script=Path.Combine(Program.Home,@"ui\paper-identity.js");
        if(!File.Exists(tool) || !File.Exists(script) || path.IndexOf('"')>=0)return null;
        string prefix=prefixBytes==0?"":" "+prefixBytes;
        var si=new ProcessStartInfo(tool,"run \""+script+"\" \""+path+"\""+prefix){
            CreateNoWindow=true,UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(tool),
            RedirectStandardOutput=true,RedirectStandardError=true
        };
        try{
            using(var p=Process.Start(si)){
                try{
                    p.BeginErrorReadLine();
                    var hash=Task.Run(()=>Digest(p.StandardOutput.BaseStream));
                    if(!p.WaitForExit(30000) || p.ExitCode!=0 || !hash.Wait(2000))return null;
                    return hash.Result;
                }finally{try{if(!p.HasExited){p.Kill();p.WaitForExit(2000);}}catch{}}
            }
        }catch(IOException){return null;}
        catch(System.ComponentModel.Win32Exception){return null;}
        catch(AggregateException){return null;}
    }
 }
}

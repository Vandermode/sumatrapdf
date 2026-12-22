using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace MarginReader {
 // The script and style are read locally. No figure data is sent to the
 // browser, a clipboard, the chat layer, a server or a temporary image file.
 internal sealed class FigureStyle {
    public bool enabled {get;set;}
    public string display {get;set;}
    public int width {get;set;}
    public int height {get;set;}
    public int delay {get;set;}
    public int gap {get;set;}
    public static string FileName {get{return Path.Combine(Program.Home,@"ui\figures.json");}}
    public static FigureStyle Read(){
        var s=Program.Json().Deserialize<FigureStyle>(File.ReadAllText(FileName));
        if(s==null || (s.display!="label" && s.display!="caption" && s.display!="image") ||
            s.width<160 || s.width>1000 || s.height<120 || s.height>850 ||
            s.delay<120 || s.delay>2000 || s.gap<6 || s.gap>50)throw new FormatException();
        return s;
    }
 }
 internal sealed class FigurePoint {
    public string file;
    public int page;
    public double x,y;
    public long stamp;
    public static FigurePoint FromReply(string data,string title){
        var m=Regex.Match(data,@"^page: (\d+)\r?\nx: ([\d.]+)\r?\ny: ([\d.]+)\r?\nypdf: [\d.-]+\r?\npath: ([^\r\n]+)\r?\npage: \d+\r?\npageCount: (\d+)");
        if(!m.Success)return null;
        var q=new FigurePoint();
        int count;
        if(!int.TryParse(m.Groups[1].Value,out q.page) || !int.TryParse(m.Groups[5].Value,out count) || q.page<1 || q.page>count ||
            !double.TryParse(m.Groups[2].Value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out q.x) ||
            !double.TryParse(m.Groups[3].Value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out q.y) ||
            !(q.x>=0 && q.x<100000 && q.y>=0 && q.y<100000))return null;
        string path=m.Groups[4].Value;
        if(!Regex.IsMatch(path,@"^[A-Za-z]:\\[^""\r\n:]+\.pdf$",RegexOptions.IgnoreCase) || path.IndexOf('\0')>=0)return null;
        string name=Path.GetFileName(path);
        if(!title.StartsWith(name+" - ",StringComparison.OrdinalIgnoreCase) &&
            !title.StartsWith(path+" - ",StringComparison.OrdinalIgnoreCase) &&
            !title.EndsWith(" - "+name,StringComparison.OrdinalIgnoreCase))return null;
        q.file=path;
        return q;
    }
    public bool SamePoint(FigurePoint p){
        return p!=null && file==p.file && page==p.page && Math.Abs(x-p.x)<0.25 && Math.Abs(y-p.y)<0.25;
    }
    public bool LocalFile(){
        if(new DriveInfo(Path.GetPathRoot(file)).DriveType!=DriveType.Fixed)return false;
        var info=new FileInfo(file);
        if(!info.Exists || info.Length==0 || (info.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)return false;
        stamp=info.LastWriteTimeUtc.Ticks;
        return true;
    }
 }
 internal sealed class FigureMeta {
    public string number {get;set;}
    public int to {get;set;}
    public double[] source {get;set;}
    public bool Matches(FigurePoint p){
        return p!=null && source!=null && source.Length==4 && p.x>=source[0] && p.y>=source[1] &&
            p.x<=source[2] && p.y<=source[3] && source[2]-source[0]<=260 && source[3]-source[1]<=70;
    }
 }
 internal sealed class FigureImage : IDisposable {
    public FigureMeta info;
    public FigurePoint origin;
    public Bitmap picture;
    public static string Script {get{return Path.Combine(Program.Home,@"ui\figure-preview.js");}}
    public bool Matches(FigurePoint q){
        return q!=null && origin.file==q.file && origin.page==q.page && info.Matches(q);
    }
    static async Task<byte[]> Bytes(Stream stream,int limit){
        using(var b=new MemoryStream()){
            var chunk=new byte[32768];
            int n;
            while((n=await stream.ReadAsync(chunk,0,chunk.Length).ConfigureAwait(false))!=0){
                if(b.Length+n>limit)throw new InvalidDataException();
                b.Write(chunk,0,n);
            }
            return b.ToArray();
        }
    }
    public static FigureImage Render(FigurePoint q,FigureStyle style,float dpi){
        if(!q.LocalFile())return null;
        var tool=Path.Combine(Path.GetDirectoryName(Native.ReaderExe),"sumatrapdf-tool.exe");
        int w=Math.Min(2048,(int)Math.Ceiling(style.width*dpi*2));
        int h=Math.Min(1800,(int)Math.Ceiling(style.height*dpi*2));
        string args=string.Format(CultureInfo.InvariantCulture,"run \"{0}\" \"{1}\" {2} {3:F2} {4:F2} {5} {6} {7}",
            Script,q.file,q.page,q.x,q.y,w,h,style.display);
        var start=new ProcessStartInfo(tool,args){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
            WorkingDirectory=Path.GetDirectoryName(tool)
        };
        byte[] output;
        using(var process=Process.Start(start)){
            try{
                var read=Bytes(process.StandardOutput.BaseStream,16*1024*1024);
                var errors=Bytes(process.StandardError.BaseStream,128*1024);
                if(!process.WaitForExit(3400) || process.ExitCode!=0 || !Task.WaitAll(new Task[]{read,errors},900))return null;
                output=read.Result;
            }finally{if(!process.HasExited)process.Kill();}
        }
        int offset=Array.IndexOf(output,(byte)137);
        if(offset<2 || offset>1024 || offset+26>output.Length || output[offset+1]!=80 ||
           output[offset+2]!=78 || output[offset+3]!=71)return null;
        int pw=output[offset+18]*256+output[offset+19],ph=output[offset+22]*256+output[offset+23];
        if(output[offset+16]!=0 || output[offset+17]!=0 || output[offset+20]!=0 || output[offset+21]!=0 ||
            pw<1 || ph<1 || pw>w+1 || ph>h+1)return null;
        var info=Program.Json().Deserialize<FigureMeta>(Encoding.UTF8.GetString(output,0,offset));
        if(info==null || !info.Matches(q) || info.to<1 || string.IsNullOrEmpty(info.number) ||
            !Regex.IsMatch(info.number,@"^[a-zA-Z]?\d{1,5}([.-]\d{1,4}){0,4}$"))return null;
        if(q.stamp!=File.GetLastWriteTimeUtc(q.file).Ticks)return null;
        using(var data=new MemoryStream(output,offset,output.Length-offset,false))
        using(var image=Image.FromStream(data,true,true)){
            return new FigureImage{origin=q,info=info,picture=new Bitmap(image)};
        }
    }
    public void Dispose(){if(picture!=null){picture.Dispose();picture=null;}}
 }
}

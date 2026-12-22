using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Drawing;
using System.Security.Principal;
using System.Security.AccessControl;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace MarginReader {
 internal class Source {
    public string file {get;set;}
    public int page {get;set;}
    public bool pagesOnly {get;set;}
    public int first {get;set;}
    public int last {get;set;}
    public string quote {get;set;}
    public string title {get;set;}
    public string key {get;set;}
    public static string Digest(string s){
        using(var sha=System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s.ToUpperInvariant()))).Replace("-","").Substring(0,24);
    }
 }
 internal class Native {
    public delegate bool Visit(IntPtr hwnd,IntPtr arg);
    [StructLayout(LayoutKind.Sequential)] public struct Rect {
        public int x,y,r,b;
        public Rectangle Box {get{return Rectangle.FromLTRB(x,y,r,b);}}
    }
    [DllImport("user32.dll")]public static extern bool EnumWindows(Visit fn,IntPtr p);
    [DllImport("user32.dll")]public static extern bool EnumChildWindows(IntPtr h,Visit fn,IntPtr p);
    [DllImport("user32.dll")]public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]public static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr h,out Rect r);
    [DllImport("user32.dll")]public static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")]public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")]public static extern bool AllowSetForegroundWindow(int id);
    [DllImport("user32.dll")]public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
    [DllImport("user32.dll")]public static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]public static extern int GetWindowLong(IntPtr h,int idx);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]public static extern int GetWindowText(IntPtr h,StringBuilder b,int n);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]public static extern int GetClassName(IntPtr h,StringBuilder b,int n);
    [DllImport("user32.dll")]public static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")]public static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
    [DllImport("kernel32.dll")]public static extern bool GetNamedPipeClientProcessId(IntPtr h,out int pid);
    [DllImport("kernel32.dll")]public static extern bool GetNamedPipeServerProcessId(IntPtr h,out int pid);
    public static int Pid(IntPtr h){int p;GetWindowThreadProcessId(h,out p);return p;}
    public static string Class(IntPtr h){var s=new StringBuilder(256); GetClassName(h,s,256);return s.ToString();}
    public static string Title(IntPtr h){var s=new StringBuilder(2048); GetWindowText(h,s,s.Capacity);return s.ToString().TrimStart('*',' ');}
    public static Rectangle Area(IntPtr h){Rect r;return GetWindowRect(h,out r)?r.Box:Rectangle.Empty;}
    public static string Exe(int pid){try{using(var p=Process.GetProcessById(pid))return p.MainModule.FileName;}catch{return "";}}
    public static bool SameHost(int id){return id>0 && String.Equals(Exe(id),Application.ExecutablePath,StringComparison.OrdinalIgnoreCase);}
    public static readonly string ReaderExe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"SumatraPDF\SumatraPDF.exe");
    public static IntPtr Locate(string file, int pid){
        IntPtr foreground=GetForegroundWindow(), match=IntPtr.Zero;
        string baseName=Path.GetFileName(file);
        EnumWindows(delegate(IntPtr w, IntPtr _){
            if(!IsWindowVisible(w) || IsIconic(w) || Class(w)!="SUMATRA_PDF_FRAME")return true;
            int owner=Pid(w);
            if((pid!=0 && owner!=pid)||!String.Equals(Exe(owner),ReaderExe,StringComparison.OrdinalIgnoreCase))return true;
            string title=Title(w);
            if(!title.StartsWith(baseName+" - ",StringComparison.OrdinalIgnoreCase) &&
               !title.StartsWith(file+" - ",StringComparison.OrdinalIgnoreCase) &&
               !title.EndsWith(" - "+baseName,StringComparison.OrdinalIgnoreCase))return true;
            match=w;
            if(w==foreground)return false;
            return true;
        },IntPtr.Zero);
        return match;
    }
    // The stock chat includes one multi-line edit and three dropdowns in a Static.
    // Read only geometry and classes, never text or user data from the controls.
    public static IntPtr FindPanel(IntPtr frame){
        IntPtr panel=IntPtr.Zero;
        EnumChildWindows(frame,delegate(IntPtr w,IntPtr _){
            if(!IsWindowVisible(w) || !String.Equals(Class(w),"Edit",StringComparison.OrdinalIgnoreCase) || (GetWindowLong(w,-16)&4)==0)return true;
            var parent=GetParent(w);
            if(GetParent(parent)!=frame || !String.Equals(Class(parent),"Static",StringComparison.OrdinalIgnoreCase))return true;
            int combos=0;
            EnumChildWindows(parent,delegate(IntPtr child, IntPtr other){
                if(String.Equals(Class(child),"ComboBox",StringComparison.OrdinalIgnoreCase))combos++;
                return true;
            },IntPtr.Zero);
            if(combos<3)return true;
            panel=parent;return false;
        },IntPtr.Zero);
        return panel;
    }
 }
 internal class Program {
    public static string Home=AppDomain.CurrentDomain.BaseDirectory;
    public static readonly string LocalData=Environment.GetEnvironmentVariable("LOCALAPPDATA")??Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static string Data=Path.Combine(LocalData,"SumatraMargin","Current");
    public static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=4000000,RecursionLimit=60};}
    static Source Decode(string[] a,out IntPtr w){
        w=IntPtr.Zero;
        bool selected=a.Length==4 && a[0]=="--quote";
        if(!selected && !(a.Length==3 && (a[0]=="--open" || a[0]=="--pages")))return null;
        int page,pid=0;
        string file=a[a.Length-2];
        if(!int.TryParse(a[a.Length-1],out page) || page<1 || !Path.IsPathRooted(file) || !file.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase))return null;
        string tmp=null;
        if(selected){
            tmp=Path.GetFullPath(a[1]);
            var m=Regex.Match(Path.GetFileName(tmp),@"^SumatraPDF-selection-(\d+)\.txt$",RegexOptions.IgnoreCase);
            if(!m.Success || !int.TryParse(m.Groups[1].Value,out pid) || pid<1)return null;
            if(!String.Equals(Path.GetDirectoryName(tmp).TrimEnd('\\'),Path.GetTempPath().TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))return null;
        }
        w=Native.Locate(file,pid);
        if(w==IntPtr.Zero)return null;
        string quote="";
        if(tmp!=null){
            var info=new FileInfo(tmp);
            if(!info.Exists || info.Length>16000000 || (info.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            using(var f=new FileStream(tmp,FileMode.Open,FileAccess.Read,FileShare.Read,4096,FileOptions.DeleteOnClose))
            using(var r=new StreamReader(f,Encoding.UTF8,true)) quote=r.ReadToEnd().Trim();
        }
        var source=new Source{pagesOnly=a[0]=="--pages",file=file,page=page,quote=quote,title=Native.Title(w),key=Source.Digest(file)};
        ReaderLink.ReadRange(w,source);
        return source;
    }
    static bool Forward(string name,Source src){
        using(var pipe=new NamedPipeClientStream(".",name,PipeDirection.InOut,PipeOptions.None,TokenImpersonationLevel.Identification)){
            pipe.Connect(6000); int other;
            if(!Native.GetNamedPipeServerProcessId(pipe.SafePipeHandle.DangerousGetHandle(),out other) || !Native.SameHost(other))return false;
            Native.AllowSetForegroundWindow(other);
            byte[] b=Encoding.UTF8.GetBytes(Json().Serialize(src));
            var writer=new BinaryWriter(pipe);writer.Write(b.Length);writer.Write(b);writer.Flush();
            return pipe.ReadByte()==1;
        }
    }
    static void Listen(string name,Panel window){
        var security=new PipeSecurity();
        security.SetAccessRuleProtection(true,false);
        security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,PipeAccessRights.FullControl,AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid,null),PipeAccessRights.FullControl,AccessControlType.Deny));
        while(!window.IsDisposed){
            try{
                using(var p=new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.None,65536,65536,security)){
                    p.WaitForConnection();
                    int id;
                    if(!Native.GetNamedPipeClientProcessId(p.SafePipeHandle.DangerousGetHandle(),out id)||!Native.SameHost(id))continue;
                    var reader=new BinaryReader(p);int n=reader.ReadInt32();
                    if(n<1 || n>4000000)continue;
                    var src=Json().Deserialize<Source>(Encoding.UTF8.GetString(reader.ReadBytes(n)));
                    if(src==null || src.key!=Source.Digest(src.file))continue;
                    window.BeginInvoke(new Action(delegate{window.Present(src);}));
                    p.WriteByte(1);p.Flush();
                }
            }catch{Thread.Sleep(40);}
        }
    }
    [STAThread]static void Main(string[] args){
        try{
            Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException+=delegate(object sender,ThreadExceptionEventArgs e){Failure(e.Exception);Application.ExitThread();};
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            if((args.Length==2 && args[0]=="--figures") || (args.Length==1 && args[0]=="--reader")){
                int readerPid;
                if(args[0]=="--reader")readerPid=FigureHover.OpenReader();
                else if(!int.TryParse(args[1],out readerPid))return;
                using(var figures=FigureHover.Attach(readerPid,true)){
                    if(figures!=null)Application.Run();
                }
                return;
            }
            IntPtr frame;Source start=Decode(args,out frame);
            if(start==null || !Native.IsWindow(frame) || Native.Title(frame)!=start.title)return;
            string name="SumatraMargin-Codex-"+Native.Pid(frame)+"-"+frame.ToInt64().ToString("X");
            bool first;
            using(var mutex=new Mutex(true,@"Local\"+name,out first)){
                if(!first){if(!Forward(name,start))throw new IOException("Could not reach the open Codex panel.");return;}
                Directory.CreateDirectory(Data);
                using(var figures=FigureHover.Attach(Native.Pid(frame),false))
                using(var panel=new Panel(frame)){
                    IntPtr unused=panel.Handle;
                    var listener=new Thread(new ThreadStart(delegate{Listen(name,panel);})){IsBackground=true};
                    listener.Start();
                    panel.Present(start);
                    Application.Run();
                }
            }
        }catch(Exception e){Failure(e);}
    }
    public static void Failure(Exception e){
        try{Directory.CreateDirectory(Data);File.WriteAllText(Path.Combine(Data,"startup-error.txt"),DateTime.Now.ToString("s")+" "+e.GetType().Name+" "+e.HResult+" "+e.StackTrace);}catch{}
    }
 }
}

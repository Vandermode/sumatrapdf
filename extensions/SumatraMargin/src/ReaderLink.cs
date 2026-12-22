using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace MarginReader {
 // The reader's read-only DDE requests are sent only to the initiating Sumatra frame.
 // There is no broadcast, input hook, clipboard listener, or change of the active tab.
 internal sealed class ReaderLink : NativeWindow, IDisposable {
    const int Initiate=0x3e0, Terminate=0x3e1, Ack=0x3e4, Data=0x3e5, Request=0x3e6;
    const int UnicodeText=13;
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern ushort GlobalAddAtom(string text);
    [DllImport("kernel32.dll")]static extern ushort GlobalDeleteAtom(ushort a);
    [DllImport("kernel32.dll")]static extern IntPtr GlobalSize(IntPtr h);
    [DllImport("kernel32.dll")]static extern IntPtr GlobalLock(IntPtr h);
    [DllImport("kernel32.dll")]static extern bool GlobalUnlock(IntPtr h);
    [DllImport("kernel32.dll")]static extern IntPtr GlobalFree(IntPtr h);
    [DllImport("user32.dll")]static extern bool FreeDDElParam(uint m,IntPtr lp);
    [DllImport("user32.dll")]static extern bool UnpackDDElParam(uint m,IntPtr lp,out IntPtr lo,out IntPtr hi);
    [DllImport("user32.dll")]static extern IntPtr SendMessageTimeout(IntPtr h,int msg,IntPtr wp,IntPtr lp,uint flags,uint timeout,out IntPtr answer);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool PeekMessage(out Msg msg,IntPtr hwnd,int a,int b,int remove);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr DispatchMessage(ref Msg m);
    [StructLayout(LayoutKind.Sequential)]struct Msg{public IntPtr hwnd;public int code;public IntPtr wp,lp;public uint time;public int x,y,extra;}
    readonly IntPtr frame;
    readonly int pid;
    ushort server,topic,request;
    bool connected;
    Action<string> receive;
    DateTime started;
    public bool Stale {get{return !connected || (request!=0 && (DateTime.UtcNow-started).TotalSeconds>3);}}
    public bool Free {get{return connected && request==0;}}
    static IntPtr Pair(int lo,int hi){return new IntPtr((long)(uint)((hi<<16)|lo));}
    public ReaderLink(IntPtr owner){
        frame=owner;pid=Native.Pid(owner);
        CreateHandle(new CreateParams{Caption="SumatraMargin DDE",Style=unchecked((int)0x80000000)});
        server=GlobalAddAtom("SUMATRA");topic=GlobalAddAtom("control");
        try{
            IntPtr answer;
            if(server!=0 && topic!=0)SendMessageTimeout(frame,Initiate,Handle,Pair(server,topic),0x22,180,out answer);
        }finally{
            if(server!=0)GlobalDeleteAtom(server);
            if(topic!=0)GlobalDeleteAtom(topic);
        }
    }
    public bool Ask(bool selection,Action<string> reply){
        return Query(selection?"[GetSelection()]":"[GetFileState()]",reply);
    }
    public bool AskHover(Action<string> reply){
        // Both values must come from the same active tab on the reader thread.
        return Query("[GetMousePos()][GetFileState()]",reply);
    }
    private bool Query(string item,Action<string> reply){
        if(!Free || Native.Pid(frame)!=pid)return false;
        request=GlobalAddAtom(item);
        if(request==0)return false;
        receive=reply;started=DateTime.UtcNow;
        if(Native.PostMessage(frame,Request,Handle,Pair(UnicodeText,request)))return true;
        Release();return false;
    }
    private void Release(){
        if(request!=0)GlobalDeleteAtom(request);
        request=0;receive=null;
    }
    protected override void WndProc(ref Message m){
        if(m.WParam!=frame || Native.Pid(frame)!=pid){base.WndProc(ref m);return;}
        if(m.Msg==Ack && !connected && (int)m.LParam.ToInt64()==(int)Pair(server,topic).ToInt64()){
            connected=true;GlobalDeleteAtom(server);GlobalDeleteAtom(topic);return;
        }
        if(m.Msg==Terminate){connected=false;Release();return;}
        if(m.Msg!=Data){base.WndProc(ref m);return;}
        IntPtr h,atom;string text=null;
        try{
            if(!UnpackDDElParam(Data,m.LParam,out h,out atom) || h==IntPtr.Zero)return;
            var size=GlobalSize(h).ToInt64();
            if(size<6)return;
            IntPtr ptr=GlobalLock(h);
            if(ptr==IntPtr.Zero)return;
            bool release=false;
            try {
                release=(Marshal.ReadInt16(ptr)&0x2000)!=0;
                if(size>16000000 || (ushort)atom.ToInt64()!=request || Marshal.ReadInt16(ptr,2)!=UnicodeText)return;
                text=Marshal.PtrToStringUni(IntPtr.Add(ptr,4),(int)((size-4)/2)).TrimEnd('\0');
            }finally{
                GlobalUnlock(h);if(release)GlobalFree(h);
            }
        }finally{FreeDDElParam(Data,m.LParam);}
        var callback=receive;Release();
        if(callback!=null && text!=null)callback(text);
    }
    public void Dispose(){
        if(Handle==IntPtr.Zero)return;
        if(connected && Native.Pid(frame)==pid)Native.PostMessage(frame,Terminate,Handle,IntPtr.Zero);
        connected=false;Release();DestroyHandle();
    }
    public static string PathOf(string msg){
        var m=Regex.Match(msg,@"^path: ([^\r\n]+)");
        return m.Success?m.Groups[1].Value:"";
    }
    // On initial invocation the window loop hasn't started yet. Only pump DDE
    // messages for this private handle, for at most 300 ms.
    public static void ReadRange(IntPtr frame,Source src){
        if(src.quote.Length==0 || src.quote.Length>150000)return;
        try{
            using(var link=new ReaderLink(frame)){
                if(!link.Ask(true,delegate(string msg){
                    if(!String.Equals(PathOf(msg),src.file,StringComparison.OrdinalIgnoreCase))return;
                    int split=msg.IndexOf("\ntext: ",StringComparison.Ordinal);
                    if(split<0 || msg.Substring(split+7).Trim().Replace("\r","")!=src.quote.Replace("\r",""))return;
                    var rows=Regex.Matches(msg.Substring(0,split),@"(?m)^rect: (\d+) ");
                    if(rows.Count==0)return;
                    int start,end;
                    if(int.TryParse(rows[0].Groups[1].Value,out start) && int.TryParse(rows[rows.Count-1].Groups[1].Value,out end) && start>0 && end>=start){
                        src.first=start;src.last=end;
                    }
                }))return;
                var timer=Stopwatch.StartNew();Msg message;
                while(link.request!=0 && timer.ElapsedMilliseconds<300){
                    if(PeekMessage(out message,link.Handle,Initiate,0x3e8,1))DispatchMessage(ref message);
                    else Thread.Sleep(4);
                }
            }
        }catch{} // Preserve Sumatra's %p when the selection is no longer available.
    }
 }
}

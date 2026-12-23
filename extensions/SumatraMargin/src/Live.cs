using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace MarginReader {
 internal partial class Panel {
    FileSystemWatcher uiWatcher,readerWatcher;
    readonly Timer debounce=new Timer{Interval=350};
    bool railDirty,cssDirty,uiDirty,paletteDirty,waitingSnapshot;
    string snapshot;
    string configFile=Path.Combine(Program.LocalData,@"SumatraPDF\SumatraPDF-settings.txt");
    string currentPalette="";
    // Serve a strict list of local assets, including offline math fonts. No HTTP
    // listener, network fallback, file:// origin or persistent response cache.
    void LocalResource(object sender,CoreWebView2WebResourceRequestedEventArgs e){
        var env=view.CoreWebView2.Environment;
        try{
            Uri uri=new Uri(e.Request.Uri);
            if(uri.Scheme=="https" && uri.IsDefaultPort && uri.Host==Host && e.Request.Method=="GET"){
                string asset=uri.AbsolutePath.Substring(1);
                string mime=null;
                if(asset=="index.html")mime="text/html; charset=utf-8";
                if(asset=="margin.css" || asset=="vendor/katex.min.css")mime="text/css; charset=utf-8";
                if(asset=="margin.js" || asset=="vendor/katex.min.js" || asset=="vendor/markdown-it.min.js")mime="text/javascript; charset=utf-8";
                if(System.Text.RegularExpressions.Regex.IsMatch(asset,@"^vendor/fonts/KaTeX_[A-Za-z0-9_-]+\.woff2$"))mime="font/woff2";
                if(mime!=null){
                    var bytes=File.ReadAllBytes(Path.Combine(Program.Home,"ui",asset));
                    e.Response=env.CreateWebResourceResponse(new MemoryStream(bytes,false),200,"OK",
                        "Content-Type: "+mime+"\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff");
                    return;
                }
            }
        }catch(Exception ex){Program.Failure(ex);}
        e.Response=env.CreateWebResourceResponse(null,404,"Not Found","Cache-Control: no-store");
    }
    void Watch(){
        debounce.Tick+=delegate{LiveChanges();};
        try{
            uiWatcher=new FileSystemWatcher(Path.Combine(Program.Home,"ui"));
            uiWatcher.NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size;
            uiWatcher.Changed+=FileChanged;uiWatcher.Created+=FileChanged;uiWatcher.Renamed+=FileChanged;
            uiWatcher.EnableRaisingEvents=true;
            readerWatcher=new FileSystemWatcher(Path.GetDirectoryName(configFile),Path.GetFileName(configFile));
            readerWatcher.NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size;
            readerWatcher.Changed+=FileChanged;readerWatcher.Created+=FileChanged;readerWatcher.Renamed+=FileChanged;
            readerWatcher.EnableRaisingEvents=true;
        }catch(Exception ex){Program.Failure(ex);}
        ReadPalette();
    }
    void FileChanged(object sender,FileSystemEventArgs e){
        if(stopping || !IsHandleCreated)return;
        string name=e.Name.ToLowerInvariant();
        if(name!="rail.json" && name!="margin.css" && name!="index.html" && name!="margin.js" && name!="sumatrapdf-settings.txt")return;
        try{
            BeginInvoke(new Action(delegate{
                if(stopping)return;
                if(name=="rail.json")railDirty=true;
                else if(name=="margin.css")cssDirty=true;
                else if(name=="sumatrapdf-settings.txt")paletteDirty=true;
                else uiDirty=true;
                debounce.Stop();debounce.Start();
            }));
        }catch(InvalidOperationException){}
    }
    void ReadPalette(){
        try{
            using(var f=new FileStream(configFile,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using(var input=new StreamReader(f,Encoding.UTF8,true)){
                for(int n=0;n<600;n++){
                    string line=input.ReadLine();
                    if(line==null || line.StartsWith("FileStates ["))break;
                    if(!line.StartsWith("Theme = ",StringComparison.OrdinalIgnoreCase))continue;
                    string value=line.Substring(8).Trim();
                    string palette=value=="Margin Dark"||value=="Dark"?"dark":value=="Margin Light"||value=="Light"?"light":"";
                    if(currentPalette!=palette){
                        currentPalette=palette;
                        if(ready)Post(new{type="palette",value=palette});
                    }
                    break;
                }
            }
        }catch(IOException){}
    }
    void LiveChanges(){
        debounce.Stop();
        if(stopping)return;
        if(railDirty){railDirty=false;if(rail!=null)rail.Reload();}
        if(paletteDirty){paletteDirty=false;ReadPalette();}
        if(!ready || !Visible || waitingSnapshot)return;
        if(uiDirty){
            if(jobs.Count>0 || reads.Count>0)return;
            uiDirty=cssDirty=false;waitingSnapshot=true;
            Post(new{type="saveState"});
        }else if(cssDirty){
            cssDirty=false;Post(new{type="restyle",v=DateTime.UtcNow.Ticks.ToString()});
        }
    }
    void ReloadView(string state,bool idle){
        if(!waitingSnapshot)return;
        waitingSnapshot=false;
        if(state==null || state.Length>1500000 || stopping)return;
        if(jobs.Count>0 || reads.Count>0){if(!idle)uiDirty=true;return;}
        if(idle && (activeDocs.Count>0 || Visible))return;
        snapshot=state;ready=false;
        if(idle){
            var old=view;view=null;
            Controls.Remove(old);old.Dispose();
            tracker.Interval=useRail?110:1200;return;
        }
        view.CoreWebView2.Reload();
    }
    void Unwatch(){
        debounce.Stop();debounce.Dispose();
        if(uiWatcher!=null)uiWatcher.Dispose();
        if(readerWatcher!=null)readerWatcher.Dispose();
    }
    protected override void OnVisibleChanged(EventArgs e){
        base.OnVisibleChanged(e);
        if(!Visible && pins!=null && !stopping)pins.Reset();
        if(Visible)lastRead=DateTime.MinValue;
        if(stopping || !ready || view==null || view.CoreWebView2==null)return;
        try {
            var browser=view.CoreWebView2;
            if(Visible){
                idleVersion++;
                tracker.Interval=110;
                browser.MemoryUsageTargetLevel=CoreWebView2MemoryUsageTargetLevel.Normal;
                if(cssDirty || uiDirty)debounce.Start();
            }else{
                tracker.Interval=useRail?110:activeDocs.Count==0?900:300;
                browser.MemoryUsageTargetLevel=CoreWebView2MemoryUsageTargetLevel.Low;
                if(jobs.Count==0)ScheduleRelease();
            }
        }catch{}
    }
    int idleVersion;
    async void ScheduleRelease(){
        if(activeDocs.Count!=0 || stopping || Visible || !ready)return;
        var version=++idleVersion;
        await Task.Delay(8000);
        if(version!=idleVersion || stopping || Visible || jobs.Count!=0 || reads.Count!=0 || !ready || waitingSnapshot || activeDocs.Count!=0)return;
        waitingSnapshot=true;
        Post(new{type="saveState",idle=true});
    }
 }
}

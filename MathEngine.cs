using System;
using System.Diagnostics;
using System.Windows.Forms;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;


// Only pass fixed event names, exception types and numeric metadata here.
// Never log worker output, exception messages, prompts or formula source.
static class MathLog {
    internal static string FileName {get{return Path.Combine(Path.GetDirectoryName(Provider.FileName),"mathjax.log");}}
    static readonly object gate=new object();
    static readonly int pid=Process.GetCurrentProcess().Id;
    internal static void Write(string message){
        try{
            lock(gate){
                string path=FileName;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                if(File.Exists(path) && new FileInfo(path).Length>=256*1024){
                    File.Delete(path+".1");
                    File.Move(path,path+".1");
                }
                File.AppendAllText(path,DateTime.UtcNow.ToString("O")+" Glance "+
                    typeof(MathLog).Assembly.GetName().Version.ToString(3)+" Windows pid="+pid+" "+message+Environment.NewLine);
            }
        }catch(Exception){} // Diagnostics must not interrupt rendering.
    }
    internal static void Open(Form owner){
        try{
            Write("log-opened");
            if(!File.Exists(FileName))throw new IOException();
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"notepad.exe"),
                "\""+FileName+"\""){UseShellExecute=false});
        }catch(Exception){MessageBox.Show(owner,"Could not open the math log at "+FileName);}
    }
}

// A single local typesetter for the UI thread. Formula text is data on stdin,
// never a command line, a file name, or JavaScript source.
static class MathEngine {
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
    static readonly UTF8Encoding Utf8=new UTF8Encoding(false);
    static Process worker;
    static string folder;
    static DateTime retryAfter;
    static int requests;
    static string stage;
    static readonly string[] reasons={"!input-rejected","!empty-layout","!too-wide","!image-limit","!svg-rejected",
        "!unknown-command","!unknown-environment","!tex-error","!engine-error"};

    static string State(){
        try{
            if(worker==null)return "";
            string info=" worker="+worker.Id+" requests="+requests;
            if(worker.HasExited)return info+" exit="+worker.ExitCode;
            worker.Refresh();
            return info+" rss_kb="+(worker.WorkingSet64/1024);
        }catch(Exception){return " worker=unavailable";}
    }

    static void Prepare(){
        if(folder!=null)return;
        string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Glance","math",Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        AppDomain.CurrentDomain.ProcessExit+=(s,e)=>{
            Stop();
            try{Directory.Delete(dir,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        };
        using(var stream=typeof(MathEngine).Assembly.GetManifestResourceStream("engine.zip"))
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
            foreach(var part in zip.Entries)
                using(var src=part.Open())
                using(var dest=new FileStream(Path.Combine(dir,part.Name),FileMode.CreateNew,FileAccess.Write))
                    src.CopyTo(dest);
        }
        folder=dir; // Only reuse a fully extracted bundle.
    }

    static Process Start(string file,string args){
        var info=new ProcessStartInfo(Path.Combine(folder,file),args){
            WorkingDirectory=folder,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=Utf8
        };
        var child=Process.Start(info);
        child.ErrorDataReceived+=(s,e)=>{
            if(e.Data==null)return;
            if(e.Data.IndexOf("out of memory",StringComparison.OrdinalIgnoreCase)>=0)
                MathLog.Write(file+" out-of-memory");
            else if(e.Data.IndexOf("stack overflow",StringComparison.OrdinalIgnoreCase)>=0)
                MathLog.Write(file+" stack-overflow");
        };
        child.BeginErrorReadLine();
        return child;
    }

    static void Stop(){
        if(worker==null)return;
        try{if(!worker.HasExited){worker.Kill();worker.WaitForExit(500);}}catch(InvalidOperationException){}
        worker.Dispose();
        worker=null;
    }

    internal static Bitmap Render(string tex,bool display,float em,int width,Color ink,Color paper){
        if(tex.Length>4096 || width<32){MathLog.Write("input-limit width="+width);return null;}
        if(DateTime.UtcNow<retryAfter)return null;
        bool recovering=retryAfter!=default(DateTime);
        retryAfter=default(DateTime);
        // A stale pipe must not disable all later equations in this tray session.
        for(int attempt=0;attempt<2;attempt++){
            var watch=Stopwatch.StartNew();
            try{
                stage="check-worker";
                if(worker!=null && worker.HasExited){
                    MathLog.Write("unexpected-exit"+State());
                    recovering=true;
                    Stop();
                }
                var result=RenderOnce(tex,display,em,width,ink,paper);
                if(recovering && result!=null)MathLog.Write("recovered"+State());
                return result;
            }catch(Exception ex){
                MathLog.Write("failure stage="+stage+" attempt="+(attempt+1)+" elapsed_ms="+watch.ElapsedMilliseconds+
                    " type="+ex.GetType().Name+" hresult="+ex.HResult.ToString("X8")+State());
                recovering=true;
                Stop();
                if(attempt==1){
                    retryAfter=DateTime.UtcNow.AddSeconds(10);
                    MathLog.Write("cooldown seconds=10");
                }
            }
        }
        return null;
    }

    static Bitmap RenderOnce(string tex,bool display,float em,int width,Color ink,Color paper){
        stage="extract";
        Prepare();
        if(worker==null){
            stage="launch";
            worker=Start("qjs.exe","--memory-limit 98304 --stack-size 2048 --std engine.js");
            requests=0;
            MathLog.Write("started"+State());
        }
        requests++;
        stage="send";
        var data=Utf8.GetBytes(Json.Serialize(new object[]{tex,display,em*(display?1.23:1.04),width,
            String.Format("#{0:X2}{1:X2}{2:X2}",ink.R,ink.G,ink.B)})+"\n");
        var line=worker.StandardOutput.ReadLineAsync();
        var send=worker.StandardInput.BaseStream.WriteAsync(data,0,data.Length);
        if(!send.Wait(1500))throw new TimeoutException();
        worker.StandardInput.BaseStream.Flush();
        stage="response";
        if(!line.Wait(2500))throw new TimeoutException();
        if(line.Result==null)throw new EndOfStreamException();
        if(line.Result=="OOM" || line.Result=="RESTART"){
            stage=line.Result=="OOM"?"out-of-memory":"runtime-exhausted";
            throw new IOException();
        }
        stage="decode";
        string svg=Json.Deserialize<string>(line.Result);
        if(Array.IndexOf(reasons,svg)>=0){
            MathLog.Write("rejected reason="+svg.Substring(1)+" width="+width+State());
            return null;
        }
        if(svg==null || !svg.StartsWith("<svg",StringComparison.Ordinal))throw new InvalidDataException();
        stage="raster-launch";
        using(var png=new MemoryStream())
        using(var child=Start("resvg.exe", (svg.Contains("<text")?"":"--skip-system-fonts ")+"- -c")){
            try{
                stage="raster-send";
                var read=child.StandardOutput.BaseStream.CopyToAsync(png);
                byte[] bytes=Utf8.GetBytes(svg);
                var write=child.StandardInput.BaseStream.WriteAsync(bytes,0,bytes.Length);
                if(!write.Wait(1500))throw new TimeoutException();
                child.StandardInput.Close();
                stage="raster-response";
                if(!read.Wait(1500) || !child.WaitForExit(500))throw new TimeoutException();
                if(child.ExitCode!=0){MathLog.Write("raster-failure exit="+child.ExitCode+State());return null;}
                stage="png-decode";
                png.Position=0;
                using(var image=new Bitmap(png)){
                    var result=new Bitmap(image.Width,image.Height,System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                    using(var g=Graphics.FromImage(result)){
                        g.Clear(paper);
                        g.DrawImageUnscaled(image,0,0);
                    }
                    return result;
                }
            }finally{if(!child.HasExited)child.Kill();}
        }
    }
}

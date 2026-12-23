using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

// A single local typesetter for the UI thread. Formula text is data on stdin,
// never a command line, a file name, or JavaScript source.
static class MathEngine {
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
    static readonly UTF8Encoding Utf8=new UTF8Encoding(false);
    static Process worker;
    static string folder;
    static DateTime retryAfter;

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
        if(tex.Length>4096 || width<32 || DateTime.UtcNow<retryAfter)return null;
        // A stale pipe must not disable all later equations in this tray session.
        for(int attempt=0;attempt<2;attempt++){
            try{
                if(worker!=null && worker.HasExited)Stop();
                return RenderOnce(tex,display,em,width,ink,paper);
            }catch(Exception){
                Stop();
                if(attempt==1)retryAfter=DateTime.UtcNow.AddSeconds(10);
            }
        }
        return null;
    }

    static Bitmap RenderOnce(string tex,bool display,float em,int width,Color ink,Color paper){
        Prepare();
        if(worker==null)worker=Start("qjs.exe","--memory-limit 98304 --stack-size 2048 --std engine.js");
        var data=Utf8.GetBytes(Json.Serialize(new object[]{tex,display,em*(display?1.23:1.04),width,
            String.Format("#{0:X2}{1:X2}{2:X2}",ink.R,ink.G,ink.B)})+"\n");
        var line=worker.StandardOutput.ReadLineAsync();
        var send=worker.StandardInput.BaseStream.WriteAsync(data,0,data.Length);
        if(!send.Wait(1500))throw new IOException();
        worker.StandardInput.BaseStream.Flush();
        if(!line.Wait(2500) || line.Result==null || line.Result=="RESTART")throw new IOException();
        string svg=Json.Deserialize<string>(line.Result);
        if(String.IsNullOrEmpty(svg))return null;
        using(var png=new MemoryStream())
        using(var child=Start("resvg.exe", (svg.Contains("<text")?"":"--skip-system-fonts ")+"- -c")){
            try{
                var read=child.StandardOutput.BaseStream.CopyToAsync(png);
                byte[] bytes=Utf8.GetBytes(svg);
                var write=child.StandardInput.BaseStream.WriteAsync(bytes,0,bytes.Length);
                if(!write.Wait(1500))throw new IOException();
                child.StandardInput.Close();
                if(!read.Wait(1500) || !child.WaitForExit(500))throw new IOException();
                if(child.ExitCode!=0)return null;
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

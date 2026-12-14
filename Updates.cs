using System;
using System.IO;
using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

static class Updates {
    const string Repo="aravsunil09-svg/Glance";
    static readonly Version Current=typeof(Updates).Assembly.GetName().Version;
    static string Flag {get{return Path.Combine(Path.GetDirectoryName(Provider.FileName),"auto-update");}}
    static bool running;
    static string ready;
    static NotifyIcon icon;
    static System.Windows.Forms.Timer clock;
    static Func<bool> idle,cleanSettings;

    // The replacement must wait before acquiring the single-instance mutex,
    // registering hotkeys or removing the old, still locked executable.
    internal static bool WaitForPrevious(string value){
        int pid;
        if(!int.TryParse(value,out pid) || pid<=0 || pid==Process.GetCurrentProcess().Id)return false;
        try{
            using(var previous=Process.GetProcessById(pid))return previous.WaitForExit(30000);
        }catch(ArgumentException){return true;} // Already exited.
        catch(InvalidOperationException){return true;}
        catch(System.ComponentModel.Win32Exception){return false;}
    }
    internal static bool Launch(string path,string digest){
        try{
            using(var stream=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(stream.Length>8388608 || !Verified(File.ReadAllBytes(path),digest))return false;
                using(var current=Process.GetCurrentProcess())
                using(var child=Process.Start(new ProcessStartInfo(path,"--after-update "+current.Id){
                    UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(path)
                }))return child!=null;
            }
        }catch(Exception){return false;}
    }
    internal static void ScheduleRestart(string path,string digest,Func<bool> canRestart){
        var restart=new Timer{Interval=500};
        restart.Tick+=(s,e)=>{
            if(!canRestart())return;
            restart.Dispose();
            if(Launch(path,digest)){
                Application.Exit();
                return;
            }
            ready="Automatic restart failed. Please reopen Glance.";
            if(icon!=null)icon.ShowBalloonTip(6000,"Glance update",ready,ToolTipIcon.Warning);
        };
        restart.Start();
    }

    internal static bool Newer(string tag){
        Version v;
        return Regex.IsMatch(tag??"",@"\Av[0-9]+\.[0-9]+\.[0-9]+\z") &&
            Version.TryParse(tag.Substring(1),out v) && v>Current;
    }
    internal static bool Verified(byte[] data,string digest){
        using(var sha=SHA256.Create())
            return data.Length>0 && digest=="sha256:"+BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();
    }
    static string BackupName(string filename,string source){
        using(var sha=SHA256.Create())
        using(var stream=File.OpenRead(source))
            return filename+"."+BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")+".glance-old";
    }
    // A running executable can be renamed but usually remains locked until exit.
    internal static void Cleanup(string filename){
        try{
            foreach(string path in Directory.EnumerateFiles(Path.GetDirectoryName(filename),"*.glance-old")){
                if(!path.StartsWith(filename+".",StringComparison.OrdinalIgnoreCase) ||
                    path.Length!=filename.Length+65+".glance-old".Length ||
                    (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)continue;
                if(path==BackupName(filename,path))File.Delete(path);
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal static void Install(string filename,byte[] data){
        string previous=BackupName(filename,filename);
        string temp=filename+"."+Guid.NewGuid().ToString("N")+".tmp";
        if(File.Exists(previous))throw new IOException();
        using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write))stream.Write(data,0,data.Length);
        try{
            File.Move(filename,previous);
            try{File.Move(temp,filename);}
            catch{File.Move(previous,filename);throw;}
            try{File.Delete(previous);}catch(IOException){}catch(UnauthorizedAccessException){}
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public class Asset {public string name{get;set;} public string digest{get;set;}}
    public class Release {
        public bool? draft{get;set;} public bool? prerelease{get;set;}
        public string tag_name{get;set;} public Asset[] assets{get;set;}
    }
    static async Task<string> Check(bool automatic){
        if(ready!=null)return ready;
        if(running)return "Already checking for updates.";
        running=true;
        try{
            using(var http=new HttpClient()){
                http.Timeout=TimeSpan.FromSeconds(30);
                http.MaxResponseContentBufferSize=8388608;
                http.DefaultRequestHeaders.UserAgent.ParseAdd("Glance/"+Current.ToString(3));
                string raw=await http.GetStringAsync("https://api.github.com/repos/"+Repo+"/releases/latest");
                var release=new JavaScriptSerializer().Deserialize<Release>(raw);
                string tag=release.tag_name;
                if(release.draft!=false || release.prerelease!=false || !Newer(tag))return "No newer stable release.";
                var file=Array.Find(release.assets,a=>a.name=="Glance.exe");
                if(file==null)return "Windows build not available yet.";
                var data=await http.GetByteArrayAsync("https://github.com/"+Repo+"/releases/download/"+tag+"/Glance.exe");
                if(!Verified(data,file.digest))return "Could not verify the download. Update cancelled.";
                if(automatic && !File.Exists(Flag))return "Automatic updates are off.";
                string path=Application.ExecutablePath;
                try{Install(path,data);}
                catch(Exception){return "Could not replace Glance. Download it from GitHub Releases.";}
                ready=tag+" installed. Glance will restart automatically when idle.";
                ScheduleRestart(path,file.digest,()=>idle() || (cleanSettings!=null && cleanSettings()));
                if(automatic && icon!=null)icon.ShowBalloonTip(5000,"Glance updated",ready,ToolTipIcon.Info);
                return ready;
            }
        }catch(Exception){return "Could not check GitHub. Try again later.";}
        finally{running=false;}
    }
    static async void Daily(){
        if(!File.Exists(Flag) || running || ready!=null)return;
        try{
            if(DateTime.UtcNow-File.GetLastWriteTimeUtc(Flag)<TimeSpan.FromDays(1))return;
            File.SetLastWriteTimeUtc(Flag,DateTime.UtcNow);
            await Check(true);
        }catch(Exception){}
    }
    internal static void Start(NotifyIcon tray,Func<bool> isIdle){
        idle=isIdle;
        icon=tray;
        Cleanup(Application.ExecutablePath);
        clock=new System.Windows.Forms.Timer{Interval=3600000};
        clock.Tick+=(s,e)=>Daily();
        clock.Start();
        Application.Idle+=FirstIdle;
    }
    static void FirstIdle(object sender,EventArgs e){
        Application.Idle-=FirstIdle;
        Daily();
    }
    internal static void Settings(Card owner,Func<bool> canClose){
        using(var c=new Card("Updates",336)){
            c.LabelAt("Glance "+Current.ToString(3)+"   /   Stable releases",24,88);
            c.LabelAt("Check GitHub daily. Glance restarts automatically after installing a verified update.",24,126,false,432,58);
            var toggle=c.ActionButton("",24,192,213,false);
            var check=c.ActionButton("Update now",248,192,208,true);
            var info=c.LabelAt(ready??"",24,248,false,432,73);
            Action refresh=()=>toggle.Text="Automatic   /   "+(File.Exists(Flag)?"On":"Off");
            refresh();
            toggle.Click+=(s,e)=>{
                try{
                    if(File.Exists(Flag))File.Delete(Flag);
                    else{
                        Directory.CreateDirectory(Path.GetDirectoryName(Flag));
                        File.WriteAllText(Flag,"Glance");
                        File.SetLastWriteTimeUtc(Flag,DateTime.UtcNow.AddDays(-2));
                        Daily();
                    }
                    refresh();
                }catch(Exception){info.Text="Could not save update preferences.";}
            };
            check.Click+=async(s,e)=>{
                check.Enabled=false;info.Text="Checking GitHub…";
                var result=await Check(false);
                if(!c.IsDisposed){info.Text=result;check.Enabled=true;}
            };
            cleanSettings=()=>c.Visible && c.Enabled && canClose();
            try{c.ShowDialog(owner);}finally{cleanSettings=null;}
        }
    }
}

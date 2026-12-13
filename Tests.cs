using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Windows.Forms;
class Tests {
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
    static Button FindButton(Control form,string label){
        foreach(Control item in form.Controls)if(item is Button && item.Text==label)return (Button)item;
        throw new Exception("Missing "+label);
    }
    [STAThread] static void Main(string[] args){
        if(args.Length>0){
            if(args[0]=="login"){
                Console.Error.WriteLine("Logged in using ChatGPT");
                return;
            }
            if(args[0]!="exec" || Environment.GetEnvironmentVariable("OPENAI_API_KEY")!=null ||
               !File.Exists("crop.png") || !Console.In.ReadToEnd().Contains("Question: ") ||
               !Array.Exists(args,x=>x=="forced_login_method=chatgpt") ||
               !Array.Exists(args,x=>x=="read-only")){Environment.ExitCode=1;return;}
            string tally=Environment.GetEnvironmentVariable("GLANCE_TEST_COUNT");
            if(!String.IsNullOrEmpty(tally))File.AppendAllText(tally,"x");
            File.WriteAllText("answer.txt","mock plan reply");
            return;
        }
        var oldPath=Environment.GetEnvironmentVariable("PATH");
        try{
            Environment.SetEnvironmentVariable("PATH",Environment.SystemDirectory);
            string desktop=ChatPlan.DesktopCli();
            if(desktop!=null){
                Check(ChatPlan.FindCli()==desktop,"discover desktop Codex without PATH");
                using(var cli=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(desktop,"--version"){
                    UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true})){
                    var version=cli.StandardOutput.ReadToEnd().Trim();
                    cli.WaitForExit();
                    Check(cli.ExitCode==0 && version.StartsWith("codex-cli "),version);
                }
            }else Console.WriteLine("No registered desktop package. Skipping desktop CLI launch.");
        }finally{Environment.SetEnvironmentVariable("PATH",oldPath);}
        Check(!ChatPlan.IsChat("Logged in using API key") && !ChatPlan.IsChat("Not logged in"),"reject non-plan login");
        var plan=new Provider{Index=4,Url="",Model="Automatic",Key="dummy"};
        try{plan.Validate();throw new Exception("Plan accepted key");}catch(ArgumentException){Check(true,"reject plan key");}
        plan.Key="";
        ChatPlan.Executable=Application.ExecutablePath;
        ChatPlan.Home=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
        Environment.SetEnvironmentVariable("OPENAI_API_KEY","fake");
        try{
            Check(plan.Ask("test question",new byte[]{1,2},CancellationToken.None).GetAwaiter().GetResult()=="mock plan reply","mock Codex image request");
        }finally{Directory.Delete(ChatPlan.Home);}

        Check(Selector.Selection(new Point(45,30),new Point(-4,3),new Rectangle(0,0,100,100))==new Rectangle(0,3,45,27),"reverse drag and clamp");
        var p=new Provider{Index=3,Url="http://example.org",Key="synthetic",Model="test"};
        try{p.Validate();throw new Exception("insecure endpoint accepted");}catch(ArgumentException){Console.WriteLine("PASS reject remote HTTP");}
        var server=new TcpListener(IPAddress.Loopback,0);
        server.Start();
        p.Url="http://127.0.0.1:"+((IPEndPoint)server.LocalEndpoint).Port+"/v1/chat/completions";
        Provider.FileName=Path.GetTempFileName();
        try{
            p.Save();
            Check(Provider.Load().Key==p.Key && !File.ReadAllText(Provider.FileName).Contains(p.Key),"encrypted settings roundtrip");
        }finally{File.Delete(Provider.FileName);}
        byte[] png;
        using(var b=new Bitmap(7,5))
        using(var mem=new MemoryStream()){
            b.Save(mem,System.Drawing.Imaging.ImageFormat.Png);png=mem.ToArray();
        }
        var mock=Task.Run(()=>{
            using(var client=server.AcceptTcpClient())
            using(var stream=client.GetStream())
            using(var reader=new StreamReader(stream)){
                int length=0;string line;bool auth=false;
                while(!String.IsNullOrEmpty(line=reader.ReadLine())){
                    if(line.StartsWith("Content-Length:"))length=int.Parse(line.Substring(15));
                    if(line=="Authorization: Bearer synthetic")auth=true;
                }
                var buf=new char[length];reader.ReadBlock(buf,0,length);
                var body=new string(buf);
                Check(auth && body.Contains(Convert.ToBase64String(png)) && body.Contains("Hello") && !body.Contains("synthetic"),"image, prompt and authorization");
                var json="{\"choices\":[{\"message\":{\"content\":\"OK\"}}]}";
                var bytes=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: "+json.Length+"\r\nConnection: close\r\n\r\n"+json);
                stream.Write(bytes,0,bytes.Length);
            }
        });
        using(var timeout=new CancellationTokenSource(5000)){
            Check(p.Ask("Hello",png,timeout.Token).GetAwaiter().GetResult()=="OK","local mock reply");mock.Wait();
        }
        server.Stop();
        Application.EnableVisualStyles();
        Check(CaptureKey.Valid(Keys.Control|Keys.Alt|Keys.G) && CaptureKey.Valid(Keys.F8)
            && !CaptureKey.Valid(Keys.G) && !CaptureKey.Valid(Keys.F12)
            && CaptureKey.Mods(CaptureKey.Default)==0x4006,"shortcut validation and modifier mapping");
        using(var form=new Form()){
            string folder=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
            Provider.FileName=Path.Combine(folder,"connection.dat");
            var chosen=new CaptureKey();
            var blocker=new CaptureKey();
            using(var other=new Form()){
                try{
                    var first=Keys.Control|Keys.Alt|Keys.Shift|Keys.F8;
                    var second=Keys.Control|Keys.Alt|Keys.Shift|Keys.F9;
                    Check(chosen.Bind(form.Handle,first,true)==null && CaptureKey.Load()==first,"save and reload shortcut");
                    Check(blocker.Bind(other.Handle,second,false)==null && chosen.Bind(form.Handle,second,true)!=null &&
                        chosen.Current==first && CaptureKey.Load()==first,"conflict retains old shortcut");
                    blocker.Stop(other.Handle);
                    Check(chosen.Bind(form.Handle,second,true)==null && CaptureKey.Load()==second,"rebind without restarting");
                }finally{
                    chosen.Stop(form.Handle);blocker.Stop(other.Handle);
                    if(Directory.Exists(folder)){File.Delete(Path.Combine(folder,"shortcut.txt"));Directory.Delete(folder);}
                }
            }
        }
        using(var app=new Glance(plan))
        using(var crop=new Bitmap(530,185)){
            using(var g=Graphics.FromImage(crop)){
                g.Clear(Color.FromArgb(23,31,48));
                using(var font=new Font("Consolas",16)){
                    g.DrawString("def greet(name):",font,Brushes.Aquamarine,22,25);
                    g.DrawString("    print('Hello, ' + name)",font,Brushes.White,22,63);
                    g.DrawString("greet('Glance')",font,Brushes.SkyBlue,22,113);
                }
            }
            bool settings=false;
            app.TrayClick(MouseButtons.Left,card=>{
                card.Opacity=0;
                card.TopMost=false;
                card.Location=new Point(-20000,-20000);
                card.Shown+=(s,e)=>{
                    settings=card.Text=="Settings" && FindButton(card,"Capture shortcut").Visible;
                    if(Environment.GetEnvironmentVariable("GLANCE_TEST_RENDER")=="1"){
                        using(var b=new Bitmap(card.Width,card.Height)){
                            card.DrawToBitmap(b,card.ClientRectangle);
                            b.Save("settings.png",System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                    card.Close();
                };
            });
            Check(settings,"tray left-click opens Settings");
            foreach(string name in new[]{"Explain","Read text","Translate","Debug","Send"}){
                string tally=Path.GetTempFileName();
                Environment.SetEnvironmentVariable("GLANCE_TEST_COUNT",tally);
                bool done=false;
                using(var timer=new System.Windows.Forms.Timer{Interval=40}){
                    app.Review(crop, card=>{
                        card.Opacity=0;
                        card.TopMost=false;
                        card.Location=new Point(-20000,-20000);
                        var start=DateTime.UtcNow;
                        card.Shown+=(s,e)=>{
                            var btn=FindButton(card,name);
                            foreach(Control child in card.Controls){
                                if(child is GlassButton && (child.Region==null || child.Region.IsVisible(0,0) ||
                                    child.BackColor.A!=255))throw new Exception("Unclipped button "+child.Text);
                            }
                            if(name=="Explain" && Environment.GetEnvironmentVariable("GLANCE_TEST_RENDER")=="1"){
                                using(var b=new Bitmap(card.Width,card.Height)){
                                    card.DrawToBitmap(b,card.ClientRectangle);
                                    b.Save("preview.png",System.Drawing.Imaging.ImageFormat.Png);
                                }
                            }
                            if(name=="Send")foreach(Control item in card.Controls)
                                if(item is Panel)foreach(Control child in item.Controls)if(child is TextBox)child.Text="test question";
                            btn.PerformClick();
                            btn.PerformClick();
                            timer.Start();
                        };
                        timer.Tick+=(s,e)=>{
                            done=FindButton(card,"Copy answer").Visible;
                            if(done || (DateTime.UtcNow-start).TotalSeconds>8){timer.Stop();card.Close();}
                        };
                    });
                }
                Check(done && File.ReadAllText(tally)=="x","one overlay request "+name);
                Environment.SetEnvironmentVariable("GLANCE_TEST_COUNT",null);
                File.Delete(tally);
            }
        }
        using(var c=new Card("Test",440)){
            var field=c.Field(163);
            Check(c.ClientRectangle.Contains(field.Bounds),"form layout");
        }
    }
}

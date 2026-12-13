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
    [STAThread] static void Main(string[] args){
        if(args.Length>0){
            if(args[0]=="login"){
                Console.Error.WriteLine("Logged in using ChatGPT");
                return;
            }
            if(args[0]!="exec" || Environment.GetEnvironmentVariable("OPENAI_API_KEY")!=null ||
               !File.Exists("crop.png") || !Console.In.ReadToEnd().Contains("test question") ||
               !Array.Exists(args,x=>x=="forced_login_method=chatgpt") ||
               !Array.Exists(args,x=>x=="read-only")){Environment.ExitCode=1;return;}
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
        using(var c=new Card("Test",440)){
            var field=c.Field(163);
            Check(c.ClientRectangle.Contains(field.Bounds),"form layout");
        }
    }
}

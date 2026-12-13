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
    [STAThread] static void Main(){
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

using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Windows.Forms;
class Tests {
    sealed class CaptureProbe : Glance {
        public int Calls,Slot;
        public CaptureProbe(Provider p):base(p){}
        internal override void Snip(int slot){Calls++;Slot=slot;}
    }
    static void CheckInterruption(Provider provider,Bitmap crop,int slot){
        string tally=Path.GetTempFileName();
        Environment.SetEnvironmentVariable("GLANCE_TEST_COUNT",tally);
        try{
            using(var app=new CaptureProbe(provider))
            using(var timer=new System.Windows.Forms.Timer{Interval=30}){
                var handle=app.Handle;
                var clock=System.Diagnostics.Stopwatch.StartNew();
                bool interrupted=false;
                app.Review(crop,card=>{
                    card.TopMost=false;card.Opacity=0;
                    card.Shown+=(s,e)=>{
                        foreach(Control parent in card.Controls)if(parent is Panel)
                            foreach(Control child in parent.Controls)if(child is TextBox)child.Text="test question";
                        FindButton(card,"Send").PerformClick();
                        timer.Start();
                    };
                    timer.Tick+=(s,e)=>{
                        if(clock.ElapsedMilliseconds>7000){timer.Stop();card.Close();return;}
                        foreach(Control item in card.Controls)if(item is RichTextBox &&
                            (slot<0?File.ReadAllText(tally)=="x":item.Text.EndsWith(" then "))){
                            timer.Stop();
                            interrupted=true;
                            app.RequestCapture(slot);
                            app.RequestCapture(3);
                            return;
                        }
                    };
                });
                Application.DoEvents();
                Check(interrupted && app.Calls==1 && app.Slot==slot,
                    "interrupt pending answer once for "+(slot<0?"capture chooser":"new preset"));
            }
        }finally{
            Environment.SetEnvironmentVariable("GLANCE_TEST_COUNT",null);
            File.Delete(tally);
        }
    }
    sealed class HotkeyProbe : Form {
        internal int Count, Last;
        protected override void WndProc(ref Message m){
            if(m.Msg==0x312){Count++;Last=m.WParam.ToInt32();return;}
            base.WndProc(ref m);
        }
    }
    static void CheckMouseBindings(){
        var capture=new CaptureKey();
        var actions=new ActionKeys();
        var keys=Bindings.Defaults();
        var mb4=Keys.XButton1;
        var mb5=Keys.Control|Keys.XButton2;
        Check(CaptureKey.Valid(mb4) && CaptureKey.Valid(mb5) && CaptureKey.Valid(Keys.XButton2)
            && !CaptureKey.Valid(Keys.LButton) && !CaptureKey.Valid(Keys.Control|Keys.RButton)
            && CaptureKey.Display(mb4)=="MB4" && CaptureKey.Display(mb5)=="Ctrl + MB5","mouse shortcut labels and validation");
        using(var probe=new HotkeyProbe())
        using(var editor=new Card("Record",286)){
            var hwnd=probe.Handle;
            try{
                Check(capture.Bind(hwnd,mb4,true)==null && CaptureKey.Load()==mb4,"mouse capture persistence");
                keys[2]=mb5;
                Check(actions.Apply(hwnd,keys,true)==null && Bindings.Load()[2]==mb5,"mouse quick action persistence");
                Check(!Bindings.Valid(keys,mb5) && capture.Bind(hwnd,mb5,false)!=null && capture.Current==mb4,
                    "mouse duplicate rejected without losing capture");
                Check(!SideButtons.Route(Keys.XButton2,true,IntPtr.Zero) &&
                      !SideButtons.Route(Keys.Alt|mb4,true,IntPtr.Zero),"unmatched mouse buttons pass through");
                Check(SideButtons.Route(mb4,true,IntPtr.Zero) && SideButtons.Route(mb4,true,IntPtr.Zero)
                    && SideButtons.Route(mb4,false,IntPtr.Zero),"mouse press and release paired");
                Application.DoEvents();
                Check(probe.Count==1 && probe.Last==capture.Id,"mouse capture fires once per press");
                SideButtons.Route(mb5,true,IntPtr.Zero);
                Check(SideButtons.Route(Keys.XButton2,false,IntPtr.Zero),"mouse release after modifier up");
                Application.DoEvents();
                Check(probe.Count==2 && actions.Slot(probe.Last)==2,"mouse quick action dispatch");
                editor.Opacity=0;editor.Show();
                Keys seen=Keys.None;
                editor.Recording=k=>{seen=k;return true;};
                SideButtons.Route(mb4,true,editor.Handle);
                SideButtons.Route(mb4,false,editor.Handle);
                Application.DoEvents();
                Check(seen==mb4 && probe.Count==2,"mouse recording overrides active binding");
                editor.Recording=null;
                SideButtons.Watch(editor.Handle,new[]{Keys.XButton2});
                Check(!SideButtons.Route(Keys.XButton2,true,IntPtr.Zero)
                    && SideButtons.Route(Keys.XButton2,true,editor.Handle),"mouse local shortcut restricted to overlay");
                SideButtons.Route(Keys.XButton2,false,editor.Handle);
                editor.Close();
                Check(capture.Bind(hwnd,Keys.Control|Keys.F7,false)==null &&
                    !SideButtons.Route(mb4,true,IntPtr.Zero),"mouse rebind releases MB4");
                actions.Stop(hwnd);
                Check(!SideButtons.Route(mb5,true,IntPtr.Zero),"mouse unregister releases MB5");
            }finally{
                actions.Stop(hwnd);capture.Stop(hwnd);
                File.Delete(Bindings.Storage);
            }
        }
    }
    sealed class FakeGemini : HttpMessageHandler {
        public int Calls;
        public int[] Codes;
        public int RetryAfter;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token){
            Check(req.RequestUri.AbsoluteUri==Provider.Urls[5] && req.Content.ReadAsStringAsync().Result=="same crop","Gemini retry preserves destination and body");
            var result=new HttpResponseMessage((HttpStatusCode)Codes[Calls++]);
            if(RetryAfter>0)result.Headers.RetryAfter=new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(RetryAfter));
            return Task.FromResult(result);
        }
    }
    static void TestBusyGemini(){
        var p=new Provider{Index=5,Url=Provider.Urls[5],Model=Provider.Models[5],Key="dummy"};
        var server=new FakeGemini{Codes=new[]{503,503,200}};
        using(var http=new HttpClient(server)){
            var waits=new System.Collections.Generic.List<double>();
            Func<TimeSpan,CancellationToken,Task> delay=(t,token)=>{waits.Add(t.TotalSeconds);return Task.FromResult(true);};
            int retry=0;
            using(var res=p.Send(http,"same crop",CancellationToken.None,i=>retry=i,delay).GetAwaiter().GetResult())
                Check(res.IsSuccessStatusCode && server.Calls==3 && retry==2 && waits.Count==2 &&
                    waits[0]>=2 && waits[0]<3 && waits[1]>=4,"Gemini recovers after two 503s with backoff");
            server.Calls=0;server.Codes=new[]{503,503,503};server.RetryAfter=8;
            using(var res=p.Send(http,"same crop",CancellationToken.None,null,delay).GetAwaiter().GetResult())
                Check((int)res.StatusCode==503 && server.Calls==3 && waits[2]==8,"Gemini honors Retry-After and caps requests");
            server.Calls=0;server.RetryAfter=90;
            using(var res=p.Send(http,"same crop",CancellationToken.None,null,delay).GetAwaiter().GetResult())
                Check(server.Calls==1,"Gemini never retries early");
            server.Calls=0;server.RetryAfter=0;server.Codes=new[]{429};
            using(var res=p.Send(http,"same crop",CancellationToken.None,null,delay).GetAwaiter().GetResult())
                Check(server.Calls==1 && (int)res.StatusCode==429,"Gemini does not retry quota failures");
            server.Calls=0;server.Codes=new[]{503};
            using(var cancelled=new CancellationTokenSource()){
                try{
                    p.Send(http,"same crop",cancelled.Token,i=>cancelled.Cancel(),Task.Delay).GetAwaiter().GetResult();
                    throw new Exception("Ignored cancellation");
                }catch(OperationCanceledException){Check(server.Calls==1,"Gemini cancellation stops backoff");}
            }
        }
    }
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
    static Button FindButton(Control form,string label){
        foreach(Control item in form.Controls)if(item is Button && item.Text==label)return (Button)item;
        throw new Exception("Missing "+label);
    }
    class HoverButton : GlassButton {
        internal void Hover(){OnMouseEnter(EventArgs.Empty);}
    }
    // Check the composed form, not just isolated controls: a transparent
    // sibling can paint over a button even when its own rendering is correct.
    static void CheckLayout(Card card){
        foreach(Control a in card.Controls){
            if(!a.Visible)continue;
            if(!card.ClientRectangle.Contains(a.Bounds))throw new Exception(card.Text+" "+card.ClientSize+" outside card: "+a.Text+" "+a.Bounds);
            foreach(Control b in card.Controls){
                if(a==b || !b.Visible)continue;
                if(a.Bounds.IntersectsWith(b.Bounds))throw new Exception(card.Text+" overlap: "+a.Text+" "+a.Bounds+" / "+b.Text+" "+b.Bounds);
            }
            if(a is Panel)foreach(Control child in a.Controls)
                if(!a.ClientRectangle.Contains(child.Bounds))throw new Exception("Field clipped inside "+card.Text);
        }
    }
    static void CheckFieldEdges(Card card, bool save){
        using(var shot=new Bitmap(card.Width,card.Height)){
            card.DrawToBitmap(shot,card.ClientRectangle);
            int count=0;
            foreach(Control control in card.Controls){
                var btn=control as GlassButton;
                if(!control.Visible || (!(control is Panel) && (btn==null || btn.Symbol!=-3)))continue;
                count++;
                using(var face=new Bitmap(control.Width,control.Height)){
                    control.DrawToBitmap(face,control.ClientRectangle);
                    for(int y=0;y<card.Px(6);y++)for(int x=0;x<face.Width;x++)
                    {
                        // GDI+ rounds gradient channels slightly differently on translated surfaces.
                        Color a=shot.GetPixel(x+control.Left,y+control.Top),b=face.GetPixel(x,y);
                        if(Math.Abs(a.R-b.R)>3 || Math.Abs(a.G-b.G)>3 || Math.Abs(a.B-b.B)>3)
                            throw new Exception("Obscured top edge at "+control.Bounds+" x="+x+" y="+y+" "+a+" vs "+b);
                    }
                }
            }
            if(count!=4)throw new Exception("Missing settings controls");
            if(save)shot.Save("custom-settings.png",System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    static void CheckSettingsLayouts(){
        int seen=0;
        foreach(float scale in new[]{.8f,1f,1.25f,1.5f,1.75f,2f})
        for(int theme=0;theme<Palette.Names.Length;theme++){
            if(theme==0)Console.WriteLine("Requested scale "+scale+" on "+Screen.FromPoint(Cursor.Position).WorkingArea);
            using(var editor=new ThemeEditor(scale)){
                editor.TopMost=false;editor.Location=new Point(-20000,-20000);
                editor.Show();FindButton(editor,Palette.Names[theme]).PerformClick();
                CheckLayout(editor);editor.Close();
            }
            ThemeBook.Current=Palette.Preset(theme);
            for(int id=0;id<Provider.Names.Length;id++){
                if(id!=3 && id!=4 && !(scale==1f && theme==4))continue;
                var profile=new Provider{Index=id,Url=Provider.Urls[id],Model=Provider.Models[id],Key=""};
                using(var app=new Glance(profile)){
                    app.EditConnection(card=>{
                        card.TopMost=false;card.Opacity=0;card.Location=new Point(-20000,-20000);
                        card.Shown+=(s,e)=>{
                            CheckLayout(card);
                            if(FindButton(card,"Check model").Visible!=(id==5))throw new Exception("Wrong provider for model lookup");
                            if(id==3)CheckFieldEdges(card,theme==4 && scale==1 && Environment.GetEnvironmentVariable("GLANCE_TEST_RENDER")=="1");
                            seen++;card.Close();
                        };
                    },scale);
                }
            }
        }
        Check(seen==65,"settings layouts and composed field edges across 5 themes and 6 scales");
    }
    static void CheckButtons(Card card){
        CheckLayout(card);
        foreach(Control item in card.Controls){
            var button=item as GlassButton;
            if(button==null || !button.Visible)continue;
            int w=button.Width,h=button.Height;
            using(var b=new Bitmap(w,h))
            using(var background=new Bitmap(w,h)){
                using(var g=Graphics.FromImage(background))card.PaintBackdrop(g,button.Left,button.Top);
                button.DrawToBitmap(b,button.ClientRectangle);
                foreach(int x in new[]{0,w-1})foreach(int y in new[]{0,h-1})
                    if(b.GetPixel(x,y)!=background.GetPixel(x,y))throw new Exception("Corner mismatch on "+button.Text);
                if(button.Symbol==-4){
                    int left=w,top=h,right=0,bottom=0;
                    for(int x=0;x<w;x++)for(int y=0;y<h;y++)
                        if(b.GetPixel(x,y).R>145){
                            left=Math.Min(left,x);right=Math.Max(right,x);
                            top=Math.Min(top,y);bottom=Math.Max(bottom,y);
                        }
                    if(right<=left || bottom<=top || Math.Abs(left+right-w+1)>1 || Math.Abs(top+bottom-h+1)>1)
                        throw new Exception("Close glyph is off-center");
                }
            }
        }
        Check(true,card.Text+" button corners match backdrop and close icon is centered");
    }
    static Color HeaderSample(Card card){
        using(var b=new Bitmap(card.Width,card.Px(76))){
            using(var g=Graphics.FromImage(b))card.PaintBackdrop(g,0,0);
            return b.GetPixel(card.Px(160),card.Px(45));
        }
    }
    [STAThread] static void Main(string[] args){
        Equations.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        if(args.Length>0){
            if(args[0]=="--after-update"){
                if(args.Length==2 && Updates.WaitForPrevious(args[1]))
                    File.WriteAllText(Application.ExecutablePath+".started","ok");
                return;
            }
            if(args[0]=="--restart-probe"){
                string path=Application.ExecutablePath;
                var data=File.ReadAllBytes(path);
                string probeDigest;
                using(var sha=System.Security.Cryptography.SHA256.Create())
                    probeDigest="sha256:"+BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();
                Updates.Install(path,data);
                if(Updates.Launch(path,"bad probeDigest"))throw new Exception("Launched unverified update");
                using(var owner=new Form{Opacity=0,ShowInTaskbar=false})
                using(var modal=new Form{Opacity=0,ShowInTaskbar=false}){
                    owner.Shown+=(s,e)=>modal.ShowDialog(owner);
                    int ticks=0;
                    modal.Shown+=(s,e)=>Updates.ScheduleRestart(path,probeDigest,()=>++ticks>=2);
                    Application.Run(owner);
                    if(ticks!=2)throw new Exception("Restart interrupted active work");
                    Thread.Sleep(300);
                    if(File.Exists(path+".started"))throw new Exception("Replacement did not wait");
                }
                return;
            }
            if(args[0]=="login"){
                Console.Error.WriteLine("Logged in using ChatGPT");
                return;
            }
            if(args[0]!="app-server" || Environment.GetEnvironmentVariable("OPENAI_API_KEY")!=null ||
               !Array.Exists(args,x=>x=="forced_login_method=chatgpt")){Environment.ExitCode=1;return;}
            if(!Console.ReadLine().Contains("initialize"))return;
            Console.WriteLine("{\"id\":1,\"result\":{}}");
            Console.ReadLine();
            string start=Console.ReadLine();
            if(!start.Contains("ephemeral") || !start.Contains("read-only"))return;
            Console.WriteLine("{\"id\":2,\"result\":{\"thread\":{\"id\":\"demo\"}}}");
            string turn=Console.ReadLine();
            if(!turn.Contains("Question: ") || !turn.Contains("data:image/png;base64,"))return;
            if(turn.Contains("Question: More") || (turn.Contains("Current question: More") && !turn.Contains("mock plan reply")))return;
            string tally=Environment.GetEnvironmentVariable("GLANCE_TEST_COUNT");
            if(!String.IsNullOrEmpty(tally))File.AppendAllText(tally,"x");
            if(turn.Contains("Question: test question") && !String.IsNullOrEmpty(tally)){
                Console.WriteLine("{\"method\":\"item/agentMessage/delta\",\"params\":{\"delta\":\"**First** \\\\(x^2\\\\) then \"}}");
                Console.Out.Flush();
                if(!SpinWait.SpinUntil(()=>File.Exists(tally+".seen"),5000))return;
            }
            if(turn.Contains("Explain the visible error")){
                for(int i=0;i<600;i++){
                    Console.WriteLine("{\"method\":\"item/agentMessage/delta\",\"params\":{\"delta\":\"stream \"}}");
                    if(i%30==0)Thread.Sleep(18);
                }
            }
            foreach(string chunk in new[]{"mock ","plan reply"})
                Console.WriteLine("{\"method\":\"item/agentMessage/delta\",\"params\":{\"delta\":\""+chunk+"\"}}");
            Console.WriteLine("{\"method\":\"turn/completed\",\"params\":{\"turn\":{\"status\":\"completed\"}}}");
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
            int chunks=0;
            Check(plan.Ask("test question",new byte[]{1,2},CancellationToken.None,null,chunk=>chunks++).GetAwaiter().GetResult()=="mock plan reply" && chunks==2,"mock Codex image request");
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
        var keys=Bindings.Defaults();
        keys[0]=Keys.Control|Keys.Alt|Keys.Space;
        keys[1]=Keys.Control|Keys.Alt|Keys.G;
        Check(Bindings.Valid(keys,CaptureKey.Default) && !Bindings.Valid(keys,keys[0]),"overlay shortcut conflicts");
        keys[3]=keys[1];
        Check(!Bindings.Valid(keys,CaptureKey.Default),"reject duplicate shortcuts");
        using(var view=new RichTextBox()){
            view.Text="Question\npartial";
            Markdown.Render(view,9,"# Title\n- **text** and `code`\n```py\n**raw**\n```");
            Check(view.Text=="Question\nTitle\n•  text and code\n**raw**","Markdown reply and literal code");
            view.Select(view.Text.IndexOf("text"),4);
            Check(view.SelectionFont.Bold,"Markdown emphasis");
        }
        using(var view=new RichTextBox{ReadOnly=true,Width=305,BackColor=Color.FromArgb(28,47,60),
              ForeColor=Color.White,Font=new Font("Segoe UI",12)}){
            view.CreateControl();
            var diagnosticFolder=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString()));
            Provider.FileName=Path.Combine(diagnosticFolder.FullName,"connection.dat");
            File.WriteAllText(MathLog.FileName,new string('x',256*1024));
            foreach(string formula in new[]{@"\begin{pmatrix}a&b\\c&d\end{pmatrix}",
                    @"\begin{aligned}a&=b+c\\&=d\end{aligned}",@"\mathbb{R}\xrightarrow{\alpha}\mathcal{F}",
                    @"\ce{2H2 + O2 -> 2H2O}",@"\cancel{x}+\underbrace{a+b}_{n}",@"\braket{\psi|\phi}"}){
                using(var rendered=MathEngine.Render(formula,true,16,280,Color.White,Color.Black)){
                    Check(rendered!=null && rendered.Width<=280 && rendered.Height>12,"MathJax "+formula);
                }
            }
            string derivation=@"\begin{aligned}
I&=\pi\int_0^{\pi/2}
\left[x-\left(x+\frac{\pi}{2}
\right)\right]f(x)\,dx\\
&=-\frac{\pi^2}{2}\int_0^{\pi/2}
\frac{\sin x\cos x}{\sin^4x+
\cos^4x}\,dx.
\end{aligned}";
            using(var backup=Equations.Fallback(derivation,true,16,280,Color.White,Color.Black)){
                Check(backup.Height>45 && backup.Width<=280,"aligned integral without worker");
                if(Environment.GetEnvironmentVariable("GLANCE_TEST_RENDER")=="1")
                    backup.Save("obj/backup.png",System.Drawing.Imaging.ImageFormat.Png);
            }
            var interrupted=new LiveMarkdown();
            interrupted.Append(view,@"Now, since \(f(x+\pi/2)=-f(x)\),");
            var process=(System.Diagnostics.Process)typeof(MathEngine).GetField("worker",
                System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).GetValue(null);
            process.Kill();
            process.WaitForExit();
            foreach(char c in "\n\\[\n"+derivation+"\n\\]")interrupted.Append(view,c.ToString());
            Check(System.Text.RegularExpressions.Regex.Matches(view.Rtf,@"\\pict").Count==2 &&
                !view.Text.Contains("aligned"),"aligned integral after worker exit");
            using(var recovered=MathEngine.Render(derivation,true,16,280,Color.White,Color.Black))
                Check(recovered!=null && recovered.Height>65,"MathJax restart after worker exit");
            view.Clear();
            string bare=@"\begin{align*}x&=1\\y&=2\end{align*}";
            Markdown.Render(view,0,bare);
            Check(view.Rtf.Contains(@"\pict") && !view.Text.Contains("begin"),"MathJax standalone align");
            view.Clear();
            Check(MathEngine.Render(@"\includegraphics{file}",true,16,280,Color.White,Color.Black)==null,"MathJax blocks external content");
            MathEngine.Render(@"\privateExample{secret123}",true,16,280,Color.White,Color.Black);
            string diagnostic=File.ReadAllText(MathLog.FileName);
            Check(diagnostic.Contains("unexpected-exit") && diagnostic.Contains("exit=") &&
                diagnostic.Contains("recovered") && diagnostic.Contains("unknown-command") &&
                !diagnostic.Contains("privateExample") && !diagnostic.Contains("secret123") &&
                File.Exists(MathLog.FileName+".1"),"MathJax diagnostics recovery, rotation and privacy");
            string cases=@"\lfloor 2x\rfloor=
\begin{cases}
-1,&-\frac12\le x<0\\
0,&0\le x<\frac12\\
1,&\frac12\le x<1
\end{cases}";
            using(var bitmap=Equations.Typeset(cases,true,16,280,Color.White,Color.Black)){
                Check(bitmap.Height>70 && bitmap.Width<=280,"piecewise floor function fits sidebar");
                if(Environment.GetEnvironmentVariable("GLANCE_TEST_RENDER")=="1")
                    bitmap.Save("obj/cases.png",System.Drawing.Imaging.ImageFormat.Png);
            }
            var piecewise=new LiveMarkdown();
            string example="Since\n\\[\n"+cases+"\n\\]";
            foreach(char c in example)piecewise.Append(view,c.ToString());
            Check(view.Rtf.Contains(@"\pict") && !view.Text.Contains("cases"),"live piecewise formula");
            piecewise.Update(view,example,false);
            Check(System.Text.RegularExpressions.Regex.Matches(view.Rtf,@"\\pict").Count==1,"piecewise formula inserted once");
            string integral=@"I=\int_1^{e^{37}}\frac{\pi\sin(\pi\ln x)}{x}\,dx";
            using(var bmp=Equations.Typeset(integral,true,16,280,view.ForeColor,view.BackColor)){
                int ink=0;
                for(int x=0;x<bmp.Width;x++)
                    for(int y=0;y<bmp.Height;y++)if(bmp.GetPixel(x,y).R>150)ink++;
                Check(ink>100 && bmp.Height>40 && bmp.Width<=280,"typeset integral with limits and stacked fraction");
            }
            var styles=new System.Collections.Generic.List<string>();
            string math="\\[\n"+integral+"\n\\]\n"+@"Let \(u=\pi\ln x\), $x_1$ and $$\boxed{2}$$.";
            Markdown.Parse(math,(v,style)=>{if(style=="math" || style=="display")styles.Add(style);});
            Check(String.Join(",",styles)=="display,math,math,display","all four math delimiters");
            Markdown.Render(view,0,math+"\n`$a$` $5 and $10\n```tex\n\\(x\\)\n```");
            Check(view.Rtf.Contains(@"\pict") && !view.Text.Contains(@"\int") && !view.Text.Contains(@"\boxed") &&
                view.Text.Contains(@"$a$") && view.Text.Contains("$5 and $10") && view.Text.Contains(@"\(x\)"),
                "reply embeds equations and preserves code and prices");
            view.Text="Question\n";
            var live=new LiveMarkdown();
            live.Append(view,"First \\");
            live.Append(view,"[\n"+integral+"\n\\");
            Check(view.Text=="Question\nFirst ","hold split equation until its closing delimiter");
            live.Append(view,"] then ");
            Check(view.Rtf.Contains(@"\pict") && view.Text.EndsWith(" then "),"streaming integral appears before completion");
            int length=view.TextLength;
            foreach(char c in @"\(a_1\) $x^2$ $$\sqrt{2}$$ $2+3$ done")live.Append(view,c.ToString());
            Check(view.TextLength==length+4+3+5 && view.Text.EndsWith(" done"),"live math inserts four more pictures exactly once");
            live.Append(view,"\n`$x$` \n```tex\n\\(a\\)\n```\n$5 and $10");
            Check(view.Text.EndsWith("$5 and $10") && view.Text.Contains(@"$x$") && view.Text.Contains(@"\(a\)"),
                  "streaming math preserves code and currency");
            view.Text="Q\n";
            live=new LiveMarkdown();
            string markdownExample="# Title\n- **bold** and *italic* or ~~gone~~\n> `code`\n```cs\n**raw**\n```\nEnd";
            foreach(char c in markdownExample)live.Append(view,c.ToString());
            Check(view.Text=="Q\nTitle\n•  bold and italic or gone\n│  code\n**raw**\nEnd",
                "live Markdown across one-character batches");
            view.Select(view.Text.IndexOf("bold"),4);
            Check(view.SelectionFont.Bold,"live Markdown emphasis");
            view.Select(view.Text.IndexOf("italic"),6);
            Check(view.SelectionFont.Italic,"live Markdown italic");
            view.Select(view.Text.IndexOf("gone"),4);
            Check(view.SelectionFont.Strikeout,"live Markdown strike");
            view.Select(view.Text.IndexOf("**raw**"),7);
            Check(view.SelectionFont.Name=="Consolas","live fenced code is literal");
            live.Append(view," **open");
            view.Select(view.TextLength-4,4);
            Check(view.SelectionFont.Bold,"live Markdown unfinished bold");
            live.Update(view,markdownExample+" **open",false);
            Check(view.Text.EndsWith("End **open"),"restore unmatched marker on completion");
            view.Text="Q\n";
            live=new LiveMarkdown();
            string table="| Name | Score |\n| :--- | ---: |\n| **Alpha** | 42 |\n| "+@"a\|b"+" | `x|y` |";
            foreach(char c in table)live.Append(view,c.ToString());
            string snapshot=view.Text;
            string[] rows=snapshot.Split('\n');
            Check(rows.Length==5 && rows[1].StartsWith("Name") && rows[2].Contains("┼") &&
                rows[3].StartsWith("Alpha") && rows[3].EndsWith("42") && rows[4].StartsWith("a|b") &&
                rows[4].EndsWith("x|y"),"live Markdown table from one-character chunks");
            view.Select(snapshot.IndexOf("Alpha"),5);
            Check(view.SelectionFont.Bold,"live table bold cell");
            int gridX=-1,index=2;
            for(int row=1;row<=4;row++){
                var point=view.GetPositionFromCharIndex(index+rows[row].IndexOf(row==2?'┼':'│'));
                Check(index==view.GetFirstCharIndexFromLine(row) && (gridX<0 || Math.Abs(point.X-gridX)<=2),
                      "table visual alignment row "+row+" x="+point.X);
                gridX=point.X;
                index+=rows[row].Length+1;
            }
            string tail="\n| Long value with several words | $x^2$ |\n\nAfter";
            live.Append(view,tail);
            Check(view.Text.StartsWith(snapshot) && view.Text.EndsWith("After") && view.Rtf.Contains(@"\pict"),
                  "live table wraps and renders math");
            string streamed=view.Text;
            live.Update(view,table+tail,false);
            Markdown.Render(view,2,table+tail);
            Check(view.Text==streamed,"Markdown table history matches live output");
            Markdown.Render(view,0,@"\(\unknown{2}\) and \[unfinished");
            Check(view.Text.Contains("unknown") && view.Text.Contains("unfinished"),"unsupported math remains readable");
            File.Delete(MathLog.FileName);
            File.Delete(MathLog.FileName+".1");
            diagnosticFolder.Delete();
            Provider.FileName=Path.Combine(Path.GetTempPath(),"connection.dat");
        }
        var exported=new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(Palette.Preset(4));
        Check(ThemeEditor.Decode(exported).Liquid,"shared theme round trip");
        bool rejected=false;
        try{ThemeEditor.Decode(exported.Replace("#111F2C","invalid"));}catch(Exception){rejected=true;}
        Check(rejected,"invalid palette rejected");
        string probeFolder=Path.Combine(Path.GetTempPath(),"Glance update "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(probeFolder);
        string probe=Path.Combine(probeFolder,"Restart test.exe");
        File.Copy(Application.ExecutablePath,probe);
        using(var before=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(probe,"--restart-probe"){
            UseShellExecute=false,CreateNoWindow=true
        })){
            Check(before.WaitForExit(15000) && before.ExitCode==0,"update defers while busy and exits through nested modal dialogs");
        }
        Check(SpinWait.SpinUntil(()=>File.Exists(probe+".started"),10000),"updated process resumes after previous exit");
        Updates.Cleanup(probe);
        File.Delete(probe+".started");
        for(int attempt=0;attempt<100;attempt++){
            try{File.Delete(probe);break;}
            catch(IOException){Thread.Sleep(50);}
            catch(UnauthorizedAccessException){Thread.Sleep(50);}
        }
        Directory.Delete(probeFolder);
        Check(!Updates.Newer("v1.3.2") && Updates.Newer("v9.0.0") && !Updates.Newer("v1.3.0") && !Updates.Newer("v9.0.0-beta.1"),"stable updates only");
        string digest="sha256:ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        Check(Updates.Verified(Encoding.UTF8.GetBytes("abc"),digest) && !Updates.Verified(new byte[]{1},digest),"verify update bytes");
        string tempUpdate=Path.GetTempFileName();
        try{
            string backup=tempUpdate+"."+digest.Substring(7).ToUpperInvariant()+".glance-old";
            File.WriteAllText(backup,"changed");
            Updates.Cleanup(tempUpdate);
            Check(File.Exists(backup),"preserve unrelated backup");
            File.WriteAllText(backup,"abc");
            Updates.Cleanup(tempUpdate);
            Check(!File.Exists(backup),"clean old executable after exit");
            Updates.Install(tempUpdate,Encoding.UTF8.GetBytes("abc"));
            Check(File.ReadAllText(tempUpdate)=="abc","replace local test build");
        }finally{File.Delete(tempUpdate);}
        Check(CaptureKey.Valid(Keys.Control|Keys.Alt|Keys.G) && CaptureKey.Valid(Keys.F8)
            && !CaptureKey.Valid(Keys.G) && !CaptureKey.Valid(Keys.F12)
            && CaptureKey.Mods(CaptureKey.Default)==0x4006,"shortcut validation and modifier mapping");
        using(var form=new Form()){
            string folder=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
            Provider.FileName=Path.Combine(folder,"connection.dat");
            Check(ReplyDismissal.Load()==3,"auto-close defaults to three seconds");
            ReplyDismissal.Save(0);
            Check(ReplyDismissal.Load()==0,"auto-close Off persists");
            File.Delete(Path.Combine(folder,"auto-close.txt"));
            using(var overlay=new Form{ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new Point(-20000,-20000)})
            using(var input=new TextBox())
            using(var reply=new RichTextBox())
            using(var dismissal=new ReplyDismissal(overlay,input,reply)){
                overlay.Show();
                Action<int> wait=ms=>{
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    while(clock.ElapsedMilliseconds<ms){Application.DoEvents();System.Threading.Thread.Sleep(10);}
                };
                input.Text="draft";
                dismissal.Arm(1);
                wait(1250);
                Check(overlay.Visible,"auto-close protects follow-up drafts");
                input.Clear();
                dismissal.Cancel();
                wait(1250);
                Check(overlay.Visible,"auto-close cancelled for next request");
                dismissal.Arm(1);
                wait(1400);
                Check(!overlay.Visible,"auto-close dismisses idle overlay");
            }
            CheckMouseBindings();
            var chosen=new CaptureKey();
            var blocker=new CaptureKey();
            using(var other=new Form()){
                try{
                    var first=Keys.Control|Keys.Alt|Keys.Shift|Keys.F8;
                    var second=Keys.Control|Keys.Alt|Keys.Shift|Keys.F9;
                    Check(chosen.Bind(form.Handle,first,true)==null && CaptureKey.Load()==first,"save and reload shortcut");
                    Check(blocker.Bind(other.Handle,second,false)==null && chosen.Bind(form.Handle,second,true)!=null &&
                        chosen.Current==first && CaptureKey.Load()==first,"conflict retains old shortcut");
                    var global=new ActionKeys();
                    var actions=Bindings.Defaults();
                    actions[0]=Keys.Alt|Keys.Control|Keys.Shift|Keys.F6;
                    Check(global.Apply(form.Handle,actions,true)==null && global.Slot(100)==0 &&
                        Bindings.Load()[0]==actions[0],"register global action and reload");
                    actions[1]=second;
                    Check(global.Apply(form.Handle,actions,true)!=null && global.Slot(100)==0 &&
                        Bindings.Load()[1]==Keys.None,"retain actions on global conflict");
                    actions[1]=actions[0];actions[0]=Keys.None;
                    Check(global.Apply(form.Handle,actions,true)==null && global.Slot(100)==1,"remap global action slot");
                    global.Stop(form.Handle);
                    File.Delete(Bindings.Storage);
                    blocker.Stop(other.Handle);
                    Check(chosen.Bind(form.Handle,second,true)==null && CaptureKey.Load()==second,"rebind without restarting");
                }finally{
                    chosen.Stop(form.Handle);blocker.Stop(other.Handle);
                    if(Directory.Exists(folder)){File.Delete(Path.Combine(folder,"shortcut.txt"));Directory.Delete(folder);}
                }
            }
        }
        string themeFolder=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
        Provider.FileName=Path.Combine(themeFolder,"connection.dat");
        string themePath=Path.Combine(themeFolder,"themes.json");
        ThemeBook.Load();
        try{
            Check(ThemeBook.Saved.Active==0 && Card.Ink.R==12,"Twilight default");
            using(var editor=new ThemeEditor()){
                editor.TopMost=false;editor.Location=new Point(-20000,-20000);
                editor.Show();CheckLayout(editor);
                FindButton(editor,"Slot 2").PerformClick();
                FindButton(editor,"Bloom").PerformClick();
                FindButton(editor,"+").PerformClick();
                Check(Card.Ink.R==37 && ThemeBook.Current.Opacity==98,"live theme preview");
                FindButton(editor,"Liquid Glass").PerformClick();
                Check(ThemeBook.Current.Liquid && !ThemeBook.Current.Skyline && ThemeBook.Current.Opacity==90,"Liquid Glass preview");
                if(Environment.GetEnvironmentVariable("GLANCE_TEST_RENDER")=="1"){
                    using(var b=new Bitmap(editor.Width,editor.Height)){
                        editor.DrawToBitmap(b,editor.ClientRectangle);
                        b.Save("themes.png",System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                FindButton(editor,"Cancel").PerformClick();
                Check(Card.Ink.R==12 && !File.Exists(themePath),"cancel restores active palette");
            }
            using(var editor=new ThemeEditor()){
                editor.TopMost=false;editor.Location=new Point(-20000,-20000);
                editor.Shown+=(s,e)=>{
                    FindButton(editor,"Slot 3").PerformClick();
                    FindButton(editor,"Paper").PerformClick();
                    FindButton(editor,"Skyline   Off").PerformClick();
                    FindButton(editor,"Save & apply").PerformClick();
                };
                editor.ShowDialog();
            }
            ThemeBook.Load();
            Check(ThemeBook.Saved.Active==2 && ThemeBook.Current.Skyline && Palette.TextOn(Card.Ink).R<20,
                  "theme editor persists light mode and skyline");
            ThemeBook.Apply(1,Palette.Preset(1));
            ThemeBook.Load();
            Check(ThemeBook.Saved.Active==1 && ThemeBook.Saved.Slots[2].Skyline,"theme slots are independent");
            ThemeBook.Apply(1,Palette.Preset(4));
            ThemeBook.Load();
            Check(ThemeBook.Current.Liquid && ThemeBook.Current.Copy().Liquid && !ThemeBook.Saved.Slots[0].Liquid,"glass style persists independently");
            File.WriteAllText(themePath,"{} invalid");
            ThemeBook.Load();
            Check(ThemeBook.Saved.Active==0 && Card.Ink.R==12,"recover from malformed theme data");
        }finally{
            File.Delete(themePath);
            if(Directory.Exists(themeFolder))Directory.Delete(themeFolder);
            ThemeBook.Load();
        }
        Directory.CreateDirectory(themeFolder);
        string actionPath=Path.Combine(themeFolder,"actions.json");
        try{
            var old=Glance.LoadActions(true);
            for(int i=0;i<4;i++)old[i]=new[]{old[i][0],old[i][1]};
            old[1]=new[]{"Outline","Do not lose this"};
            File.WriteAllText(actionPath,new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(old));
            var migrated=Glance.LoadActions();
            Check(migrated[1][1]==old[1][1] && migrated[1][2]=="Text","preserve existing custom actions");
            ThemeBook.Current=Palette.Preset(4);
            using(var app=new Glance(plan)){
                app.EditActions(null,card=>{
                    card.Opacity=0;card.TopMost=false;card.Location=new Point(-20000,-20000);
                    card.Shown+=(s,e)=>{
                        CheckLayout(card);
                        FindButton(card,"Debug").PerformClick();
                        foreach(Control item in card.Controls)if(item is Panel){
                            var field=(TextBox)item.Controls[0];
                            field.Text=field.Multiline?"List the tasks.\r\nKeep dates.":"Tasks";
                        }
                        foreach(Control item in card.Controls){
                            var button=item as GlassButton;
                            if(button!=null && button.IconOnly)button.PerformClick();
                        }
                        FindButton(card,"Checklist").PerformClick();
                        Check(((GlassButton)FindButton(card,"Tasks")).Symbol==6,"action icon preview");
                        if(Environment.GetEnvironmentVariable("GLANCE_TEST_RENDER")=="1"){
                            using(var b=new Bitmap(card.Width,card.Height)){
                                card.DrawToBitmap(b,card.ClientRectangle);
                                b.Save("actions.png",System.Drawing.Imaging.ImageFormat.Png);
                            }
                        }
                        FindButton(card,"Save actions").PerformClick();
                    };
                });
                var saved=Glance.LoadActions();
                Check(saved[3][0]=="Tasks" && saved[3][1].Contains("Keep dates.") && saved[3][2]=="Checklist" &&
                      saved[1][1]==old[1][1],"custom action label, prompt and icon saved separately");
            }
        }finally{File.Delete(actionPath);Directory.Delete(themeFolder);}
        TestBusyGemini();
        using(var lookup=Provider.ModelLookup(Provider.Models[5],"dummy-key")){
            Check(lookup.Method.Method=="GET" && lookup.Content==null &&
                  lookup.RequestUri.AbsoluteUri=="https://generativelanguage.googleapis.com/v1beta/models/"+Provider.Models[5] &&
                  lookup.Headers.Contains("x-goog-api-key"),"Gemini model lookup sends no screenshot or prompt");
        }
        Check(Provider.GeminiError(429,"dummy-key").Contains("quota") &&
              !Provider.GeminiError(400,"API_KEY_INVALID dummy-key").Contains("dummy-key") &&
              Provider.GeminiError(404,"").Contains("Model"),"Gemini error categories and key privacy");
        foreach(int id in new[]{5,6}){
            var preset=new Provider{Index=id,Model=Provider.Models[id],Url=Provider.Urls[id],Key="fake"};
            preset.Validate();
            Check(preset.Body("test",new byte[]{1,2}).Contains("image_url") &&
                  !preset.Body("test",null).Contains("image_url"),"vision and text requests for "+Provider.Names[id]);
            preset.Key="";
            try{preset.Validate();throw new Exception("Missing key accepted");}catch(ArgumentException){}
        }
        var record=new ChatRecord();
        record.Turns.Add(new[]{"Private question","Answer with unique needle"});
        byte[] sample=new byte[]{5,9,1};
        Check(!Archive.Save(record,plan,sample,false) && !Directory.Exists(Archive.Folder),"history off by default");
        try{
            Archive.Configure(new HistoryOptions{Mode=1,Days=7});
            Check(!Archive.Save(record,plan,sample,true),"incognito skips storage");
            Archive.Save(record,plan,sample,false);
            Check(!File.ReadAllText(record.FilePath).Contains("Private question") &&
                  Archive.Read(record.FilePath).Picture==null,"DPAPI history without image");
            ChatRecord reopened=Archive.Browse(null,plan,card=>{
                card.TopMost=false;card.Opacity=0;card.Location=new Point(-20000,-20000);
                card.Shown+=(s,e)=>{
                    CheckLayout(card);
                    foreach(Control item in card.Controls)if(item is Panel)item.Controls[0].Text="NEEDLE";
                    if(Environment.GetEnvironmentVariable("GLANCE_TEST_RENDER")=="1"){
                        using(var b=new Bitmap(card.Width,card.Height)){
                            card.DrawToBitmap(b,card.ClientRectangle);
                            b.Save("history.png",System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                    Check(FindButton(card,"Continue").Enabled,"search replies");
                    FindButton(card,"Continue").PerformClick();
                };
            });
            Check(reopened.Turns[0][0]=="Private question" && !reopened.Matches(p),"reopen only with original provider");
            using(var app=new Glance(plan)){
                using(var synthetic=new Bitmap(100,100)){
                    app.Review(synthetic,card=>{
                        card.TopMost=false;card.Opacity=0;card.Location=new Point(-20000,-20000);
                        card.Shown+=(s,e)=>{
                            CheckLayout(card);
                            FindButton(card,"Save text").PerformClick();
                            CheckLayout(card);
                            Check(FindButton(card,"Incognito").Visible,"capture privacy control has its own space");
                            card.Close();
                        };
                    });
                }
                app.Review(null,card=>{
                    card.TopMost=false;card.Opacity=0;
                    card.Shown+=(s,e)=>{
                        CheckLayout(card);
                        Check(card.Sidebar && FindButton(card,"Copy answer").Visible,"text-only conversation opens");
                        card.Close();
                    };
                },reopened);
            }
            Archive.Configure(new HistoryOptions{Mode=2,Days=90});
            Archive.Save(record,plan,sample,false);
            Check(Archive.Read(record.FilePath).Picture==Convert.ToBase64String(sample),"optional encrypted crop");
            Archive.Configure(new HistoryOptions{Mode=2,Days=90,Incognito=true});
            Check(!Archive.Save(record,plan,sample,false),"global incognito");
            File.SetLastWriteTimeUtc(record.FilePath,DateTime.UtcNow.AddDays(-91));
            Archive.Prune();
            Check(!File.Exists(record.FilePath),"expire old chat and crop");
        }finally{
            Archive.Clear();
            File.Delete(Path.Combine(Archive.Folder,"preferences.json"));
            Directory.Delete(Archive.Folder);Directory.Delete(themeFolder);
        }
        CheckSettingsLayouts();
        foreach(var monitor in new[]{new Rectangle(0,0,1366,728),new Rectangle(-1920,0,1920,1040),
                                    new Rectangle(0,0,3440,1400),new Rectangle(0,0,3840,2080)}){
            int scale=monitor.Width==3840?2:1;
            var dock=ReplyPanel.Dock(monitor,16*scale,384*scale);
            int opening=ReplyPanel.InitialHeight(dock);
            Check(dock.Width<=384*scale && opening==dock.Width && opening<dock.Height &&
                  dock.Right==monitor.Right-16*scale && monitor.Contains(dock),"square sidebar "+monitor.Width);
        }
        ThemeBook.Current=Palette.Preset(4);
        using(var review=new ReviewCard()){
            review.TopMost=false;
            review.Location=new Point(-20000,-20000);
            int side=review.Px(384);
            review.ResizePanel(new Rectangle(review.Location,new Size(side,side)),true);
            var original=HeaderSample(review);
            // Windows may resize the native client area during a display transition
            // without passing through ResizePanel. Check the newly exposed strip.
            foreach(int extra in new[]{56,12,95,24,0}){
                review.ClientSize=new Size(side,side+review.Px(extra));
                using(var frame=new Bitmap(review.ClientSize.Width,review.ClientSize.Height)){
                    using(var g=Graphics.FromImage(frame))review.PaintBackdrop(g,0,0);
                    for(int y=review.Px(30);y<frame.Height-review.Px(30);y+=7)
                        if(frame.GetPixel(review.Px(12),y).A!=255)
                            throw new Exception("Missing sidebar background after resize");
                    Check(HeaderSample(review)==original,"sidebar backdrop covers client after resize");
                }
            }
        }
        using(var source=new Bitmap(32,32))
        using(var output=new Bitmap(32,32)){
            using(var g=Graphics.FromImage(source))g.Clear(Color.CornflowerBlue);
            using(var g=Graphics.FromImage(output))Selector.DrawSelection(g,source,new Rectangle(5,6,13,16));
            for(int y=6;y<22;y++)for(int x=5;x<18;x++)
                if(output.GetPixel(x,y)!=source.GetPixel(x,y))throw new Exception("Tint inside selection");
            Check(output.GetPixel(0,0)!=source.GetPixel(0,0),"only outside of selection is shaded");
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
                    CheckButtons(card);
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
            CheckInterruption(plan,crop,-1);
            CheckInterruption(plan,crop,2);
            foreach(string name in new[]{"Explain","Read text","Translate","Debug","Send"}){
                string tally=Path.GetTempFileName();
                Environment.SetEnvironmentVariable("GLANCE_TEST_COUNT",tally);
                bool done=false;
                using(var timer=new System.Windows.Forms.Timer{Interval=40}){
                    app.Review(crop, card=>{
                        card.Opacity=0;
                        card.TopMost=false;
                        card.Location=new Point(-20000,-20000);
                        bool followed=false;
                        int frames=0;
                        card.Paint+=(sender,paint)=>{
                            // A transparent child can trigger a small background paint by itself.
                            // Count only a full sidebar repaint spanning the exposed margins.
                            if(card.Sidebar && paint.ClipRectangle.Contains(card.Px(12),card.Px(86)) &&
                                paint.ClipRectangle.Contains(card.Width-card.Px(12),card.Height-card.Px(70)))frames++;
                        };
                        int initialHeight=0,updates=0,resizes=0;
                        Color header=Color.Empty;
                        var start=DateTime.UtcNow;
                        card.Shown+=(s,e)=>{
                            var preview=(OpaquePreview)Array.Find(card.OwnedForms,f=>f is OpaquePreview);
                            if(name=="Explain"){
                                Check(!preview.Visible && card.Sidebar && !FindButton(card,name).Visible,"global action skips preview and sends on selection");
                                Check(frames>0,"shortcut paints full sidebar before waiting");
                                timer.Start();return;
                            }
                            Check(preview!=null && preview.Visible && preview.Opacity==1,"fully opaque preview");
                            var pos=preview.Location;
                            card.Left+=14;
                            Check(preview.Left==pos.X+14,"preview follows card");
                            var btn=FindButton(card,name);
                            if(name=="Read text")CheckButtons(card);
                            if(name=="Read text" && Environment.GetEnvironmentVariable("GLANCE_TEST_RENDER")=="1"){
                                using(var b=new Bitmap(card.Width,card.Height)){
                                    card.DrawToBitmap(b,card.ClientRectangle);
                                    b.Save("preview.png",System.Drawing.Imaging.ImageFormat.Png);
                                }
                            }
                            if(name=="Send")foreach(Control item in card.Controls)
                                if(item is Panel)foreach(Control child in item.Controls)if(child is TextBox)child.Text="test question";
                            btn.PerformClick();
                            btn.PerformClick();
                            Check(!preview.Visible,"preview hides when sending");
                            Check(frames>0,"action paints full sidebar before waiting");
                            var area=Screen.FromControl(card).WorkingArea;
                            Check(card.Sidebar && card.Right==area.Right-card.Px(16) && card.Top==area.Top+card.Px(16),"sidebar anchored right");
                            Check(card.Height==card.Width && card.Width<=card.Px(384),"square before first token");
                            initialHeight=card.Height;
                            if(name=="Debug"){
                                header=HeaderSample(card);
                                card.Resize+=(sender,args2)=>resizes++;
                                foreach(Control child in card.Controls)if(child is RichTextBox)
                                    child.TextChanged+=(sender,args2)=>updates++;
                            }
                            timer.Start();
                        };
                        timer.Tick+=(s,e)=>{
                            done=FindButton(card,"Copy answer").Visible;
                            if(name=="Send"){
                                foreach(Control item in card.Controls)if(item is RichTextBox){
                                    var reply=(RichTextBox)item;
                                    if(!done && reply.Text.EndsWith(" then ") && reply.Rtf.Contains(@"\pict") && !File.Exists(tally+".seen")){
                                        reply.Select(reply.Text.LastIndexOf("First"),5);
                                        Check(reply.SelectionFont.Bold,"live Markdown bold visible before completion");
                                        reply.Select(reply.TextLength,0);
                                        File.WriteAllText(tally+".seen","visible");
                                        Check(true,"live math visible while provider is still writing");
                                    }
                                    if(done)Check(File.Exists(tally+".seen") && reply.Text.EndsWith("mock plan reply") &&
                                        System.Text.RegularExpressions.Regex.Matches(reply.Rtf,@"\\pict").Count==1,
                                        "live math remains exactly once in final reply");
                                }
                            }
                            if(done && name=="Debug"){
                                RichTextBox view=null;
                                foreach(Control child in card.Controls)if(child is RichTextBox)view=(RichTextBox)child;
                                Check(view.Visible && view.Text.EndsWith("mock plan reply") &&
                                      view.Text.Split(new[]{"stream "},StringSplitOptions.None).Length==601,
                                      "batched stream preserves every fragment");
                                Check(updates>0 && updates<100 && resizes<=updates+1,"602 chunks batched into "+updates+" updates and "+resizes+" resizes");
                                Check(header==HeaderSample(card),"stable glass header during growth");
                                int limit=Screen.FromControl(card).WorkingArea.Height-2*card.Px(16);
                                if(card.Height<limit && (DateTime.UtcNow-start).TotalSeconds<5)return;
                                Check(card.Width<=card.Px(384) && card.Height>initialHeight && card.Height==limit,"reply grows to work area and stops");
                                Check(FindButton(card,"Send").Bottom<card.Height,"follow-up stays visible");
                            }
                            if(done && !followed && name=="Explain"){
                                foreach(Control child in card.Controls)if(child is RichTextBox)
                                    Check(child.Visible && child.Text.Contains("mock plan reply"),"streamed text visible");
                                followed=true;
                                foreach(Control item in card.Controls)if(item is Panel)
                                    foreach(Control child in item.Controls)if(child is TextBox)child.Text="More";
                                FindButton(card,"Send").PerformClick();
                                return;
                            }
                            if(done || (DateTime.UtcNow-start).TotalSeconds>8){timer.Stop();card.Close();}
                        };
                    },preset:name=="Explain"?Glance.LoadActions()[0]:null);
                }
                Check(done && File.ReadAllText(tally)==(name=="Explain"?"xx":"x"),"overlay requests "+name);
                Environment.SetEnvironmentVariable("GLANCE_TEST_COUNT",null);
                File.Delete(tally);
                File.Delete(tally+".seen");
            }
        }
        foreach(int preset in new[]{0,4})
        foreach(float scale in new[]{1f,1.25f,1.5f,1.75f,2f}){
            ThemeBook.Current=Palette.Preset(preset);
            using(var test=new Card("Scale",286,scale)){
                test.TopMost=false;
                test.Opacity=0;
                test.Location=new Point(-20000,-20000);
                var hovered=test.Add(new HoverButton{Text="Hover"},24,102,136,38);
                test.ActionButton("Save",272,102,136,true);
                test.Show();
                hovered.Hover();
                CheckButtons(test);
                using(var b=new Bitmap(hovered.Width,hovered.Height)){
                    hovered.DrawToBitmap(b,hovered.ClientRectangle);
                    for(int y=0;y<b.Height;y++){
                        var color=b.GetPixel(b.Width/2,y);
                        if(color.ToArgb()==Card.Sky.ToArgb() || color.ToArgb()==Card.Coral.ToArgb())
                            throw new Exception("Unexpected accent stripe");
                    }
                }
                test.ResizePanel(new Rectangle(test.Location,new Size(test.Px(384),test.Px(384))),true);
                test.Heading.Text="Glance";
                var label=test.LabelAt("",0,21,false,110,34);
                label.TextAlign=ContentAlignment.MiddleRight;
                ReplyPanel.LayoutHeader(test,label);
                foreach(string value in new[]{"Thinking…","Writing…","Complete"}){
                    label.Text=value;
                    var size=TextRenderer.MeasureText(value,label.Font);
                    if(size.Width>label.Width || size.Height>label.Height ||
                       test.Heading.Right>=label.Left || label.Right>=test.CloseButton.Left ||
                       TextRenderer.MeasureText("Glance",test.Heading.Font).Width>test.Heading.Width)
                        throw new Exception("Clipped reply header at scale "+scale);
                }
                Check(true,"status labels clear the title and close button at "+scale);
                test.Close();
            }
        }
        using(var c=new Card("Test",440)){
            var field=c.Field(163);
            Check(c.ClientRectangle.Contains(field.Bounds),"form layout");
        }
    }
}

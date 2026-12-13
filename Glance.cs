using System;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.IO;
using System.Threading;

class Glance : Form {
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    NotifyIcon tray;
    Provider provider;
    Form active;
    bool busy;
    [STAThread] static void Main() {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        using(var mutex=new Mutex(false,@"Local\Glance.ScreenAssistant")) {
            if(!mutex.WaitOne(0)) { MessageBox.Show("Glance is running. Press Ctrl + Shift + Space or click the tray icon."); return; }
            using(var app=new Glance()) Application.Run();
        }
    }
    public Glance() {
        ShowInTaskbar=false;
        var menu=new ContextMenuStrip();
        menu.Items.Add("Capture    Ctrl + Shift + Space",null,(s,e)=>Snip());
        menu.Items.Add("Connection...",null,(s,e)=>Configure());
        menu.Items.Add("Quit Glance",null,(s,e)=>Application.Exit());
        using(var b=new Bitmap(32,32)) {
            using(var g=Graphics.FromImage(b)) {
                g.Clear(Card.Mint);
                g.DrawRectangle(new Pen(Card.Ink,3),6,6,20,20);
                g.FillEllipse(new SolidBrush(Card.Ink),12,12,8,8);
            }
            var h=b.GetHicon();
            tray=new NotifyIcon {Icon=(Icon)Icon.FromHandle(h).Clone(),Text="Glance  |  Ctrl + Shift + Space",ContextMenuStrip=menu,Visible=true};
            DestroyIcon(h);
        }
        tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left) Snip();};
        Application.ApplicationExit+=(s,e)=>{UnregisterHotKey(Handle,1);tray.Dispose();};
        bool registered=RegisterHotKey(Handle,1,0x4006,(uint)Keys.Space);
        try {provider=Provider.Load();} catch {MessageBox.Show("Could not read the saved connection. Please reconnect.");}
        if(!registered) MessageBox.Show("Shortcut in use. Click the Glance tray icon to capture.");
        if(provider==null) BeginInvoke((Action)Configure);
    }
    protected override void WndProc(ref System.Windows.Forms.Message m) {
        if(m.Msg==0x312) { BeginInvoke((Action)Snip); return; }
        base.WndProc(ref m);
    }
    void Configure() {
        if(busy) {if(active!=null)active.Activate();return;}
        busy=true;
        try { EditConnection(); } finally {busy=false;}
    }
    void EditConnection() {
        using(var c=new Card("Connection",440)) {
            c.LabelAt("Choose a vision model",24,16,true);
            c.LabelAt("Provider",24,66);
            var list=c.Add(new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList},24,92,432,30);
            list.Items.AddRange(Provider.Names);
            var urlLabel=c.LabelAt("Chat completions URL",24,137);
            var url=c.Field(163);
            var modelLabel=c.LabelAt("Model ID",24,204);
            var model=c.Field(230);
            var keyLabel=c.LabelAt("API key   /   optional for local models",24,271);
            var key=c.Field(297);
            key.UseSystemPasswordChar=true;
            var plan=c.LabelAt("Uses your ChatGPT plan's Codex allowance.",24,137);
            var login=c.ActionButton("Sign in with ChatGPT",24,178,250,true);
            var help=c.ActionButton("Get Codex CLI",282,178,174,false);
            help.Click+=(s,e)=>System.Diagnostics.Process.Start("https://developers.openai.com/codex/cli/");
            var note=c.Add(new Label{Text="Requires the Codex CLI. No API key is used."},24,232,432,100);
            using(var lifetime=new CancellationTokenSource()){
            c.FormClosing+=(s,e)=>lifetime.Cancel();
            list.SelectedIndexChanged+=(s,e)=>{
                int i=list.SelectedIndex;
                foreach(Control item in new Control[]{urlLabel,url,modelLabel,model,keyLabel,key})item.Visible=i!=4;
                plan.Visible=login.Visible=note.Visible=help.Visible=i==4;
                url.ReadOnly=i!=3;
                url.Text=Provider.Urls[i];model.Text=Provider.Models[i];key.Clear();
            };
            list.SelectedIndex=provider==null?4:provider.Index;
            if(provider!=null) {url.Text=provider.Url; model.Text=provider.Model; key.Text=provider.Key;}
            url.TextChanged+=(s,e)=>key.Clear();
            c.LabelAt("Ctrl + Shift + Space   to capture",24,369);
            var save=c.ActionButton("Save",334,361,122,true);
            login.Click+=async(s,e)=>{
                login.Enabled=list.Enabled=save.Enabled=false;
                note.Text="Complete sign-in in your browser. Waiting up to 3 minutes.";
                try{var message=await ChatPlan.Request(null,null,lifetime.Token);if(!c.IsDisposed)note.Text=message;}
                catch(InvalidOperationException ex){if(!c.IsDisposed)note.Text=ex.Message;}
                catch{if(!c.IsDisposed)note.Text="Sign-in failed or timed out. Check Codex CLI and retry.";}
                finally{if(!c.IsDisposed)login.Enabled=list.Enabled=save.Enabled=true;}
            };
            save.Click+=(s,e)=>{
                var p=new Provider{Index=list.SelectedIndex,Url=url.Text.Trim(),Model=model.Text.Trim(),Key=key.Text.Trim()};
                try {p.Save();provider=p;c.Close();}
                catch(ArgumentException ex){MessageBox.Show(c,ex.Message);}
                catch {MessageBox.Show(c,"Could not save connection settings.");}
            };
            c.AcceptButton=save;
            var previous=active;active=c;c.ShowDialog(previous);active=previous;
            }
        }
    }
    async void Snip() {
        if(busy) {if(active!=null)active.Activate();return;}
        busy=true;
        try {
            bool again;
            do {
                again=false;active=null;
                await System.Threading.Tasks.Task.Delay(180);
                using(var selector=new Selector()) {
                    active=selector;
                    if(selector.ShowDialog()!=DialogResult.OK) return;
                    using(var image=selector.Crop()) {
                        selector.Dispose();
                        active=null;
                        again=Review(image);
                    }
                }
            } while(again);
        } catch(Exception ex) {MessageBox.Show("Capture failed. "+ex.Message);}
        finally {busy=false;active=null;}
    }
    bool Review(Bitmap image) {
        using(var c=new Card("Glance",540))
        using(var cancel=new CancellationTokenSource()) {
            active=c;
            c.LabelAt("Glance",24,14,true);
            var settings=c.ActionButton("Connection",330,15,126,false);
            var target=c.LabelAt("",24,62);
            Action refresh=()=>target.Text=provider==null?"Choose a connection before sending":provider.Index==4?ChatPlan.Name+"   /   Plan limits apply":new Uri(provider.Url).Authority+"   /   "+provider.Model;
            refresh();
            settings.Click+=(s,e)=>{EditConnection();refresh();};
            var preview=c.Add(new PictureBox {Image=image,SizeMode=PictureBoxSizeMode.Zoom},24,94,432,174);
            preview.BackColor=Color.Black;
            c.LabelAt("Ask about this selection",24,282);
            var prompt=c.Field(310);
            prompt.Text="Explain what’s in this screenshot.";
            var answer=c.Add(new TextBox {Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical},24,94,432,337);
            answer.Visible=false;
            string[] labels={"Explain","Read text","Translate","Debug"};
            string[] questions={prompt.Text,
                "Transcribe the visible text exactly, preserving line breaks.",
                "Translate the visible text into English, preserving the layout.",
                "Explain the visible error and suggest a fix."};
            var shortcuts=new Button[labels.Length];
            for(int i=0;i<labels.Length;i++){
                var question=questions[i];
                shortcuts[i]=c.ActionButton(labels[i],24+110*i,344,102,false);
                shortcuts[i].Click+=(s,e)=>{prompt.Text=question;prompt.Focus();prompt.SelectAll();};
            }
            var status=c.LabelAt("Only this crop will be sent.",24,392);
            var retake=c.ActionButton("Retake",24,452,104,false);
            var copy=c.ActionButton("Copy",138,452,104,false);copy.Visible=false;
            var send=c.ActionButton("Send",326,452,130,true);
            retake.Click+=(s,e)=>{c.DialogResult=DialogResult.Retry;};
            copy.Click+=(s,e)=>{try{Clipboard.SetText(answer.Text);copy.Text="Copied";}catch{copy.Text="Retry";}};
            c.FormClosing+=(s,e)=>cancel.Cancel();
            c.Shown+=(s,e)=>{prompt.Focus();prompt.SelectAll();};
            c.AcceptButton=send;
            send.Click+=async(s,e)=>{
                if(answer.Visible){c.Close();return;}
                if(provider==null){EditConnection();refresh();return;}
                if(String.IsNullOrWhiteSpace(prompt.Text)){prompt.Focus();return;}
                send.Enabled=settings.Enabled=retake.Enabled=prompt.Enabled=false;
                foreach(var shortcut in shortcuts)shortcut.Enabled=false;
                status.Text="Waiting for a reply…   Esc to dismiss";
                try {
                    byte[] bytes;
                    using(var stream=new MemoryStream()){image.Save(stream,ImageFormat.Png);bytes=stream.ToArray();}
                    var text=await provider.Ask(prompt.Text,bytes,cancel.Token);
                    if(cancel.IsCancellationRequested)return;
                    status.Visible=false;answer.Text=text;answer.Visible=true;answer.BringToFront();answer.Focus();
                    copy.Visible=true;send.Text="Done";
                } catch(OperationCanceledException){if(!c.IsDisposed)status.Text="Request timed out.";}
                catch(InvalidOperationException ex){if(!c.IsDisposed)status.Text=ex.Message;}
                catch{if(!c.IsDisposed)status.Text="Could not get a reply. Check your connection.";}
                finally {if(!c.IsDisposed){send.Enabled=retake.Enabled=true;settings.Enabled=prompt.Enabled=!answer.Visible;foreach(var shortcut in shortcuts)shortcut.Enabled=!answer.Visible;}}
            };
            return c.ShowDialog()==DialogResult.Retry;
        }
    }
}

class Card : Form {
    public static Color Mint=Color.FromArgb(115,235,191),Ink=Color.FromArgb(21,26,33);
    float scale;
    int Px(int n){return (int)Math.Round(n*scale);}
    public Card(string title,int height) {
        var area=Screen.FromPoint(Cursor.Position).WorkingArea;
        Text=title;TopMost=true;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
        FormBorderStyle=FormBorderStyle.FixedToolWindow;
        AutoScaleMode=AutoScaleMode.None;
        BackColor=Ink;ForeColor=Color.White;
        Location=area.Location;
        using(var g=CreateGraphics())scale=Math.Min(g.DpiX/96f,Math.Min((area.Height-45f)/height,(area.Width-20f)/480));
        ClientSize=new Size(Px(480),Px(height));
        Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
        Font=new Font("Segoe UI",Px(15),FontStyle.Regular,GraphicsUnit.Pixel);
        KeyPreview=true;KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape)Close();};
    }
    public T Add<T>(T v,int x,int y,int w,int h) where T:Control {
        v.BackColor=Color.FromArgb(39,47,58);v.ForeColor=Color.White;
        Controls.Add(v);v.SetBounds(Px(x),Px(y),Px(w),Px(h));return v;
    }
    public Label LabelAt(string text,int x,int y,bool heading=false) {
        var l=Add(new Label{Text=text,AutoEllipsis=true},x,y,(y==369 || y==14)?290:432,heading?42:(y==392?52:26));
        l.BackColor=Ink;l.ForeColor=heading?Mint:Color.FromArgb(190,201,214);
        if(heading)l.Font=new Font("Segoe UI",Px(24),FontStyle.Bold,GraphicsUnit.Pixel);
        return l;
    }
    public TextBox Field(int y) {return Add(new TextBox{BorderStyle=BorderStyle.FixedSingle},24,y,432,32);}
    public Button ActionButton(string text,int x,int y,int w,bool primary) {
        var b=Add(new Button{Text=text,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand},x,y,w,38);
        b.FlatAppearance.BorderSize=0;
        if(primary){b.BackColor=Mint;b.ForeColor=Ink;}
        return b;
    }
}

class Selector : Form {
    Bitmap frame;
    Point anchor;
    Rectangle region;
    bool dragging;
    public Selector(){
        var r=SystemInformation.VirtualScreen;
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None;ShowInTaskbar=false;TopMost=true;DoubleBuffered=true;
        Cursor=Cursors.Cross;Bounds=r;
        frame=new Bitmap(r.Width,r.Height,PixelFormat.Format24bppRgb);
        using(var g=Graphics.FromImage(frame))g.CopyFromScreen(r.Location,Point.Empty,r.Size);
        Shown+=(s,e)=>{Bounds=r;Activate();};
        KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape) Close();};
        MouseDown+=(s,e)=>{
            if(e.Button!=MouseButtons.Left){Close();return;}
            anchor=e.Location;Capture=dragging=true;region=Rectangle.Empty;Invalidate();
        };
        MouseMove+=(s,e)=>{if(dragging){region=Selection(anchor,e.Location,ClientRectangle);Invalidate();}};
        MouseUp+=(s,e)=>{
            if(!dragging)return;
            Capture=dragging=false;region=Selection(anchor,e.Location,ClientRectangle);
            if(region.Width>=3 && region.Height>=3)DialogResult=DialogResult.OK;
            else Invalidate();
        };
    }
    public static Rectangle Selection(Point a,Point b,Rectangle bounds){
        return Rectangle.Intersect(bounds,Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y)));
    }
    public Bitmap Crop(){return frame.Clone(region,frame.PixelFormat);}
    protected override void Dispose(bool disposing){if(disposing && frame!=null){frame.Dispose();frame=null;}base.Dispose(disposing);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.DrawImageUnscaled(frame,0,0);
        using(var shade=new SolidBrush(Color.FromArgb(115,9,17,25)))g.FillRectangle(shade,ClientRectangle);
        if(dragging){
            if(region.Width<1 || region.Height<1)return;
            g.DrawImage(frame,region,region,GraphicsUnit.Pixel);
            using(var pen=new Pen(Card.Mint,2))g.DrawRectangle(pen,region);
        } else {
            var area=RectangleToClient(Screen.FromPoint(Cursor.Position).WorkingArea);
            var box=new Rectangle(area.Left+area.Width/2-165,area.Top+32,330,42);
            using(var bg=new SolidBrush(Card.Ink))g.FillRectangle(bg,box);
            TextRenderer.DrawText(g,"Drag to select    /    Esc to cancel",SystemFonts.MessageBoxFont,box,Card.Mint,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        }
    }
}

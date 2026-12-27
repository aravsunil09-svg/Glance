using System;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.IO;
using System.Threading;

[assembly: System.Reflection.AssemblyVersion("1.4.5.0")]
class Glance : Form {
    readonly ActionKeys actionKeys=new ActionKeys();
    CaptureKey hotkey=new CaptureKey();
    ToolStripItem capture;
    void UpdateShortcut(){
        string key=hotkey.Id==0?"Shortcut unavailable":CaptureKey.Display(hotkey.Current);
        capture.Text="Capture    "+key;tray.Text="Glance "+Application.ProductVersion+"  |  "+key;
    }
    void Shortcut(){
        if(busy && (active==null || active.Text!="Settings"))return;
        var previous=active;
        busy=true;
        using(var c=new Card("Capture shortcut",286)){
            active=c;
            Keys pending=hotkey.Id==0?CaptureKey.Load():hotkey.Current;
            c.LabelAt("Click the shortcut, then press keys or MB4 / MB5.",24,88);
            var record=c.ActionButton(CaptureKey.Display(pending),24,119,432,false);
            var note=c.LabelAt("Mouse buttons also work with Ctrl, Alt or Shift.",24,169,false,432,48);
            var reset=c.ActionButton("Reset default",24,222,150,false);
            var save=c.ActionButton("Save",330,222,126,true);
            Action stop=()=>{c.Recording=null;record.Text=CaptureKey.Display(pending);save.Enabled=true;};
            record.Click+=(s,e)=>{
                record.Text="Press shortcut…";save.Enabled=false;
                c.Recording=key=>{
                    if(key==Keys.Escape){stop();return true;}
                    var code=key&Keys.KeyCode;
                    if(code==Keys.ControlKey || code==Keys.ShiftKey || code==Keys.Menu)return true;
                    if(!CaptureKey.Valid(key)){note.Text="Try Ctrl + Alt + G or a function key from F1 to F11.";return true;}
                    pending=key;stop();note.Text="Click Save to apply this shortcut.";return true;
                };
            };
            reset.Click+=(s,e)=>{pending=CaptureKey.Default;stop();note.Text="Click Save to restore the default.";};
            save.Click+=(s,e)=>{
                if(Array.IndexOf(Bindings.Load(),pending)>=0){note.Text="Already used by an action shortcut.";return;}
                string error=hotkey.Bind(Handle,pending,true);
                if(error!=null){note.Text=error;return;}
                UpdateShortcut();c.Close();
            };
            c.ShowDialog(previous);
        }
        active=previous;busy=previous!=null;
    }
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    NotifyIcon tray;
    Provider provider;
    Form active;
    bool busy;
    [STAThread] static void Main(string[] args) {
        Equations.Initialize();
        bool updated=args.Length==2 && args[0]=="--after-update";
        if(updated && !Updates.WaitForPrevious(args[1]))return;
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        using(var mutex=new Mutex(false,@"Local\Glance.ScreenAssistant")) {
            try{
                if(!mutex.WaitOne(0)){
                    if(!updated)MessageBox.Show("Glance is running. Click the tray icon.");
                    return;
                }
            }catch(AbandonedMutexException){} // Ownership transfers if a previous instance crashed.
            try{
                using(var app=new Glance())Application.Run();
            }finally{mutex.ReleaseMutex();}
        }
    }
    internal Glance(Provider testProvider){provider=testProvider;}
    public Glance() {
        ThemeBook.Load();
        ShowInTaskbar=false;
        var menu=new NightMenu();
        capture=menu.Items.Add("Capture",null,(s,e)=>Snip());
        menu.Items.Add("Capture shortcut...",null,(s,e)=>Shortcut());
        menu.Items.Add("Themes...",null,(s,e)=>EditThemes());
        menu.Items.Add("Chat history...",null,(s,e)=>{
            if(busy)return;
            busy=true;
            try{ResumeChat(Archive.Browse(null,provider));}finally{busy=false;active=null;}
        });
        menu.Items.Add("Settings...",null,(s,e)=>Configure());
        menu.Items.Add("Quit Glance",null,(s,e)=>Application.Exit());
        using(var b=new Bitmap(32,32)) {
            using(var g=Graphics.FromImage(b)) {
                g.Clear(Card.Ink);
                g.DrawRectangle(new Pen(Card.Sky,3),6,6,20,20);
                g.FillEllipse(new SolidBrush(Card.Coral),12,12,8,8);
            }
            var h=b.GetHicon();
            tray=new NotifyIcon {Icon=(Icon)Icon.FromHandle(h).Clone(),Text="Glance  |  Ctrl + Shift + Space",ContextMenuStrip=menu,Visible=true};
            DestroyIcon(h);
        }
        tray.MouseClick+=(s,e)=>TrayClick(e.Button);
        var expiry=new System.Windows.Forms.Timer{Interval=3600000};
        Action prune=()=>{try{Archive.Prune();}catch(IOException){}catch(UnauthorizedAccessException){}};
        prune();expiry.Tick+=(s,e)=>prune();expiry.Start();
        Application.ApplicationExit+=(s,e)=>{expiry.Dispose();hotkey.Stop(Handle);actionKeys.Stop(Handle);SideButtons.Shutdown();tray.Dispose();};
        bool registered=hotkey.Bind(Handle,CaptureKey.Load(),false)==null;UpdateShortcut();
        try {provider=Provider.Load();} catch {MessageBox.Show("Could not read the saved connection. Please reconnect.");}
        if(!registered) MessageBox.Show("Shortcut in use. Click the tray icon to change the shortcut.");
        Updates.Start(tray,()=>!busy);
        string issue=actionKeys.Apply(Handle,Bindings.Load(),false);
        if(issue!=null)tray.ShowBalloonTip(6000,"Action shortcuts inactive",issue+" Open Settings → Action shortcuts.",ToolTipIcon.Warning);
        if(provider==null) BeginInvoke((Action)Welcome);
    }
    protected override void WndProc(ref System.Windows.Forms.Message m) {
        if(m.Msg==0x312){
            int id=m.WParam.ToInt32();
            int slot=actionKeys.Slot(id);
            if(slot>=0 && actionKeys.Record(slot))return;
            if(id==hotkey.Id && actionKeys.Editor!=null && actionKeys.Editor.Recording!=null){
                actionKeys.Editor.Recording(hotkey.Current);return;
            }
            if(slot>=0 || (id!=0 && id==hotkey.Id))RequestCapture(slot);
            return;
        }
        base.WndProc(ref m);
    }
    internal void RequestCapture(int slot){
        var review=active as ReviewCard;
        if(review!=null && review.Visible && review.Enabled){
            if(review.StartAction!=null)review.StartAction(slot);
        }else if(!busy)BeginInvoke((Action)(()=>Snip(slot)));
    }
    internal void TrayClick(MouseButtons button,Action<Card> inspect=null){
        if(button==MouseButtons.Left)Configure(inspect);
    }
    void EditThemes(Card owner=null){
        if(busy && owner==null){if(active!=null)active.Activate();return;}
        var previous=active;
        bool wasBusy=busy;
        busy=true;
        try{
            using(var editor=new ThemeEditor()){
                active=editor;
                editor.ShowDialog(owner);
            }
        }finally{
            active=previous;busy=wasBusy;
            ThemeBook.Current=ThemeBook.Saved.Slots[ThemeBook.Saved.Active];
            if(owner!=null)owner.RefreshTheme();
        }
    }
    void Welcome(){
        busy=true;
        using(var c=new Card("Welcome to Glance",364)){
            active=c;
            c.LabelAt("1    Choose your connection",24,92);
            c.LabelAt("Use your ChatGPT plan, a hosted API or a local model.",24,120,false,430,48);
            c.LabelAt("2    Capture with "+(hotkey.Id==0?"the tray menu":CaptureKey.Display(hotkey.Current)),24,171);
            c.LabelAt("Drag to select. Review the crop before sharing.",24,199);
            c.LabelAt("3    Click an action to send, then ask follow-ups.",24,245);
            c.ActionButton("Set up Glance",24,300,432,true).Click+=(s,e)=>c.DialogResult=DialogResult.OK;
            try{if(c.ShowDialog()==DialogResult.OK){active=null;EditConnection();}}
            finally{active=null;busy=false;}
        }
    }
    static string ActionsPath {get{return Path.Combine(Path.GetDirectoryName(Provider.FileName),"actions.json");}}
    internal static string[][] LoadActions(bool reset=false){
        if(!reset && File.Exists(ActionsPath)){
            try{
                var items=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<string[][]>(File.ReadAllText(ActionsPath));
                if(items!=null && items.Length==4 && Array.TrueForAll(items,x=>x!=null && (x.Length==2 || x.Length==3) && !String.IsNullOrWhiteSpace(x[0]) && !String.IsNullOrWhiteSpace(x[1]))){
                    for(int i=0;i<4;i++){
                        int icon=items[i].Length==3?ActionIcon.Index(items[i][2],i):i;
                        items[i]=new[]{items[i][0],items[i][1],ActionIcon.All[icon].Name};
                    }
                    return items;
                }
            }catch(Exception){}
        }
            string[] labels={"Explain","Read text","Translate","Debug"};
            string[] questions={"Explain what’s in this screenshot.",
                "Transcribe the visible text exactly, preserving line breaks.",
                "Translate the visible text into English, preserving the layout.",
                "Explain the visible error and suggest a fix."};
        var result=new string[4][];
        for(int i=0;i<4;i++)result[i]=new[]{labels[i],questions[i],ActionIcon.All[i].Name};
        return result;
    }
    internal void EditActions(Card owner,Action<Card> inspect=null){
        var draft=LoadActions();
        using(var c=new Card("Quick actions",568)){
            var name=c.Field(205,432,"Button label");
            name.MaxLength=10;
            var question=c.Field(278,432,"What should Glance ask?");
            question.Multiline=true;question.AcceptsReturn=true;question.WordWrap=true;
            question.Parent.Height=c.Px(82);
            question.SetBounds(c.Px(11),c.Px(8),c.Px(410),c.Px(66));
            c.Caption("Button label",name.Parent);
            var note=c.Caption("Prompt",question.Parent);
            int current=0;
            var tabs=new GlassButton[4];
            var icons=new GlassButton[ActionIcon.All.Length];
            Label chosen=null;
            Action render=()=>{
                for(int i=0;i<4;i++){
                    tabs[i].Text=draft[i][0];
                    tabs[i].Symbol=ActionIcon.Index(draft[i][2],i);
                    tabs[i].AccessibleName="Action "+(i+1)+" "+draft[i][0];
                    tabs[i].Primary=i==current;
                    tabs[i].Invalidate();
                }
                chosen.Text="Icon    /    "+draft[current][2];
                for(int i=0;i<icons.Length;i++){
                    icons[i].Primary=i==tabs[current].Symbol;
                    icons[i].Accent=current;
                    icons[i].Invalidate();
                }
            };
            Action<int> show=i=>{
                current=i;
                name.Text=draft[i][0];question.Text=draft[i][1];
                note.Text="Prompt";render();
            };
            for(int i=0;i<4;i++){
                int index=i;
                tabs[i]=c.ActionButton("",24+i*110,92,102,false,i);
                tabs[i].Accent=i;
                tabs[i].Click+=(s,e)=>show(index);
            }
            for(int i=0;i<icons.Length;i++){
                int index=i;
                var button=c.ActionButton(ActionIcon.All[i].Name,24+i%6*74,400+i/6*51,62,false,i);
                button.Height=c.Px(43);button.IconOnly=true;
                button.Click+=(s,e)=>{draft[current][2]=ActionIcon.All[index].Name;render();};
                icons[i]=button;
            }
            chosen=c.Caption("",icons[0],432);
            name.TextChanged+=(s,e)=>{draft[current][0]=name.Text.Trim();render();};
            question.TextChanged+=(s,e)=>draft[current][1]=question.Text.Trim();
            show(0);
            c.ActionButton("Reset all",24,508,130,false).Click+=(s,e)=>{draft=LoadActions(true);show(0);};
            c.ActionButton("Save actions",290,508,166,true).Click+=(s,e)=>{
                for(int i=0;i<4;i++)if(draft[i][0]=="" || draft[i][1]==""){show(i);note.Text="Fill in both fields.";return;}
                try{
                    Directory.CreateDirectory(Path.GetDirectoryName(ActionsPath));
                    File.WriteAllText(ActionsPath,new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(draft));
                    c.Close();
                }catch{note.Text="Could not save actions.";}
            };
            if(inspect!=null)inspect(c);
            c.ShowDialog(owner);
        }
    }
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    void Configure(){Configure(null);}
    void Configure(Action<Card> inspect) {
        if(busy) {if(active!=null)active.Activate();return;}
        busy=true;
        try { EditConnection(inspect); } finally {busy=false;}
    }
    void ResumeChat(ChatRecord record){
        if(record==null)return;
        try{
            using(var stream=record.Picture==null?null:new MemoryStream(Convert.FromBase64String(record.Picture)))
            using(var crop=stream==null?null:new Bitmap(stream)){
                if(Review(crop,null,record))BeginInvoke((Action)Snip);
            }
        }catch(Exception){MessageBox.Show("Could not reopen the saved conversation.");}
    }
    internal void EditConnection(Action<Card> inspect=null,float? renderScale=null) {
        ChatRecord reopen=null;
        using(var choices=new NightMenu())
        using(var c=new Card("Settings",602,renderScale)) {
            var list=c.ActionButton("",24,0,432,false,-3);
            c.FormRow("Provider",list);
            list.AccessibleName="Provider";
            int selected=provider==null?4:provider.Index;
            var url=c.Field(0);
            var urlLabel=c.FormRow("Chat completions URL",url.Parent,list);
            var model=c.Field(0);
            var modelLabel=c.FormRow("Model ID",model.Parent,url.Parent);
            var key=c.Field(0);
            var keyLabel=c.FormRow("API key   /   optional for local models",key.Parent,model.Parent);
            key.UseSystemPasswordChar=true;
            var plan=c.LabelAt("Uses your ChatGPT plan's Codex allowance.",24,165);
            var login=c.ActionButton("Sign in with ChatGPT",24,198,250,true);
            var help=c.ActionButton("Get Codex CLI",282,198,174,false);
            help.Click+=(s,e)=>System.Diagnostics.Process.Start("https://developers.openai.com/codex/cli/");
            var note=c.LabelAt("Uses the Codex desktop app or CLI. No API key is used.",24,254,false,432,56);
            var keyInfo=c.LabelAt("",24,324,false,432);
            keyInfo.Font=new Font("Consolas",c.Px(14),GraphicsUnit.Pixel);
            keyInfo.Tag="accent";keyInfo.ForeColor=Palette.Visible(Card.Sky,Card.Ink);
            Action refreshKey=()=>keyInfo.Text="CAPTURE   /   "+(hotkey.Id!=0?CaptureKey.Display(hotkey.Current):"Unavailable");
            refreshKey();
            using(var lifetime=new CancellationTokenSource()){
            c.FormClosing+=(s,e)=>lifetime.Cancel();
            var check=c.ActionButton("Check model",295,487,161,false);
            c.ActionButton("Action shortcuts",24,539,159,false).Click+=(s,e)=>Bindings.Edit(c,CaptureKey.Load(),actionKeys,Handle);
            var updates=c.ActionButton("Updates",192,539,102,false);
            int delay=ReplyDismissal.Load();
            var closeDelay=c.ActionButton("",303,539,153,false);
            Action showDelay=()=>closeDelay.Text="Auto-close   "+(delay==0?"Off":delay+"s");
            showDelay();
            closeDelay.Click+=(s,e)=>{
                var options=ReplyDismissal.Options;
                delay=options[(Array.IndexOf(options,delay)+1)%options.Length];
                showDelay();
            };
            c.ActionButton("Math log",24,487,119,false).Click+=(s,e)=>MathLog.Open(c);
            var chats=c.ActionButton("Chat history",152,487,304,false);
            Action<int> select=i=>{
                check.Visible=i==5;
                chats.Width=c.Px(i==5?134:304);
                selected=i;
                list.Text=Provider.Names[i];
                foreach(Control item in new Control[]{urlLabel,url.Parent,modelLabel,model.Parent,keyLabel,key.Parent})item.Visible=i!=4;
                keyInfo.Visible=plan.Visible=login.Visible=note.Visible=help.Visible=i==4;
                keyLabel.Text=i==5?"Gemini API key   /   Google AI Studio":i==6?"Claude API key   /   Anthropic Console":"API key   /   optional for local models";
                url.ReadOnly=i!=3;
                url.Text=Provider.Urls[i];model.Text=Provider.Models[i];key.Clear();
            };
            choices.Font=c.Font;
            for(int i=0;i<Provider.Names.Length;i++){
                int index=i;
                var item=choices.Items.Add(Provider.Names[i],null,(s,e)=>{if(index!=selected)select(index);});
                item.AutoSize=false;item.Size=new Size(list.Width-2,c.Px(34));
            }
            list.Click+=(s,e)=>choices.Show(list,0,list.Height);
            select(selected);
            if(provider!=null) {url.Text=provider.Url; model.Text=provider.Model; key.Text=provider.Key;}
            url.TextChanged+=(s,e)=>key.Clear();
            var changeKey=c.ActionButton("Capture shortcut",24,381,168,false);
            var themes=c.ActionButton("Themes",201,381,117,false);
            themes.Click+=(s,e)=>EditThemes(c);
            changeKey.Click+=(s,e)=>{Shortcut();refreshKey();};
            var save=c.ActionButton("Save",334,381,122,true);
            c.ActionButton("Quick actions",24,435,168,false).Click+=(s,e)=>EditActions(c);
            check.Click+=async(s,e)=>{
                if(selected!=5)return;
                check.Text="Checking…";
                check.Enabled=list.Enabled=model.Enabled=key.Enabled=save.Enabled=false;
                string result;
                try{result=await Provider.CheckGemini(model.Text.Trim(),key.Text.Trim(),lifetime.Token);}
                catch(ArgumentException ex){result=ex.Message;}
                catch{result="Could not reach the Gemini API. Check your network and try again.";}
                if(lifetime.IsCancellationRequested || c.IsDisposed)return;
                check.Text="Check model";
                check.Enabled=list.Enabled=model.Enabled=key.Enabled=save.Enabled=true;
                MessageBox.Show(c,result,"Gemini model check");
            };
            chats.Click+=(s,e)=>{
                var saved=Archive.Browse(c,provider);
                if(saved!=null){reopen=saved;c.Close();}
            };
            bool enabled=Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\"+RunKey,"Glance",null)!=null;
            bool startup=enabled;
            // A manual update can close clean tray settings. Never discard a capture or edits.
            bool fromTray=active==null;
            int initialProvider=selected;
            string initialUrl=url.Text,initialModel=model.Text,initialKey=key.Text;
            updates.Click+=(s,e)=>Updates.Settings(c,()=>fromTray && save.Enabled && startup==enabled && delay==ReplyDismissal.Load() &&
                selected==initialProvider && url.Text==initialUrl && model.Text==initialModel && key.Text==initialKey);
            var boot=c.ActionButton("",201,435,255,false);
            Action showBoot=()=>boot.Text="Launch at sign-in   /   "+(startup?"On":"Off");
            showBoot();
            boot.Click+=(s,e)=>{startup=!startup;showBoot();};
            login.Click+=async(s,e)=>{
                login.Enabled=list.Enabled=save.Enabled=false;
                note.Text="Complete sign-in in your browser. Waiting up to 3 minutes.";
                try{var message=await ChatPlan.Request(null,null,lifetime.Token);if(!c.IsDisposed)note.Text=message;}
                catch(InvalidOperationException ex){if(!c.IsDisposed)note.Text=ex.Message;}
                catch{if(!c.IsDisposed)note.Text="Sign-in failed or timed out. Check Codex CLI and retry.";}
                finally{if(!c.IsDisposed)login.Enabled=list.Enabled=save.Enabled=true;}
            };
            save.Click+=(s,e)=>{
                var p=new Provider{Index=selected,Url=url.Text.Trim(),Model=model.Text.Trim(),Key=key.Text.Trim()};
                try {
                    p.Validate();
                    if(startup!=enabled){
                        using(var run=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey)){
                            if(startup)run.SetValue("Glance","\""+Application.ExecutablePath+"\"");
                            else run.DeleteValue("Glance",false);
                        }
                        enabled=startup;
                    }
                    ReplyDismissal.Save(delay);
                    p.Save();provider=p;c.Close();
                }
                catch(ArgumentException ex){MessageBox.Show(c,ex.Message);}
                catch {MessageBox.Show(c,"Could not save connection settings.");}
            };
            c.AcceptButton=save;
            if(inspect!=null)inspect(c);
            var previous=active;active=c;c.ShowDialog(previous);active=previous;
            }
        }
        if(reopen!=null){
            if(active!=null)active.Close();
            BeginInvoke((Action)(()=>{
                if(busy)return;
                busy=true;
                try{ResumeChat(reopen);}finally{busy=false;active=null;}
            }));
        }
    }
    void Snip(){Snip(-1);}
    internal virtual async void Snip(int slot) {
        if(busy) {if(active!=null)active.Activate();return;}
        busy=true;
        try {
            if(slot>=0 && provider==null){EditConnection();if(provider==null)return;}
            var preset=slot<0?null:LoadActions()[slot];
            bool again;
            do {
                again=false;active=null;
                await System.Threading.Tasks.Task.Delay(180);
                using(var selector=new Selector(preset==null?null:preset[0])) {
                    active=selector;
                    if(selector.ShowDialog()!=DialogResult.OK) return;
                    using(var image=selector.Crop()) {
                        selector.Dispose();
                        active=null;
                        again=Review(image,preset:preset);
                    }
                }
            } while(again);
        } catch(Exception ex) {MessageBox.Show("Capture failed. "+ex.Message);}
        finally {busy=false;active=null;}
    }
    internal bool Review(Bitmap image,Action<Card> inspect=null,ChatRecord reopened=null,string[] preset=null) {
        using(var c=new ReviewCard())
        using(var cancel=new CancellationTokenSource()) {
            active=c;
            var settings=c.ActionButton("Settings",372,18,38,false,-2);
            var record=reopened??new ChatRecord();
            var preferences=Archive.Options();
            bool incognito=preferences.Incognito;
            var privacy=c.ActionButton("",225,18,138,false);
            c.TitleBefore(privacy);
            Action showPrivacy=()=>{
                preferences=Archive.Options();
                if(preferences.Incognito)incognito=true;
                privacy.Visible=preferences.Mode!=0 || incognito;
                privacy.Enabled=!preferences.Incognito;
                privacy.Text=incognito?"Incognito":preferences.Mode==2?"Save + crop":"Save text";
            };
            showPrivacy();
            privacy.Click+=(s,e)=>{incognito=!incognito;showPrivacy();};
            var target=c.LabelAt("",24,91,false,262,24);
            Action refresh=()=>target.Text=provider==null?"Choose a connection in Settings":provider.Index==4?ChatPlan.Name:new Uri(provider.Url).Authority+"   /   "+provider.Model;
            refresh();
            var preview=c.Add(new PictureBox {Image=image,SizeMode=PictureBoxSizeMode.Zoom},24,121,432,130);
            preview.BackColor=Color.FromArgb(7,12,33);
            using(var path=Card.Round(0,0,preview.Width,preview.Height,c.Px(6)))preview.Region=new Region(path);
            new OpaquePreview(c,preview);
            var caption=c.LabelAt(ThemeBook.Current.Liquid?"Quick actions":"QUICK ACTIONS",24,265,false,210);
            caption.Tag="accent";caption.ForeColor=Palette.Visible(Card.Sky,Card.Ink);
            caption.Font=new Font(ThemeBook.Current.Liquid?"Segoe UI Semibold":"Consolas",c.Px(14),FontStyle.Bold,GraphicsUnit.Pixel);
            var hint=c.LabelAt("Sends immediately",241,265,false,215);
            hint.TextAlign=ContentAlignment.TopRight;
            var size=c.LabelAt(image==null?"Text only":image.Width+" × "+image.Height+" px",294,91,false,162);
            size.Font=new Font("Consolas",c.Px(14),GraphicsUnit.Pixel);size.TextAlign=ContentAlignment.TopRight;
            var prompt=c.Field(380,334,"Ask a custom question");
            var send=c.ActionButton("Send",366,380,90,true);
            var status=c.LabelAt("Esc to dismiss",24,441,false,312,57);
            var retake=c.ActionButton("Retake",349,437,107,false);
            var copy=c.ActionButton("Copy answer",24,437,148,true);copy.Visible=false;
            var answer=c.Add(new RichTextBox {Multiline=true,ReadOnly=true,DetectUrls=false,BorderStyle=BorderStyle.None,
                WordWrap=true,ScrollBars=RichTextBoxScrollBars.Vertical,Font=new Font("Segoe UI",c.Px(16),GraphicsUnit.Pixel)},24,121,432,246);
            answer.Visible=false;
            using(var dismissal=new ReplyDismissal(c,prompt,answer))
            using(var panel=new ReplyPanel(c,answer,prompt,send,copy,retake,target)){
            var actions=LoadActions();
            var history=new System.Collections.Generic.List<string[]>(record.Turns);
            if(history.Count>6)history.RemoveRange(0,history.Count-6);
            string last="";
            var shortcuts=new GlassButton[4];
            bool pending=false;
            Action<string,string> submit=async(question,action)=>{
                if(pending)return;
                if(provider==null){EditConnection();c.RefreshTheme();refresh();if(provider==null)return;}
                if(String.IsNullOrWhiteSpace(question)){prompt.Focus();return;}
                dismissal.Cancel();
                pending=true;
                send.Enabled=settings.Enabled=retake.Enabled=prompt.Enabled=false;
                foreach(var shortcut in shortcuts)shortcut.Enabled=false;
                status.Visible=copy.Visible=false;
                settings.Visible=privacy.Visible=false;
                foreach(var shortcut in shortcuts)shortcut.Visible=false;
                preview.Visible=size.Visible=hint.Visible=caption.Visible=false;
                panel.Open();
                string previous=answer.Rtf;
                answer.Select(answer.TextLength,0);
                answer.SelectionColor=Palette.Visible(Card.Sky,Card.Surface);
                answer.SelectedText=(history.Count==0?"":"\n\n")+question+"\n\n";
                answer.SelectionColor=Palette.TextOn(Card.Surface);
                answer.ScrollToCaret();
                if(history.Count==0)panel.Present();
                int responseStart=answer.TextLength;
                bool started=false;
                try {
                    byte[] bytes=null;
                    if(image!=null)using(var stream=new MemoryStream()){image.Save(stream,ImageFormat.Png);bytes=stream.ToArray();}
                    var text=await provider.Ask(question,bytes,cancel.Token,history,chunk=>{
                        if(c.IsDisposed || cancel.IsCancellationRequested)return;
                        if(!started){panel.Status("Writing…");started=true;}
                        panel.QueueText(chunk);
                    },attempt=>{
                        if(!c.IsDisposed && !cancel.IsCancellationRequested)panel.Status("Retry "+attempt+"/2");
                    });
                    if(cancel.IsCancellationRequested)return;
                    last=text;
                    history.Add(new[]{question,text});
                    record.Turns.Add(new[]{question,text});
                    if(history.Count>6)history.RemoveAt(0);
                    panel.Status(incognito?"Incognito":"Complete");
                    panel.Format(responseStart,text);
                    ((QuestionField)prompt).Hint="Ask a follow-up";
                    prompt.Clear();copy.Text="Copy answer";copy.Visible=true;
                    if(!incognito && preferences.Enabled){
                        try{Archive.Save(record,provider,bytes,false);}
                        catch(Exception){panel.Status("Not saved");return;}
                    }
                    dismissal.Arm(ReplyDismissal.Load());
                } catch(Exception ex){
                    if(!c.IsDisposed && !cancel.IsCancellationRequested){
                        string error=ex is OperationCanceledException?"Request timed out.":ex is InvalidOperationException?ex.Message:"Request failed. Check your connection.";
                        panel.Discard();
                        if(history.Count==0){
                            answer.Clear();panel.Restore();settings.Visible=true;showPrivacy();
                            foreach(var shortcut in shortcuts)shortcut.Visible=true;
                            preview.Visible=size.Visible=hint.Visible=caption.Visible=status.Visible=true;
                            status.Text=error;
                            c.Refresh();
                        }else{answer.Rtf=previous;panel.Status("Retry");copy.Visible=true;MessageBox.Show(c,error);}
                    }
                } finally {
                    pending=false;
                    if(!c.IsDisposed && !cancel.IsCancellationRequested){
                        send.Enabled=retake.Enabled=prompt.Enabled=true;settings.Enabled=!answer.Visible;
                        foreach(var shortcut in shortcuts)shortcut.Enabled=!answer.Visible;
                        prompt.Focus();
                    }
                }
            };
            for(int i=0;i<4;i++){
                int index=i;
                shortcuts[i]=c.ActionButton(actions[i][0],24+110*i,292,102,false,ActionIcon.Index(actions[i][2],i));
                shortcuts[i].Accent=i;
                shortcuts[i].Click+=(s,e)=>submit(actions[index][1],actions[index][0]);
            }
            // A null slot means normal dismissal. -1 requests the capture chooser.
            int? nextSlot=null;
            c.StartAction=next=>{
                // During generation the disabled field still holds the submitted question.
                if(nextSlot.HasValue || (!pending && prompt.TextLength!=0))return;
                nextSlot=next;
                dismissal.Cancel();
                panel.Discard();
                cancel.Cancel();
                c.DialogResult=DialogResult.Cancel;
            };
            var bindings=Bindings.Load();
            Action localButtons=()=>SideButtons.Watch(c.Handle,new[]{bindings[4],bindings[5]});
            c.Shown+=(s,e)=>localButtons();
            c.Recording=key=>{
                int i=Array.IndexOf(bindings,key);
                if(i<4 || pending)return false;
                if(i==4 && retake.Visible)retake.PerformClick();
                else if(i==5 && copy.Visible)copy.PerformClick();
                else return false;
                return true;
            };
            settings.Click+=(s,e)=>{EditConnection();bindings=Bindings.Load();if(c.IsDisposed || !c.Visible)return;localButtons();showPrivacy();c.RefreshTheme();refresh();actions=LoadActions();for(int i=0;i<4;i++){
                    shortcuts[i].Text=actions[i][0];
                    shortcuts[i].Symbol=ActionIcon.Index(actions[i][2],i);shortcuts[i].Invalidate();
                }};
            retake.Click+=(s,e)=>{c.DialogResult=DialogResult.Retry;};
            copy.Click+=(s,e)=>{try{Clipboard.SetText(last);copy.Text="Copied";}catch{copy.Text="Retry";}};
            c.FormClosing+=(s,e)=>cancel.Cancel();
            if(preset!=null && image!=null && reopened==null){
                // Prepare the sidebar before the form becomes visible, avoiding a preview flash.
                c.Load+=(s,e)=>{
                    settings.Visible=privacy.Visible=preview.Visible=size.Visible=hint.Visible=caption.Visible=status.Visible=false;
                    foreach(var shortcut in shortcuts)shortcut.Visible=false;
                    panel.Open();
                };
            }
            c.Shown+=(s,e)=>{
                if(preset!=null && image!=null && reopened==null)submit(preset[1],preset[0]);
                else if(reopened!=null){
                    settings.Visible=privacy.Visible=preview.Visible=size.Visible=hint.Visible=caption.Visible=status.Visible=false;
                    foreach(var shortcut in shortcuts)shortcut.Visible=false;
                    panel.Open();
                    panel.Status(incognito?"Incognito":image==null?"Text only":"With crop");
                    foreach(var turn in record.Turns){
                        answer.SelectionColor=Palette.Visible(Card.Sky,Card.Surface);
                        answer.SelectedText=(answer.TextLength==0?"":"\n\n")+turn[0]+"\n\n";
                        panel.Format(answer.TextLength,turn[1]);
                    }
                    last=history[history.Count-1][1];
                    copy.Visible=true;
                    panel.Present();
                    ((QuestionField)prompt).Hint="Ask a follow-up";
                }
                prompt.Focus();
            };
            c.AcceptButton=send;
            send.Click+=(s,e)=>submit(prompt.Text.Trim(),"Custom");
            if(inspect!=null)inspect(c);
            bool retry=c.ShowDialog()==DialogResult.Retry;
            // Let the modal review unwind and release its crop before opening the selector.
            if(nextSlot.HasValue)BeginInvoke((Action)(()=>Snip(nextSlot.Value)));
            return retry;
            }
        }
    }
}
class Selector : Form {
    Bitmap frame;
    Point anchor;
    Rectangle region;
    bool dragging;
    readonly string instruction;
    public Selector(string label=null){
        instruction=label==null?"Drag to select    /    Esc to cancel":label+"   /   Drag to send   /   Esc to cancel";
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
    internal static void DrawSelection(Graphics g,Bitmap frame,Rectangle region){
        g.DrawImageUnscaled(frame,0,0);
        var saved=g.Save();
        bool selected=region.Width>0 && region.Height>0;
        if(selected)g.ExcludeClip(region);
        using(var shade=new SolidBrush(Color.FromArgb(133,Card.Ink)))
            g.FillRectangle(shade,0,0,frame.Width,frame.Height);
        if(selected){
            region.Inflate(1,1);
            using(var pen=new Pen(Card.Sky,2))g.DrawRectangle(pen,region);
        }
        g.Restore(saved);
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        DrawSelection(g,frame,dragging?region:Rectangle.Empty);
        if(!dragging){
            var area=RectangleToClient(Screen.FromPoint(Cursor.Position).WorkingArea);
            var box=new Rectangle(area.Left+area.Width/2-210,area.Top+32,420,42);
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using(var bg=new SolidBrush(Color.FromArgb(243,Card.Surface)))
            using(var edge=new Pen(Card.Sky))
            using(var shape=Card.Round(box.X,box.Y,box.Width,box.Height,20)){
                g.FillPath(bg,shape);g.DrawPath(edge,shape);
            }
            TextRenderer.DrawText(g,instruction,SystemFonts.MessageBoxFont,box,Palette.Visible(Card.Sky,Card.Surface),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        }
    }
}

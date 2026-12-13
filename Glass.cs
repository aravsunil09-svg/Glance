using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.IO;

class NightMenu : ContextMenuStrip {
    class Theme : ToolStripProfessionalRenderer {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){e.Graphics.Clear(Card.Ink);}
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
            using(var b=new SolidBrush(e.Item.Selected?Card.Surface:Card.Ink))
                e.Graphics.FillRectangle(b,new Rectangle(Point.Empty,e.Item.Size));
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
            using(var p=new Pen(Card.Surface))e.Graphics.DrawRectangle(p,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
            e.TextColor=e.Item.Selected?Card.Sky:Color.White;
            base.OnRenderItemText(e);
        }
    }
    public NightMenu(){Renderer=new Theme();ShowImageMargin=false;BackColor=Card.Ink;ForeColor=Color.White;}
}

class GlassButton : Button {
    internal bool Primary;
    internal int Symbol=-1;
    bool over,pressed;
    public GlassButton(){
        FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;
        BackColor=Card.Surface;FlatAppearance.MouseOverBackColor=Card.Surface;
        FlatAppearance.MouseDownBackColor=Card.Surface;
        SetStyle(ControlStyles.UserPaint|ControlStyles.Opaque|ControlStyles.AllPaintingInWmPaint|
            ControlStyles.ResizeRedraw|ControlStyles.OptimizedDoubleBuffer,true);
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);over=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);over=pressed=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);pressed=true;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){pressed=false;Invalidate();base.OnMouseUp(e);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        bool glow=Enabled&&(over||Focused && ShowFocusCues);
        bool light=Primary&&Enabled;
        Color fill=light?(glow?Color.FromArgb(255,175,157):Card.Coral):
            (glow?Color.FromArgb(39,57,104):Card.Surface);
        if(pressed && Enabled)fill=light?Color.FromArgb(238,118,121):Color.FromArgb(47,67,121);
        var host=Parent as Card;
        if(host!=null)host.PaintFace(g,this,fill);
        else g.Clear(fill);
        Color fg=Enabled?(light?Card.Ink:Color.FromArgb(228,235,255)):Card.Muted;
        var area=ClientRectangle;
        if(Symbol==-4){
            // Both strokes share the exact pixel center, independent of font metrics.
            float x=(Width-1)*.5f,y=(Height-1)*.5f,unit=Math.Min(Width,Height)/38f;
            float d=5*unit;
            using(var pen=new Pen(fg,1.8f*unit){StartCap=LineCap.Round,EndCap=LineCap.Round}){
                g.DrawLine(pen,x-d,y-d,x+d,y+d);
                g.DrawLine(pen,x-d,y+d,x+d,y-d);
            }
            return;
        }
        if(Symbol==-3){
            using(var p=new Pen(Card.Sky,1.6f)){
                int x=Width-(int)(Font.Size*1.4f), y=Height/2, d=(int)(Font.Size*.33f);
                g.DrawLines(p,new Point[]{new Point(x-d,y-2),new Point(x,y+2),new Point(x+d,y-2)});
            }
            area.X+=(int)Font.Size;
            TextRenderer.DrawText(g,Text,Font,area,fg,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            return;
        }
        if(Symbol==-2){
            var state=g.Save();
            g.TranslateTransform(Width*.5f,Height*.5f);
            g.ScaleTransform(Font.Size/15,Font.Size/15);
            using(var p=new Pen(fg,1.7f){StartCap=LineCap.Round,EndCap=LineCap.Round}){
                for(int i=-1;i<=1;i++){
                    int x=i==0?4:-4;
                    g.DrawLine(p,-9,i*6,x-2,i*6);
                    g.DrawLine(p,x+2,i*6,9,i*6);
                    g.DrawEllipse(p,x-2,i*6-2,4,4);
                }
            }
            g.Restore(state);
            return;
        }
        if(Symbol>=0){
            var state=g.Save();
            g.TranslateTransform(Width*.5f,Height*.33f);
            g.ScaleTransform(Font.Size/15,Font.Size/15);
            Icon(g,Symbol,Enabled?Card.Accents[Symbol]:Card.Muted);
            g.Restore(state);
            area.Y=Height/2;area.Height=Height*2/5;
        }
        if(pressed)area.Offset(0,1);
        TextRenderer.DrawText(g,Text,Font,area,fg,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
    }
    internal static void Icon(Graphics g,int id,Color color){
        using(var p=new Pen(color,1.8f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
            if(id==0){
                g.DrawPolygon(p,new Point[]{new Point(-2,-10),new Point(1,-3),new Point(8,0),new Point(1,3),new Point(-2,10),new Point(-5,3),new Point(-11,0),new Point(-5,-3)});
                g.DrawLine(p,8,-10,8,-6);g.DrawLine(p,6,-8,10,-8);
            } else if(id==1 || id==4){
                for(int i=0;i<4;i++){g.DrawLine(p,-10,-5,-10,-10);g.DrawLine(p,-10,-10,-5,-10);g.RotateTransform(90);}
                if(id==1){g.DrawLine(p,-5,-4,5,-4);g.DrawLine(p,0,-4,0,5);g.DrawLine(p,-3,5,3,5);}
                else {g.DrawEllipse(p,-4,-4,8,8);g.DrawLine(p,0,-1,0,1);}
            } else if(id==2){
                g.DrawLine(p,-11,-6,2,-6);g.DrawLine(p,-5,-10,-5,-6);
                g.DrawBezier(p,0,-6,-1,0,-5,4,-11,6);g.DrawLine(p,-8,-3,-3,2);
                g.DrawLine(p,0,9,5,-3);g.DrawLine(p,5,-3,10,9);g.DrawLine(p,2,5,8,5);
            } else {
                g.DrawEllipse(p,-6,-6,12,15);g.DrawLine(p,-5,-1,5,-1);g.DrawLine(p,0,0,0,8);
                foreach(int x in new[]{-1,1}){
                    g.DrawLine(p,2*x,-6,5*x,-10);
                    for(int y=-1;y<=1;y++)g.DrawLine(p,6*x,2+y*4,10*x,2+y*7);
                }
            }
        }
    }
}

class QuestionField : TextBox {
    internal string Hint;
    protected override void WndProc(ref Message m){
        base.WndProc(ref m);
        if((m.Msg==0xF || m.Msg==0x318) && TextLength==0 && Hint!=null && IsHandleCreated){
            using(var g=m.Msg==0x318 && m.WParam!=IntPtr.Zero?Graphics.FromHdc(m.WParam):CreateGraphics()){
                TextRenderer.DrawText(g,Hint,Font,ClientRectangle,Card.Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            }
        }
    }
    protected override void OnTextChanged(EventArgs e){base.OnTextChanged(e);Invalidate();}
}

class Card : Form {
    public static readonly Color Sky=Color.FromArgb(104,209,255),Ink=Color.FromArgb(12,18,47),
        Coral=Color.FromArgb(255,144,136),Muted=Color.FromArgb(162,179,215),Surface=Color.FromArgb(25,36,74);
    public static readonly Color[] Accents={Coral,Sky,Color.FromArgb(195,174,255),Color.FromArgb(111,225,202)};
    readonly ToolTip tips=new ToolTip();
    readonly float scale;
    public int Px(int n){return Math.Max(1,(int)Math.Round(n*scale));}
    public Func<Keys,bool> Recording;
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
    public static GraphicsPath Round(float x,float y,float w,float h,float radius){
        float d=Math.Min(radius*2,Math.Min(w,h));
        var path=new GraphicsPath();
        path.AddArc(x,y,d,d,180,90);path.AddArc(x+w-d,y,d,d,270,90);
        path.AddArc(x+w-d,y+h-d,d,d,0,90);path.AddArc(x,y+h-d,d,d,90,90);
        path.CloseFigure();return path;
    }
    public Card(string title,int height,float? renderScale=null) {
        var area=Screen.FromPoint(Cursor.Position).WorkingArea;
        Text=title;TopMost=true;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
        FormBorderStyle=FormBorderStyle.None;DoubleBuffered=true;
        AutoScaleMode=AutoScaleMode.None;BackColor=Ink;ForeColor=Color.White;
        Location=area.Location;
        using(var g=CreateGraphics())scale=renderScale??Math.Min(g.DpiX/96f,Math.Min((area.Height-35f)/height,(area.Width-20f)/480));
        ClientSize=new Size(Px(480),Px(height));
        Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
        Font=new Font("Segoe UI",Px(15),FontStyle.Regular,GraphicsUnit.Pixel);
        using(var shape=Round(0,0,Width,Height,Px(11))) Region=new Region(shape);
        Opacity=.96;
        var heading=LabelAt(title,54,20,true);heading.MouseDown+=DragHeader;
        MouseDown+=DragHeader;
        var close=ActionButton("Close",419,18,38,false,-4);
        close.AccessibleName="Close";tips.SetToolTip(close,"Close (Esc)");
        close.Click+=(s,e)=>Close();
    }
    void DragHeader(object sender,MouseEventArgs e){
        if(e.Button!=MouseButtons.Left || sender==this && e.Y>Px(64))return;
        ReleaseCapture();SendMessage(Handle,0xA1,(IntPtr)2,IntPtr.Zero);
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
        if(Recording!=null && Recording(keyData))return true;
        if(keyData==Keys.Escape){Close();return true;}
        return base.ProcessCmdKey(ref msg,keyData);
    }
    // A single sky across the title bar, in logical pixels.
    void PaintSky(Graphics g){
        using(var brush=new LinearGradientBrush(new Rectangle(0,0,480,76),Ink,Surface,90f)){
            brush.InterpolationColors=new ColorBlend{
                Colors=new[]{Color.FromArgb(9,17,49),Color.FromArgb(19,58,111),Color.FromArgb(91,90,151),
                    Color.FromArgb(250,124,135),Color.FromArgb(37,37,81)},
                Positions=new[]{0f,.44f,.65f,.83f,1f}};
            g.FillRectangle(brush,0,0,480,76);
        }
        var stars=new Random(32);
        for(int i=0;i<105;i++){
            float x=stars.Next(480),y=stars.Next(47);
            float d=stars.Next(6,17)*.08f;
            using(var point=new SolidBrush(Color.FromArgb(stars.Next(60,215),195,225,255)))
                g.FillEllipse(point,x,y,d,d);
        }
        using(var glow=new GraphicsPath()){
            glow.AddEllipse(169,18,172,86);
            using(var b=new PathGradientBrush(glow)){
                b.CenterColor=Color.FromArgb(244,255,191,153);
                b.SurroundColors=new[]{Color.FromArgb(0,253,78,110)};
                g.FillPath(b,glow);
            }
        }
        using(var haze=new SolidBrush(Color.FromArgb(92,255,134,142)))g.FillEllipse(haze,219,54,70,5);
        using(var sun=new SolidBrush(Color.FromArgb(255,237,204)))g.FillEllipse(sun,246,51,18,18);
        using(var haze=new Pen(Color.FromArgb(102,251,186,181),.7f)){
            g.DrawLine(haze,188,54,235,54);g.DrawLine(haze,257,49,279,49);
            g.DrawLine(haze,215,52,232,52);g.DrawLine(haze,270,56,347,56);
        }
        using(var glint=new Pen(Color.FromArgb(163,119,224,255),.8f)){
            g.DrawLine(glint,231,21,277,21);g.DrawLine(glint,256,22,293,30);g.DrawLine(glint,254,13,254,30);
            g.FillEllipse(Brushes.White,252.5f,19.5f,3,3);
        }
        Ridge(g,Color.FromArgb(75,65,111),new[]{0,37,135,47,161,42,191,56,211,52,235,61,263,65,294,53,309,55,366,29,480,53});
        Ridge(g,Color.FromArgb(35,40,83),new[]{0,51,125,26,161,35,187,51,207,53,229,64,260,68,292,60,327,35,338,39,366,24,423,42,480,27});
        Ridge(g,Ink,new[]{0,41,113,33,148,51,171,48,194,60,240,71,271,70,313,56,323,58,367,41,411,51,480,32});
        using(var shade=new LinearGradientBrush(new Rectangle(0,0,480,76),Ink,Ink,0f)){
            shade.InterpolationColors=new ColorBlend{Colors=new[]{Ink,Color.FromArgb(221,Ink),Color.FromArgb(0,Ink),Color.FromArgb(0,Ink),Color.FromArgb(215,Ink),Ink},
                Positions=new[]{0f,.24f,.45f,.57f,.81f,1f}};
            g.FillRectangle(shade,0,0,480,76);
        }
    }
    static void Ridge(Graphics g,Color color,int[] xy){
        var pts=new Point[xy.Length/2+2];
        for(int i=0;i<xy.Length;i+=2)pts[i/2]=new Point(xy[i],xy[i+1]);
        pts[pts.Length-2]=new Point(480,77);pts[pts.Length-1]=new Point(0,77);
        using(var b=new SolidBrush(color))g.FillPolygon(b,pts);
    }
    Bitmap backdrop;
    protected override void Dispose(bool disposing){
        if(disposing)tips.Dispose();
        if(disposing && backdrop!=null){backdrop.Dispose();backdrop=null;}
        base.Dispose(disposing);
    }
    protected override void OnPaintBackground(PaintEventArgs e){
        PaintBackdrop(e.Graphics,0,0);
    }
    // Paint each rectangular child on its actual slice of the cached background.
    // A native Region would quantize the curved edges to whole pixels.
    internal void PaintFace(Graphics g,Control child,Color fill){
        PaintBackdrop(g,child.Left,child.Top);
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.PixelOffsetMode=PixelOffsetMode.Half;
        using(var bg=new SolidBrush(fill))
        using(var face=Round(0,0,child.Width,child.Height,Px(10)))g.FillPath(bg,face);
        g.Restore(state);
    }
    internal void PaintBackdrop(Graphics target,int left,int top){
        if(scale<=0 || Width<2 || Height<2){target.Clear(Ink);return;}
        if(backdrop==null){
            backdrop=new Bitmap(Width,Height);
            using(var g=Graphics.FromImage(backdrop)){
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.Clear(Ink);
                g.ScaleTransform(scale,scale);
                var sky=g.Save();
                g.SetClip(new Rectangle(0,0,480,76));
                PaintSky(g);
                g.Restore(sky);
                using(var line=new Pen(Color.FromArgb(45,57,98)))g.DrawLine(line,22,76,458,76);
                g.TranslateTransform(34,37);
                GlassButton.Icon(g,4,Coral);
                g.ResetTransform();
                using(var border=Round(.5f,.5f,Width-1.5f,Height-1.5f,Px(11)))
                using(var pen=new Pen(Color.FromArgb(61,78,128)))g.DrawPath(pen,border);
            }
        }
        target.DrawImageUnscaled(backdrop,-left,-top);
    }
    public T Add<T>(T v,int x,int y,int w,int h) where T:Control {
        if(v is Label)v.BackColor=Color.Transparent;
        else v.BackColor=Surface;
        v.ForeColor=Color.White;
        Controls.Add(v);v.SetBounds(Px(x),Px(y),Px(w),Px(h));return v;
    }
    public Label LabelAt(string text,int x,int y,bool heading=false,int w=432,int h=26) {
        var l=Add(new Label{Text=text,AutoEllipsis=true,UseMnemonic=false},x,y,heading?222:w,heading?36:h);
        l.ForeColor=heading?Color.White:Muted;
        if(heading)l.Font=new Font("Consolas",Px(23),FontStyle.Bold,GraphicsUnit.Pixel);
        return l;
    }
    public TextBox Field(int y,int width=432,string hint=null) {
        var panel=Add(new Panel(),24,y,width,36);
        panel.Paint+=(s,e)=>PaintFace(e.Graphics,panel,panel.ContainsFocus?Color.FromArgb(32,46,87):Surface);
        var field=new QuestionField{Hint=hint,BorderStyle=BorderStyle.None,BackColor=Surface,ForeColor=Color.White,Font=Font};
        panel.Controls.Add(field);field.SetBounds(Px(11),(panel.Height-field.PreferredHeight)/2,panel.Width-Px(22),field.PreferredHeight);
        panel.Click+=(s,e)=>field.Focus();
        field.GotFocus+=(s,e)=>{field.BackColor=Color.FromArgb(32,46,87);panel.Invalidate();};
        field.LostFocus+=(s,e)=>{field.BackColor=Surface;panel.Invalidate();};
        return field;
    }
    public GlassButton ActionButton(string text,int x,int y,int w,bool primary,int icon=-1) {
        var button=Add(new GlassButton{Text=text,Primary=primary,Symbol=icon},x,y,w,icon>=0?72:38);
        if(icon==-2){button.AccessibleName=text;tips.SetToolTip(button,text);}
        return button;
    }
}

class CaptureKey {
    public const Keys Default=Keys.Control|Keys.Shift|Keys.Space;
    public Keys Current=Default;
    public int Id;
    static string FileName {get{return Path.Combine(Path.GetDirectoryName(Provider.FileName),"shortcut.txt");}}
    public static bool Valid(Keys key){
        var k=key&Keys.KeyCode;
        if((key&~(Keys.Control|Keys.Alt|Keys.Shift|Keys.KeyCode))!=0)return false;
        if(k>=Keys.F1 && k<=Keys.F11)return true;
        return (key&Keys.Modifiers)!=0 && ((k>=Keys.A && k<=Keys.Z) || (k>=Keys.D0 && k<=Keys.D9)
            || k==Keys.Space || k==Keys.PrintScreen || (k>=Keys.NumPad0 && k<=Keys.NumPad9));
    }
    public static string Display(Keys key){
        return new KeysConverter().ConvertToString(key).Replace("+"," + ");
    }
    public static Keys Load(){
        int value;
        try{if(int.TryParse(File.ReadAllText(FileName),out value)&&Valid((Keys)value))return (Keys)value;}
        catch(IOException){}catch(UnauthorizedAccessException){}
        return Default;
    }
    public static uint Mods(Keys k){
        return (uint)(0x4000 | ((k&Keys.Control)!=0?2:0) | ((k&Keys.Shift)!=0?4:0) | ((k&Keys.Alt)!=0?1:0));
    }
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    public void Stop(IntPtr window){if(Id!=0)UnregisterHotKey(window,Id);Id=0;}
    public string Bind(IntPtr window,Keys key,bool save){
        if(!Valid(key))return "Use Ctrl, Shift or Alt with a letter, digit or Space, or use F1–F11.";
        if(key==Current && Id!=0)return null;
        int next=Id==1?2:1;
        if(!RegisterHotKey(window,next,Mods(key),(uint)(key&Keys.KeyCode)))
            return "Already in use. Try another shortcut.";
        if(save){
            try{Directory.CreateDirectory(Path.GetDirectoryName(FileName));File.WriteAllText(FileName,((int)key).ToString());}
            catch{UnregisterHotKey(window,next);return "Could not save your shortcut.";}
        }
        Stop(window);Id=next;Current=key;return null;
    }
}

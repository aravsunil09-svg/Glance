using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.IO;

class GlassButton : Button {
    internal bool Primary;
    internal int Symbol=-1;
    bool over,pressed;
    public GlassButton(){
        FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;
        BackColor=Color.Transparent;FlatAppearance.MouseOverBackColor=Color.Transparent;
        FlatAppearance.MouseDownBackColor=Color.Transparent;
        SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);over=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);over=pressed=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);pressed=true;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){pressed=false;Invalidate();base.OnMouseUp(e);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        bool glow=Enabled&&(over||Focused && ShowFocusCues);
        var light=Primary&&Enabled;
        var tint=glow?Color.FromArgb(41,110,125):Color.FromArgb(25,65,80);
        using(var shape=Card.Round(1,1,Width-3,Height-3,Font.Size*.76f))
        using(var brush=new LinearGradientBrush(ClientRectangle,
            light?(glow?Color.White:Card.Mint):tint,
            light?Color.FromArgb(83,212,235):Color.FromArgb(13,43,62),36f))
        using(var edge=new Pen(glow?Card.Mint:Color.FromArgb(95,108,201,208),glow?2:1)){
            g.FillPath(brush,shape);g.DrawPath(edge,shape);
        }
        Color fg=Enabled?(light?Card.Ink:Color.FromArgb(231,251,255)):Card.Muted;
        var area=ClientRectangle;
        if(Symbol>=0){
            var state=g.Save();
            g.TranslateTransform(Width*.5f,Height*.32f);
            g.ScaleTransform(Font.Size/15,Font.Size/15);
            Icon(g,Symbol,Enabled?Card.Mint:Card.Muted);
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
    public static readonly Color Mint=Color.FromArgb(108,255,217),Ink=Color.FromArgb(6,23,37),
        Muted=Color.FromArgb(169,205,218),Surface=Color.FromArgb(12,40,56);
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
    public Card(string title,int height) {
        var area=Screen.FromPoint(Cursor.Position).WorkingArea;
        Text=title;TopMost=true;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
        FormBorderStyle=FormBorderStyle.None;DoubleBuffered=true;
        AutoScaleMode=AutoScaleMode.None;BackColor=Ink;ForeColor=Color.White;
        Location=area.Location;
        using(var g=CreateGraphics())scale=Math.Min(g.DpiX/96f,Math.Min((area.Height-35f)/height,(area.Width-20f)/480));
        ClientSize=new Size(Px(480),Px(height));
        Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
        Font=new Font("Segoe UI",Px(15),FontStyle.Regular,GraphicsUnit.Pixel);
        using(var shape=Round(0,0,Width,Height,Px(23))) Region=new Region(shape);
        Opacity=.90;
        var heading=LabelAt(title,60,18,true);heading.MouseDown+=DragHeader;
        MouseDown+=DragHeader;
        var close=ActionButton("×",419,15,38,false);
        close.AccessibleName="Close";close.Font=new Font(Font.FontFamily,Px(21),GraphicsUnit.Pixel);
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
    protected override void OnPaintBackground(PaintEventArgs e){
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var b=new LinearGradientBrush(ClientRectangle,Color.FromArgb(12,73,83),Color.FromArgb(6,18,37),55f)){
            b.InterpolationColors=new ColorBlend{Colors=new[]{Color.FromArgb(12,76,85),Ink,Color.FromArgb(11,36,61)},Positions=new[]{0f,.56f,1f}};
            g.FillRectangle(b,ClientRectangle);
        }
        using(var border=Round(1,1,Width-3,Height-3,Px(22)))
        using(var pen=new Pen(Color.FromArgb(130,100,230,227),1.5f))g.DrawPath(pen,border);
        var state=g.Save();
        g.TranslateTransform(Px(36),Px(34));g.ScaleTransform(scale*1.12f,scale*1.12f);
        GlassButton.Icon(g,4,Mint);g.Restore(state);
    }
    public T Add<T>(T v,int x,int y,int w,int h) where T:Control {
        if(v is Label || v is GlassButton)v.BackColor=Color.Transparent;
        else v.BackColor=Surface;
        v.ForeColor=Color.White;
        Controls.Add(v);v.SetBounds(Px(x),Px(y),Px(w),Px(h));return v;
    }
    public Label LabelAt(string text,int x,int y,bool heading=false,int w=432,int h=26) {
        var l=Add(new Label{Text=text,AutoEllipsis=true,UseMnemonic=false},x,y,heading?222:w,heading?36:h);
        l.ForeColor=heading?Color.White:Muted;
        if(heading)l.Font=new Font("Segoe UI Semibold",Px(23),FontStyle.Regular,GraphicsUnit.Pixel);
        return l;
    }
    public TextBox Field(int y,int width=432,string hint=null) {
        var panel=Add(new Panel(),24,y,width,36);
        using(var p=Round(0,0,panel.Width,panel.Height,Px(9)))panel.Region=new Region(p);
        var field=new QuestionField{Hint=hint,BorderStyle=BorderStyle.None,BackColor=Surface,ForeColor=Color.White,Font=Font};
        panel.Controls.Add(field);field.SetBounds(Px(11),(panel.Height-field.PreferredHeight)/2,panel.Width-Px(22),field.PreferredHeight);
        panel.Click+=(s,e)=>field.Focus();
        if(hint!=null){
            field.GotFocus+=(s,e)=>panel.Invalidate();
            field.LostFocus+=(s,e)=>panel.Invalidate();
            panel.Paint+=(s,e)=>{
                if(!field.Focused)return;
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                using(var pen=new Pen(Color.FromArgb(150,108,255,217)))
                using(var shape=Round(1,1,panel.Width-3,panel.Height-3,Px(9)))e.Graphics.DrawPath(pen,shape);
            };
        }
        return field;
    }
    public GlassButton ActionButton(string text,int x,int y,int w,bool primary,int icon=-1) {
        return Add(new GlassButton{Text=text,Primary=primary,Symbol=icon},x,y,w,icon>=0?78:38);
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

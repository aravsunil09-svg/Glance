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
            e.TextColor=e.Item.Selected?Palette.Visible(Card.Sky,Card.Surface):Palette.TextOn(Card.Ink);
            base.OnRenderItemText(e);
        }
    }
    public NightMenu(){Renderer=new Theme();ShowImageMargin=false;BackColor=Card.Ink;ForeColor=Color.White;}
}

// Shared with GTK. Three numbers describe a circle, longer arrays are polylines.
public sealed class ActionIcon {
    public string Name {get;set;}
    public int[][] Paths {get;set;}
    public static readonly ActionIcon[] All=Read();
    static ActionIcon[] Read(){
        using(var reader=new StreamReader(typeof(ActionIcon).Assembly.GetManifestResourceStream("icons.json")))
            return new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<ActionIcon[]>(reader.ReadToEnd());
    }
    public static int Index(string name,int fallback){
        int i=Array.FindIndex(All,x=>x.Name==name);
        return i<0?fallback:i;
    }
    public void Draw(Graphics g,Color color){
        using(var p=new Pen(color,1.8f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
            foreach(var path in Paths){
                if(path.Length==3){
                    int r=path[2];g.DrawEllipse(p,path[0]-r,path[1]-r,2*r,2*r);
                }else{
                    var points=new Point[path.Length/2];
                    for(int i=0;i<points.Length;i++)points[i]=new Point(path[i*2],path[i*2+1]);
                    g.DrawLines(p,points);
                }
            }
        }
    }
}

class GlassButton : Button {
    internal bool Primary;
    internal Color Swatch {get;set;}
    internal int Symbol=-1,Accent=-1;
    internal bool IconOnly;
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
        Color fill=Swatch.IsEmpty?(light?Card.Coral:Card.Surface):Swatch;
        if(glow || pressed)fill=Palette.Mix(fill,Palette.TextOn(fill),pressed?.20:.09);
        var host=Parent as Card;
        if(host!=null)host.PaintFace(g,this,fill);
        else g.Clear(fill);
        if(!ThemeBook.Current.Liquid && fill.ToArgb()==Card.Ink.ToArgb()){
            using(var pen=new Pen(Color.FromArgb(72,Palette.TextOn(fill))))
            using(var path=Card.Round(1,1,Width-3,Height-3,host==null?9:host.Px(9)))g.DrawPath(pen,path);
        }
        Color fg=Palette.TextOn(fill);
        if(!Enabled)fg=Palette.Mix(fg,fill,.4);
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
            using(var p=new Pen(Palette.Visible(Card.Sky,fill),1.6f)){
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
            g.TranslateTransform(Width*.5f,Height*(IconOnly?.5f:.33f));
            g.ScaleTransform(Font.Size/15,Font.Size/15);
            int accent=Accent<0?Symbol%4:Accent;
            ActionIcon.All[Symbol].Draw(g,Enabled && !Primary?Palette.Visible(Card.Accents[accent],fill):fg);
            g.Restore(state);
            if(IconOnly)return;
            area.Y=Height/2;area.Height=Height*2/5;
        }
        if(pressed)area.Offset(0,1);
        TextRenderer.DrawText(g,Text,Font,area,fg,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
    }
    internal static void Logo(Graphics g,Color color){
        using(var p=new Pen(color,1.8f){StartCap=LineCap.Round,EndCap=LineCap.Round}){
            for(int i=0;i<4;i++){g.DrawLine(p,-10,-5,-10,-10);g.DrawLine(p,-10,-10,-5,-10);g.RotateTransform(90);}
            g.DrawEllipse(p,-4,-4,8,8);g.DrawLine(p,0,-1,0,1);
        }
    }
}

class QuestionField : TextBox {
    internal string Hint;
    protected override void WndProc(ref Message m){
        base.WndProc(ref m);
        if((m.Msg==0xF || m.Msg==0x318) && TextLength==0 && Hint!=null && IsHandleCreated){
            using(var g=m.Msg==0x318 && m.WParam!=IntPtr.Zero?Graphics.FromHdc(m.WParam):CreateGraphics()){
                TextRenderer.DrawText(g,Hint,Font,ClientRectangle,Palette.Mix(Palette.TextOn(BackColor),BackColor,.28),TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            }
        }
    }
    protected override void OnTextChanged(EventArgs e){base.OnTextChanged(e);Invalidate();}
}

// WinForms applies Form.Opacity to every child control. Keep the image on
// a separate owned surface, leaving the rest of the card at theme opacity.
sealed class OpaquePreview : Form {
    readonly PictureBox slot;
    protected override bool ShowWithoutActivation {get{return true;}}
    protected override CreateParams CreateParams {
        get{
            var cp=base.CreateParams;
            cp.ExStyle|=0x08000000 | 0x80; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            return cp;
        }
    }
    public OpaquePreview(Card card,PictureBox slot){
        this.slot=slot;
        FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None;
        BackColor=slot.BackColor;
        Controls.Add(new PictureBox{Dock=DockStyle.Fill,Image=slot.Image,SizeMode=slot.SizeMode,BackColor=slot.BackColor});
        Region=slot.Region.Clone();
        Owner=card;
        card.Shown+=Sync;
        card.LocationChanged+=Sync;
        card.VisibleChanged+=Sync;
        slot.VisibleChanged+=Sync;
    }
    void Sync(object sender,EventArgs e){
        if(IsDisposed || Disposing || Owner==null)return;
        if(!slot.Visible || !Owner.Visible){Hide();return;}
        Bounds=slot.RectangleToScreen(slot.ClientRectangle);
        if(!Visible)Show();
    }
}

// The translucent form already double-buffers its own backdrop. Leave child
// painting to WinForms so a second compositor cannot defer the parent frame.
sealed class ReviewCard : Card {
    internal Action<int> StartAction;
    public ReviewCard():base("Glance",502){}
}

class Card : Form {
    public static Color Ink {get{return ThemeBook.Current[0];}}
    public static Color Surface {get{return ThemeBook.Current[1];}}
    public static Color Coral {get{return ThemeBook.Current[2];}}
    public static Color Sky {get{return ThemeBook.Current[3];}}
    public static Color Muted {get{return Palette.Mix(Palette.TextOn(Ink),Ink,.29);}}
    public static Color FocusFill {get{return Palette.Mix(Surface,Palette.TextOn(Surface),.055);}}
    public static Color[] Accents {get{return new[]{Coral,Sky,ThemeBook.Current[4],ThemeBook.Current[5]};}}
    bool liquid;
    internal readonly GlassButton CloseButton;
    internal readonly Label Heading;
    internal bool Sidebar;
    internal void ResizePanel(Rectangle bounds,bool sidebar){
        if(Bounds==bounds && Sidebar==sidebar)return;
        bool growing=Sidebar && sidebar && bounds.Width==Width && bounds.Height>Height;
        int oldHeight=Height;
        Sidebar=sidebar;
        if(backdrop!=null){backdrop.Dispose();backdrop=null;}
        Bounds=bounds;
        ShapeWindow();
        CloseButton.Left=Width-Px(61);
        if(growing){
            int top=Math.Max(0,oldHeight-Px(137));
            Invalidate(new Rectangle(0,top,Width,Height-top));
        }else Invalidate(true);
    }
    readonly Font glassTitle,regularTitle;
    void ShapeWindow(){
        liquid=ThemeBook.Current.Liquid;
        using(var shape=Round(0,0,Width,Height,Px(liquid?25:11)))Region=new Region(shape);
    }
    public void RefreshTheme(){
        if(liquid!=ThemeBook.Current.Liquid)ShapeWindow();
        if(backdrop!=null){backdrop.Dispose();backdrop=null;}
        BackColor=Ink;Opacity=ThemeBook.Current.Opacity/100.0;
        foreach(Control child in Controls){
            if(child is Label){
                if(child.Tag as string=="heading")child.Font=liquid?glassTitle:regularTitle;
                if(child.Tag as string=="accent" && child.Text.IndexOf("Quick actions",StringComparison.OrdinalIgnoreCase)==0)
                    child.Text=liquid?"Quick actions":"QUICK ACTIONS";
                child.ForeColor=child.Tag as string=="accent"?Palette.Visible(Sky,Ink):
                    child.Tag as string=="heading"?Palette.TextOn(Ink):Muted;
            }else if(child is Panel || child is TextBox || child is GlassButton){
                child.BackColor=Surface;child.ForeColor=Palette.TextOn(Surface);
                foreach(Control field in child.Controls){
                    field.BackColor=field.Focused?FocusFill:Surface;
                    field.ForeColor=Palette.TextOn(field.BackColor);
                }
            }
        }
        Invalidate(true);
    }
    readonly ToolTip tips=new ToolTip();
    readonly float scale;
    int Edge(int n){return (int)Math.Round(n*scale);}
    public int Px(int n){return Math.Max(1,Edge(n));}
    Func<Keys,bool> recording;
    public Func<Keys,bool> Recording {
        get{return recording;}
        set{
            recording=value;
            if(this is ReviewCard)return;
            if(value!=null)SideButtons.Watch(Handle,null);
            else if(IsHandleCreated)SideButtons.Forget(Handle);
        }
    }
    protected override void OnHandleDestroyed(EventArgs e){
        SideButtons.Forget(Handle);
        base.OnHandleDestroyed(e);
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==SideButtons.LocalMessage){
            if(recording!=null && Enabled && Visible)recording((Keys)m.WParam.ToInt32());
            return;
        }
        base.WndProc(ref m);
    }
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
        // Simulated DPI follows the same work-area constraints as a real display.
        // Otherwise Windows clamps just the form, leaving children off the bottom.
        using(var g=CreateGraphics()){
            float requested=renderScale??g.DpiX/96f;
            scale=Math.Min(requested,Math.Min((area.Height-35f)/height,(area.Width-20f)/480));
        }
        ClientSize=new Size(Px(480),Px(height));
        Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
        Font=new Font("Segoe UI",Px(15),FontStyle.Regular,GraphicsUnit.Pixel);
        regularTitle=new Font("Consolas",Px(23),FontStyle.Bold,GraphicsUnit.Pixel);
        glassTitle=new Font("Segoe UI Semibold",Px(22),GraphicsUnit.Pixel);
        ShapeWindow();
        Opacity=ThemeBook.Current.Opacity/100.0;
        Heading=LabelAt(title,54,20,true);Heading.MouseDown+=DragHeader;
        MouseDown+=DragHeader;
        var close=CloseButton=ActionButton("Close",419,18,38,false,-4);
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
                Colors=new[]{Ink,Palette.Mix(Ink,Sky,.34),Palette.Mix(Sky,Coral,.52),
                    Coral,Surface},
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
                b.SurroundColors=new[]{Color.FromArgb(0,Coral)};
                g.FillPath(b,glow);
            }
        }
        using(var haze=new SolidBrush(Color.FromArgb(92,Coral)))g.FillEllipse(haze,219,54,70,5);
        using(var sun=new SolidBrush(Color.FromArgb(255,237,204)))g.FillEllipse(sun,246,51,18,18);
        using(var haze=new Pen(Color.FromArgb(102,251,186,181),.7f)){
            g.DrawLine(haze,188,54,235,54);g.DrawLine(haze,257,49,279,49);
            g.DrawLine(haze,215,52,232,52);g.DrawLine(haze,270,56,347,56);
        }
        using(var glint=new Pen(Color.FromArgb(163,119,224,255),.8f)){
            g.DrawLine(glint,231,21,277,21);g.DrawLine(glint,256,22,293,30);g.DrawLine(glint,254,13,254,30);
            g.FillEllipse(Brushes.White,252.5f,19.5f,3,3);
        }
        Ridge(g,Palette.Mix(Surface,Coral,.25),new[]{0,37,135,47,161,42,191,56,211,52,235,61,263,65,294,53,309,55,366,29,480,53});
        Ridge(g,Palette.Mix(Ink,Surface,.85),new[]{0,51,125,26,161,35,187,51,207,53,229,64,260,68,292,60,327,35,338,39,366,24,423,42,480,27});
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
    // Light is drawn into the cached panel. No extra desktop capture is needed.
    static void Wash(Graphics g,RectangleF bounds,Color tint){
        using(var path=new GraphicsPath()){
            path.AddEllipse(bounds);
            using(var b=new PathGradientBrush(path)){
                b.CenterColor=tint;
                b.SurroundColors=new[]{Color.FromArgb(0,tint)};
                b.SetSigmaBellShape(1f);
                g.FillPath(b,path);
            }
        }
    }
    Rectangle TintBounds {
        get{return Sidebar?new Rectangle(0,0,Width,Math.Max(Px(800),Width)):ClientRectangle;}
    }
    void GlassBackground(Graphics g){
        // Keep the highlights anchored while the lower edge extends.
        int w=Width,h=TintBounds.Height;
        using(var baseTint=new LinearGradientBrush(TintBounds,Palette.Mix(Ink,Sky,.09),Ink,60f))
        {
            baseTint.WrapMode=WrapMode.TileFlipXY;
            g.FillRectangle(baseTint,ClientRectangle);
        }
        Wash(g,new RectangleF(-w*.55f,-h*.47f,w*1.37f,h*.99f),Color.FromArgb(64,Coral));
        Wash(g,new RectangleF(w*.40f,h*.28f,w*1.28f,h*1.3f),Color.FromArgb(55,ThemeBook.Current[4]));
        Wash(g,new RectangleF(-w*.4f,h*.58f,w*.93f,h*.8f),Color.FromArgb(27,ThemeBook.Current[5]));
    }
    static void Rim(Graphics g,GraphicsPath path,Rectangle box,float thickness){
        using(var reflection=new LinearGradientBrush(box,Color.White,Color.White,57f)){
            reflection.InterpolationColors=new ColorBlend{
                Colors=new[]{Color.FromArgb(168,Color.White),Color.FromArgb(42,Color.White),
                    Color.FromArgb(16,Color.White),Color.FromArgb(85,Color.White)},
                Positions=new[]{0f,.28f,.7f,1f}};
            using(var pen=new Pen(reflection,thickness))g.DrawPath(pen,path);
        }
    }
    void GlassFace(Graphics g,Control child,Color fill){
        var btn=child as GlassButton;
        bool solid=btn==null || btn.Primary || !btn.Swatch.IsEmpty;
        float radius=Px(btn!=null && btn.Symbol>=0?21:18);
        int w=child.Width,h=child.Height;
        using(var face=Round(1,1,w-2,h-2,radius))
        using(var tint=new SolidBrush(Color.FromArgb(solid?255:143,fill))){
            g.FillPath(tint,face);
            if(btn!=null && btn.Swatch.IsEmpty){
                using(var light=new LinearGradientBrush(child.ClientRectangle,Color.White,Color.Transparent,90f)){
                    light.InterpolationColors=new ColorBlend{
                        Colors=new[]{Color.FromArgb(45,Color.White),Color.FromArgb(10,Color.White),
                            Color.FromArgb(0,Color.White),Color.FromArgb(10,Color.White)},
                        Positions=new[]{0f,.23f,.76f,1f}};
                    g.FillPath(light,face);
                }
            }
            Rim(g,face,child.ClientRectangle,Math.Max(1f,scale));
        }
    }
    Bitmap backdrop;
    protected override void Dispose(bool disposing){
        if(disposing){tips.Dispose();if(glassTitle!=null)glassTitle.Dispose();if(regularTitle!=null)regularTitle.Dispose();}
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
        if(liquid)GlassFace(g,child,fill);
        else using(var bg=new SolidBrush(fill))
            using(var face=Round(0,0,child.Width,child.Height,Px(10)))g.FillPath(bg,face);
        g.Restore(state);
    }
    internal void PaintBackdrop(Graphics target,int left,int top){
        if(scale<=0 || ClientSize.Width<2 || ClientSize.Height<2){target.Clear(Ink);return;}
        // Bounds changes can trigger paints synchronously, before the final
        // client size is known. Never reuse an intermediate-sized backdrop.
        if(backdrop==null || backdrop.Size!=ClientSize){
            if(backdrop!=null)backdrop.Dispose();
            backdrop=new Bitmap(ClientSize.Width,ClientSize.Height);
            using(var g=Graphics.FromImage(backdrop)){
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.Clear(Ink);
                if(liquid)GlassBackground(g);
                if(Sidebar){
                    using(var face=Round(Px(22),Px(119),Width-Px(44),Height-Px(237),Px(12)))
                    using(var fill=new SolidBrush(Surface))g.FillPath(fill,face);
                }
                g.ScaleTransform(scale,scale);
                var sky=g.Save();
                g.SetClip(new Rectangle(0,0,480,76));
                if(!Sidebar && ThemeBook.Current.Skyline)PaintSky(g);
                g.Restore(sky);
                if(Sidebar || !liquid)using(var line=new Pen(Palette.Mix(Ink,Sky,.22)))
                    g.DrawLine(line,22,76,Width/scale-22,76);
                g.TranslateTransform(34,37);
                GlassButton.Logo(g,Palette.Visible(Coral,Ink));
                g.ResetTransform();
                if(liquid){
                    using(var edge=Round(1,1,Width-2,Height-2,Px(24)))Rim(g,edge,TintBounds,Math.Max(1,scale));
                }
                else using(var border=Round(.5f,.5f,Width-1.5f,Height-1.5f,Px(11)))
                using(var pen=new Pen(Palette.Mix(Ink,Sky,.35)))g.DrawPath(pen,border);
            }
        }
        target.DrawImageUnscaled(backdrop,-left,-top);
    }
    public T Add<T>(T v,int x,int y,int w,int h) where T:Control {
        if(v is Label)v.BackColor=Color.Transparent;
        else v.BackColor=Surface;
        v.ForeColor=Palette.TextOn(Surface);
        // Round shared edges once. Rounding widths separately can create a
        // one-pixel overlap between adjacent controls at fractional DPI.
        Controls.Add(v);
        v.Bounds=Rectangle.FromLTRB(Edge(x),Edge(y),Edge(x+w),Edge(y+h));
        return v;
    }
    public Label LabelAt(string text,int x,int y,bool heading=false,int w=432,int h=22) {
        var l=Add(new Label{Text=text,AutoEllipsis=true,UseMnemonic=false},x,y,heading?222:w,heading?36:h);
        l.Tag=heading?"heading":"label";l.ForeColor=heading?Palette.TextOn(Ink):Muted;
        if(heading)l.Font=liquid?glassTitle:regularTitle;
        return l;
    }
    // A transparent WinForms label repaints the form, not its siblings.
    // Anchor captions to the real control bounds, outside its paint area.
    int CaptionHeight {get{return Math.Max(Px(20),Font.Height);}}
    public Label Caption(string text,Control control,int span=0){
        var label=LabelAt(text,24,90);
        label.SetBounds(control.Left,control.Top-Px(5)-CaptionHeight,
                        span==0?control.Width:Px(span),CaptionHeight);
        label.TextAlign=ContentAlignment.MiddleLeft;
        return label;
    }
    // Stack each row from the previous row's bottom. A caption and its
    // control share one measured row instead of unrelated Y coordinates.
    public Label FormRow(string text,Control control,Control previous=null){
        int top=previous==null?Px(89):previous.Bottom+Px(9);
        control.Top=top+CaptionHeight+Px(5);
        return Caption(text,control);
    }
    public void TitleBefore(Control next){
        Heading.Width=Math.Max(1,next.Left-Px(10)-Heading.Left);
    }
    public TextBox Field(int y,int width=432,string hint=null) {
        var panel=Add(new Panel(),24,y,width,36);
        panel.Paint+=(s,e)=>PaintFace(e.Graphics,panel,panel.ContainsFocus?FocusFill:Surface);
        var field=new QuestionField{Hint=hint,BorderStyle=BorderStyle.None,BackColor=Surface,ForeColor=Palette.TextOn(Surface),Font=Font};
        panel.Controls.Add(field);field.SetBounds(Px(11),(panel.Height-field.PreferredHeight)/2,panel.Width-Px(22),field.PreferredHeight);
        panel.Click+=(s,e)=>field.Focus();
        field.GotFocus+=(s,e)=>{field.BackColor=FocusFill;panel.Invalidate();};
        field.LostFocus+=(s,e)=>{field.BackColor=Surface;panel.Invalidate();};
        return field;
    }
    public GlassButton ActionButton(string text,int x,int y,int w,bool primary,int icon=-1) {
        var button=Add(new GlassButton{Text=text,Primary=primary,Symbol=icon},x,y,w,icon>=0?72:38);
        if(icon==-2 || icon>=0){
            button.AccessibleName=text;tips.SetToolTip(button,text);
            if(icon>=0)button.TextChanged+=(s,e)=>{button.AccessibleName=button.Text;tips.SetToolTip(button,button.Text);};
        }
        return button;
    }
}

// Measure wrapped text independently from the viewport. Resize at most once
// per tick even if the provider has already delivered several fragments.
sealed class ReplyDismissal : IDisposable {
    internal static readonly int[] Options={0,2,3,5,10,15,30};
    static string FileName {get{return Path.Combine(Path.GetDirectoryName(Provider.FileName),"auto-close.txt");}}
    internal static int Load(){
        try{
            int value;
            if(int.TryParse(File.ReadAllText(FileName),out value) && Array.IndexOf(Options,value)>=0)return value;
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return 3;
    }
    internal static void Save(int seconds){
        Directory.CreateDirectory(Path.GetDirectoryName(FileName));
        File.WriteAllText(FileName,seconds.ToString());
    }

    readonly Timer timer=new Timer{Interval=100};
    readonly System.Diagnostics.Stopwatch idle=new System.Diagnostics.Stopwatch();
    int seconds;
    internal ReplyDismissal(Form overlay,TextBox prompt,RichTextBox answer){
        timer.Tick+=(s,e)=>{
            if(!overlay.Visible){timer.Stop();return;}
            if(overlay.Bounds.Contains(Cursor.Position) || prompt.TextLength>0 || answer.SelectionLength>0){
                idle.Restart();
                return;
            }
            if(idle.Elapsed.TotalSeconds>=seconds){
                timer.Stop();
                overlay.Close();
            }
        };
    }
    internal void Arm(int delay){
        timer.Stop();
        if(delay<=0)return;
        seconds=delay;
        idle.Restart();
        timer.Start();
    }
    internal void Cancel(){timer.Stop();}
    public void Dispose(){timer.Dispose();}
}

sealed class ReplyPanel : IDisposable {
    readonly Card card;
    readonly RichTextBox text;
    readonly Control prompt,send,copy,retake,target;
    readonly Label state;
    readonly Timer timer=new Timer{Interval=45};
    readonly System.Text.StringBuilder queued=new System.Text.StringBuilder();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
    const int WM_SETREDRAW=0x000B;
    readonly Rectangle[] initial;
    readonly Control[] controls;
    Rectangle home,area;
    int goal,openingHeight,titleWidth;
    bool waiting;
    LiveMarkdown live;
    public ReplyPanel(Card card,RichTextBox text,TextBox input,Control send,Control copy,Control retake,Control target){
        this.card=card;this.text=text;this.prompt=input.Parent;
        this.send=send;this.copy=copy;this.retake=retake;this.target=target;
        controls=new[]{prompt,input,send,copy,retake,target};
        initial=Array.ConvertAll(controls,v=>v.Bounds);
        state=card.LabelAt("",0,21,false,110,34);
        state.AutoEllipsis=false;
        state.AccessibleName="Reply status";
        state.TextAlign=ContentAlignment.MiddleRight;
        state.ForeColor=Palette.Visible(Card.Sky,Card.Ink);
        state.Visible=false;
        text.ContentsResized+=(s,e)=>{
            if(!card.Sidebar || waiting)return;
            int content=e.NewRectangle.Height;
            int next=Math.Min(area.Height,Math.Max(card.Px(266)+content,openingHeight+content/3));
            if(next>goal){goal=next;timer.Start();}
        };
        timer.Tick+=(s,e)=>Flush();
    }
    public void QueueText(string chunk){
        if(String.IsNullOrEmpty(chunk))return;
        queued.Append(chunk);
        timer.Start();
    }
    public void Discard(){
        timer.Stop();
        queued.Clear();
        live=null;
        goal=card.Height;
    }
    public void Format(int start,string source){
        queued.Clear();
        var handle=text.Handle;
        SendMessage(handle,WM_SETREDRAW,IntPtr.Zero,IntPtr.Zero);
        try{
            if(live==null)Markdown.Render(text,start,source);
            else live.Update(text,source,false);
            live=null;
        }finally{
            SendMessage(handle,WM_SETREDRAW,(IntPtr)1,IntPtr.Zero);
            text.Invalidate();
        }
        Flush();
        if(card.Height>=area.Height)text.ScrollToCaret();
    }
    public void Flush(){
        timer.Stop();
        if(!card.Sidebar || card.IsDisposed || !text.Visible)return;
        bool append=queued.Length!=0;
        if(!append && goal<=card.Height)return;
        // A native RichEdit can paint intermediate caret/scroll positions
        // even when the containing WinForms form is double buffered.
        var handle=text.Handle;
        SendMessage(handle,WM_SETREDRAW,IntPtr.Zero,IntPtr.Zero);
        try{
            if(append){
                string batch=queued.ToString();
                queued.Clear();
                if(live==null)live=new LiveMarkdown();
                live.Append(text,batch);
            }
            if(goal>card.Height)Layout(goal);
            if(card.Height>=area.Height)text.ScrollToCaret();
        }finally{
            SendMessage(handle,WM_SETREDRAW,(IntPtr)1,IntPtr.Zero);
            text.Invalidate();
        }
        if(goal<=card.Height)timer.Stop();
    }
    public static Rectangle Dock(Rectangle screen,int inset,int preferredWidth){
        // Size the column by reading width and available height, never by monitor width alone.
        int width=Math.Min(screen.Width-2*inset,Math.Min(preferredWidth,
            Math.Max(preferredWidth*9/10,(screen.Height-2*inset)*3/5)));
        return new Rectangle(screen.Right-inset-width,screen.Top+inset,width,screen.Height-2*inset);
    }
    public static int InitialHeight(Rectangle bounds){
        return Math.Min(bounds.Height,bounds.Width);
    }
    public void Open(){
        waiting=true;
        state.Text="Thinking…";
        if(card.Sidebar)return;
        home=card.Bounds;titleWidth=card.Heading.Width;
        area=Dock(Screen.FromControl(card).WorkingArea,card.Px(16),card.Px(384));
        goal=openingHeight=InitialHeight(area);
        text.BackColor=Card.Surface;text.ForeColor=Palette.TextOn(Card.Surface);
        Layout(goal);
        state.Visible=true;state.BringToFront();
        text.Visible=true;text.BringToFront();
    }
    // Opening can run in Load (still hidden) or during a button click.
    // Commit the whole visible frame once, after the question is in place.
    // Keep token and resize updates on the existing batched paint path.
    public void Present(){
        if(card.Visible && card.Sidebar)card.Refresh();
    }
    public void Status(string value){waiting=false;state.Text=value;}
    internal static void LayoutHeader(Card card,Label status){
        // Transparent WinForms labels still cover sibling controls in their bounds.
        int right=card.CloseButton.Left-card.Px(14);
        int width=card.Px(104);
        foreach(string value in new[]{"Thinking…","Writing…","Complete","Retry","Retry 2/2"})
            width=Math.Max(width,TextRenderer.MeasureText(value,status.Font).Width+card.Px(8));
        status.SetBounds(right-width,card.Px(21),width,card.Px(34));
        card.TitleBefore(status);
    }
    void Layout(int height){
        int w=area.Width,margin=card.Px(24);
        card.SuspendLayout();
        card.ResizePanel(new Rectangle(area.Location,new Size(w,height)),true);
        if(!state.Visible)LayoutHeader(card,state);
        target.Width=w-2*margin;
        text.SetBounds(card.Px(36),card.Px(130),w-card.Px(72),height-card.Px(260));
        send.Location=new Point(w-margin-send.Width,height-card.Px(108));
        prompt.Top=send.Top;prompt.Width=send.Left-margin-card.Px(10);
        prompt.Controls[0].Width=prompt.Width-card.Px(22);
        copy.Top=retake.Top=height-card.Px(57);
        retake.Left=w-margin-retake.Width;
        card.ResumeLayout();
    }
    public void Restore(){
        Discard();
        state.Visible=text.Visible=false;
        card.ResizePanel(home,false);
        card.Heading.Width=titleWidth;
        for(int i=0;i<controls.Length;i++)controls[i].Bounds=initial[i];
    }
    public void Dispose(){timer.Dispose();}
}

class CaptureKey {
    public const Keys Default=Keys.Control|Keys.Shift|Keys.Space;
    public Keys Current=Default;
    public int Id;
    static string FileName {get{return Path.Combine(Path.GetDirectoryName(Provider.FileName),"shortcut.txt");}}
    public static bool Valid(Keys key){
        var k=key&Keys.KeyCode;
        if((key&~(Keys.Control|Keys.Alt|Keys.Shift|Keys.KeyCode))!=0)return false;
        if(SideButtons.IsMouse(key) || (k>=Keys.F1 && k<=Keys.F11))return true;
        return (key&Keys.Modifiers)!=0 && ((k>=Keys.A && k<=Keys.Z) || (k>=Keys.D0 && k<=Keys.D9)
            || k==Keys.Space || k==Keys.PrintScreen || (k>=Keys.NumPad0 && k<=Keys.NumPad9));
    }
    public static string Display(Keys key){
        if(SideButtons.IsMouse(key))return ((key&Keys.Control)!=0?"Ctrl + ":"")+
            ((key&Keys.Alt)!=0?"Alt + ":"")+((key&Keys.Shift)!=0?"Shift + ":"")+
            ((key&Keys.KeyCode)==Keys.XButton1?"MB4":"MB5");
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
    [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
    [DllImport("user32.dll",EntryPoint="UnregisterHotKey")] static extern bool ReleaseKeyboard(IntPtr hwnd,int id);
    internal static bool Register(IntPtr window,int id,Keys key){
        return SideButtons.IsMouse(key)?SideButtons.Register(window,id,key):
            RegisterHotKey(window,id,Mods(key),(uint)(key&Keys.KeyCode));
    }
    internal static void UnregisterHotKey(IntPtr window,int id){
        if(!SideButtons.Remove(window,id))ReleaseKeyboard(window,id);
    }
    public void Stop(IntPtr window){if(Id!=0)UnregisterHotKey(window,Id);Id=0;}
    public string Bind(IntPtr window,Keys key,bool save){
        if(!Valid(key))return "Use MB4, MB5, a modified key or F1–F11.";
        if(key==Current && Id!=0)return null;
        int next=Id==1?2:1;
        if(!Register(window,next,key))
            return "Already in use. Try another shortcut.";
        if(save){
            try{Directory.CreateDirectory(Path.GetDirectoryName(FileName));File.WriteAllText(FileName,((int)key).ToString());}
            catch{UnregisterHotKey(window,next);return "Could not save your shortcut.";}
        }
        Stop(window);Id=next;Current=key;return null;
    }
}

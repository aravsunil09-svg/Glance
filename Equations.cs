using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using WpfMath.Parsers;
using WpfMath.Rendering;
using Media=System.Windows.Media;
using Imaging=System.Windows.Media.Imaging;

internal static class Equations {
    internal static void Initialize(){
        AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
            string name=new AssemblyName(e.Name).Name;
            if(name!="XamlMath.Shared" && name!="WpfMath")return null;
            using(var stream=typeof(Equations).Assembly.GetManifestResourceStream(name+".dll"))
            using(var data=new MemoryStream()){
                stream.CopyTo(data);
                return Assembly.Load(data.ToArray());
            }
        };
    }

    // Draw into a bounded, theme-colored bitmap at twice the target resolution.
    internal static Bitmap Typeset(string latex,bool display,float em,int width,Color ink,Color paper){
        var rendered=MathEngine.Render(latex,display,em,width,ink,paper);
        if(rendered!=null)return rendered;
        try{
            var image=Fallback(latex,display,em,width,ink,paper);
            MathLog.Write("fallback=WPF rendered");
            return image;
        }catch(Exception ex){
            MathLog.Write("fallback=WPF failed type="+ex.GetType().Name);
            throw;
        }
    }

    internal static Bitmap Fallback(string latex,bool display,float em,int width,Color ink,Color paper){
        if(latex.Length>1200 || width<32 || Regex.IsMatch(latex,@"\\(?:input|include|href|url|def|newcommand|color|rule|hspace|vspace)"))
            throw new FormatException();
        int depth=0;
        foreach(char c in latex)if(c=='{' && ++depth>32)throw new FormatException();else if(c=='}')depth--;
        var brush=new Media.SolidColorBrush(Media.Color.FromRgb(ink.R,ink.G,ink.B));
        double size=em*(display?1.23:1.04);
        var env=WpfTeXEnvironment.Create(display?XamlMath.TexStyle.Display:XamlMath.TexStyle.Text,size,"Segoe UI",brush);
        var row=new Media.DrawingVisual();
        latex=Regex.Replace(latex.Trim(),@"\\[dt]frac\b",@"\frac");
        latex=Regex.Replace(latex,@"\s+"," ");
        // Keep multi-line derivations legible even when the helper cannot run.
        latex=Regex.Replace(latex,@"\\begin\{(aligned|align\*?|gathered|gather\*?)\}(.*?)\\end\{\1\}",
            m=>@"\matrix{"+m.Groups[2].Value.Trim()+"}");
        latex=Regex.Replace(latex,@"\\displaystyle\b","");
        // WPF-Math supports a matrix command but no LaTeX cases environment.
        latex=Regex.Replace(latex,@"\\begin\{d?cases\}(.*?)\\end\{d?cases\}",m=>{
            string body=Regex.Replace(m.Groups[1].Value,@"\\\\\s*(?:\[[0-9.]+(?:pt|em|ex)\])?\s*",m2=>@"\\");
            if(body.EndsWith(@"\\",StringComparison.Ordinal))body=body.Substring(0,body.Length-2);
            return @"\left\{\matrix{"+body+@"}\right.";
        });
        using(var dc=row.RenderOpen()){
            double x=0;
            // The library lacks \boxed. Keep the result aligned on the math axis.
            foreach(var part in Regex.Split(latex,@"(\\boxed\{(?:[^{}]|\{[^{}]*\})*\})")){
                if(String.IsNullOrWhiteSpace(part))continue;
                bool boxed=part.StartsWith(@"\boxed{");
                string body=boxed?part.Substring(7,part.Length-8):part;
                var f=WpfTeXFormulaParser.Instance.Parse(body);
                var layer=new Media.DrawingVisual();
                using(var g=layer.RenderOpen())f.RenderTo(g,env,size);
                var b=layer.ContentBounds;
                if(b.IsEmpty)continue;
                double pad=boxed?size*.19:0;
                double y=-b.Top-b.Height/2;
                dc.PushTransform(new Media.TranslateTransform(x+pad-b.Left,y));
                dc.DrawDrawing(layer.Drawing);
                if(boxed){
                    b.Inflate(pad,pad);
                    dc.DrawRectangle(null,new Media.Pen(brush,1.2),b);
                }
                dc.Pop();
                x+=b.Width+2;
            }
        }
        var bounds=row.ContentBounds;
        if(bounds.IsEmpty || bounds.Width>16000 || bounds.Height>2048)throw new FormatException();
        double scale=Math.Min(1,(width-6)/bounds.Width);
        if(scale<.48)throw new FormatException();
        int w=(int)Math.Ceiling(bounds.Width*scale)+6,h=(int)Math.Ceiling(bounds.Height*scale)+(display?12:4);
        var visual=new Media.DrawingVisual();
        using(var dc=visual.RenderOpen()){
            dc.DrawRectangle(new Media.SolidColorBrush(Media.Color.FromRgb(paper.R,paper.G,paper.B)),null,new System.Windows.Rect(0,0,w,h));
            dc.PushTransform(new Media.MatrixTransform(scale,0,0,scale,3-bounds.X*scale,(display?6:2)-bounds.Y*scale));
            dc.DrawDrawing(row.Drawing);
        }
        var target=new Imaging.RenderTargetBitmap(w*2,h*2,192,192,Media.PixelFormats.Pbgra32);
        target.Render(visual);
        var bitmap=new Bitmap(w*2,h*2,PixelFormat.Format32bppPArgb);
        var pixels=bitmap.LockBits(new Rectangle(0,0,w*2,h*2),ImageLockMode.WriteOnly,bitmap.PixelFormat);
        try{target.CopyPixels(System.Windows.Int32Rect.Empty,pixels.Scan0,pixels.Stride*h*2,pixels.Stride);}
        finally{bitmap.UnlockBits(pixels);}
        // RichEdit's WMF scaling discards antialiasing. Resample before insertion.
        using(bitmap){
            var result=new Bitmap(w,h,PixelFormat.Format24bppRgb);
            using(var g=Graphics.FromImage(result)){
                g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
                g.Clear(paper);
                g.DrawImage(bitmap,new Rectangle(0,0,w,h));
            }
            return result;
        }
    }

    // RichEdit accepts WMF pictures. Only generated pixels enter the RTF payload.
    static byte[] Picture(Bitmap bitmap){
        using(var bmp=new MemoryStream())
        using(var wmf=new MemoryStream())
        using(var writer=new BinaryWriter(wmf)){
            bitmap.Save(bmp,ImageFormat.Bmp);
            byte[] data=bmp.ToArray();
            int w=bitmap.Width,h=bitmap.Height;
            int record=14+(data.Length-14)/2;
            writer.Write((short)1);writer.Write((short)9);writer.Write((short)0x300);
            writer.Write(9+4+5+record+3);writer.Write((short)0);writer.Write(record);writer.Write((short)0);
            writer.Write(4);writer.Write((short)0x103);writer.Write((short)8); // MM_ANISOTROPIC
            writer.Write(5);writer.Write((short)0x20C);writer.Write((short)h);writer.Write((short)w);
            writer.Write(record);writer.Write((short)0x0F43);writer.Write(0x00CC0020);writer.Write((short)0);
            for(int i=0;i<2;i++){writer.Write((short)h);writer.Write((short)w);writer.Write(0);}
            writer.Write(data,14,data.Length-14);
            writer.Write(3);writer.Write((short)0);
            return wmf.ToArray();
        }
    }
    internal static bool Insert(RichTextBox box,string latex,bool display,int cellWidth=0,string align="left"){
        int pos=box.SelectionStart;
        try{
            using(var g=box.CreateGraphics())
            using(var bmp=Typeset(latex,display,box.Font.SizeInPoints*g.DpiY/72,
                cellWidth>0?cellWidth:box.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-10,box.ForeColor,box.BackColor)){
                if(cellWidth>bmp.Width){
                    using(var padded=new Bitmap(cellWidth,bmp.Height,PixelFormat.Format24bppRgb)){
                        using(var canvas=Graphics.FromImage(padded)){
                            canvas.Clear(box.BackColor);
                            int gap=cellWidth-bmp.Width;
                            canvas.DrawImageUnscaled(bmp,align=="right"?gap:align=="center"?gap/2:0,0);
                        }
                        return InsertImage(box,padded,g,display,pos);
                    }
                }
                return InsertImage(box,bmp,g,display,pos);
            }
        }catch(Exception ex){MathLog.Write("source-text type="+ex.GetType().Name);return false;}
    }
    static bool InsertImage(RichTextBox box,Bitmap bmp,Graphics g,bool display,int pos){
        int w=(int)Math.Round(bmp.Width*1440/g.DpiX),h=(int)Math.Round(bmp.Height*1440/g.DpiY);
        int lower=display?0:Math.Max(0,(int)Math.Round(h/20.0-box.Font.SizeInPoints*.36));
        box.SelectedRtf=@"{\rtf1\ansi{\dn"+lower+@"{\pict\wmetafile8\picw"+bmp.Width+@"\pich"+bmp.Height+
            @"\picwgoal"+w+@"\pichgoal"+h+" "+BitConverter.ToString(Picture(bmp)).Replace("-","")+"}}}";
        return box.SelectionStart>pos;
    }
}

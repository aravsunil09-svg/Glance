using System;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

public class Palette {
    public string[] Colors;
    public int Opacity=96;
    public bool Skyline=true;
    public bool Liquid;
    public static readonly string[] Names={"Twilight","Aurora","Bloom","Paper","Liquid Glass"};
    public static readonly string[] Labels={"Background","Buttons","Send / Explain","Read text","Translate","Debug"};
    static readonly string[] sets={
        "#0C122F #19244A #FF9088 #68D1FF #C3AEFF #6FE1CA",
        "#061E25 #123841 #77EAC0 #74DBFF #C2BCFF #FFE08C",
        "#25132F #43234B #FFACCF #D4ADFF #FFBB86 #84E0DB",
        "#F4F1EB #E4DFD6 #993A43 #1B5C86 #72417C #256354",
        "#111F2C #334957 #B6F6ED #D6F3FF #C6D6FF #C2F3F0"
    };
    public static Palette Preset(int i){
        return new Palette{Colors=sets[i].Split(' '),Opacity=i==3?100:i==4?90:96,Skyline=i<3,Liquid=i==4};
    }
    public bool Valid(){
        return Colors!=null && Colors.Length==6 && Opacity>=70 && Opacity<=100 &&
            Array.TrueForAll(Colors,v=>v!=null && Regex.IsMatch(v,@"\A#[0-9A-Fa-f]{6}\z"));
    }
    public Palette Copy(){return new Palette{Colors=(string[])Colors.Clone(),Opacity=Opacity,Skyline=Skyline,Liquid=Liquid};}
    public Color this[int index] {get{return ColorTranslator.FromHtml(Colors[index]);}}
    public static Color Mix(Color a,Color b,double t){
        return Color.FromArgb((int)Math.Round(a.R*(1-t)+b.R*t),(int)Math.Round(a.G*(1-t)+b.G*t),(int)Math.Round(a.B*(1-t)+b.B*t));
    }
    static double Channel(double value){
        value/=255;return value<=.04045?value/12.92:Math.Pow((value+.055)/1.055,2.4);
    }
    static double Luma(Color c){return .2126*Channel(c.R)+.7152*Channel(c.G)+.0722*Channel(c.B);}
    public static Color TextOn(Color bg){return Luma(bg)>.179?Color.FromArgb(10,13,24):Color.White;}
    public static Color Visible(Color fg,Color bg){
        double l=Luma(fg)+.05,r=Luma(bg)+.05;
        return Math.Max(l,r)/Math.Min(l,r)>=3?fg:TextOn(bg);
    }
}

public class ThemeBook {
    public int Active;
    public Palette[] Slots={Palette.Preset(0),Palette.Preset(1),Palette.Preset(2)};
    public static ThemeBook Saved=new ThemeBook();
    public static Palette Current=Saved.Slots[0];
    static string FileName {get{return Path.Combine(Path.GetDirectoryName(Provider.FileName),"themes.json");}}
    public bool Valid(){return Active>=0 && Active<3 && Slots!=null && Slots.Length==3 &&
        Array.TrueForAll(Slots,p=>p!=null && p.Valid());}
    public static void Load(){
        Saved=new ThemeBook();
        try{
            if(File.Exists(FileName)){
                var data=new JavaScriptSerializer().Deserialize<ThemeBook>(File.ReadAllText(FileName));
                if(data!=null && data.Valid())Saved=data;
            }
        }catch(Exception){ /* An invalid theme must not prevent the app from starting. */ }
        Current=Saved.Slots[Saved.Active];
    }
    public static void Apply(int slot,Palette palette){
        var next=new ThemeBook{Active=slot,Slots=(Palette[])Saved.Slots.Clone()};
        next.Slots[slot]=palette.Copy();
        if(!next.Valid())throw new ArgumentException("Invalid theme");
        Directory.CreateDirectory(Path.GetDirectoryName(FileName));
        string tmp=FileName+"."+Guid.NewGuid().ToString("N");
        try{
            File.WriteAllText(tmp,new JavaScriptSerializer().Serialize(next));
            if(File.Exists(FileName))File.Replace(tmp,FileName,null);else File.Move(tmp,FileName);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
        Saved=next;Current=next.Slots[slot];
    }
}

class ThemeEditor : Card {
    int slot;
    Palette draft;
    GlassButton[] slots=new GlassButton[3],swatches=new GlassButton[6];
    GlassButton skyline;
    Label opacity,info;
    public ThemeEditor(float? renderScale=null):base("Themes",581,renderScale){
        for(int i=0;i<3;i++){
            int j=i;
            slots[i]=ActionButton("Slot "+(j+1),24+147*i,116,138,false);
            slots[i].Click+=(s,e)=>LoadSlot(j);
        }
        Caption("Saved themes",slots[0],432);
        for(int i=0;i<Palette.Names.Length;i++){
            int j=i;
            var preset=ActionButton(Palette.Names[i],24+81*i,198,i==4?108:75,false);
            if(i==0)Caption("Start from a preset",preset,432);
            preset.Font=new Font("Segoe UI",Px(14),GraphicsUnit.Pixel);
            preset.Swatch=Palette.Preset(i)[2];
            preset.Click+=(s,e)=>{draft=Palette.Preset(j);Preview();};
        }
        for(int i=0;i<6;i++){
            int j=i,x=24+147*(i%3),y=252+77*(i/3);
            swatches[i]=ActionButton("",x,y+25,138,false);
            Caption(Palette.Labels[j],swatches[i]);
            swatches[i].AccessibleName=Palette.Labels[j];
            swatches[i].Click+=(s,e)=>{
                using(var picker=new ColorDialog{FullOpen=true,Color=draft[j],AnyColor=true}){
                    if(picker.ShowDialog(this)!=DialogResult.OK)return;
                    draft.Colors[j]="#"+(picker.Color.ToArgb()&0xFFFFFF).ToString("X6");
                    Preview();
                }
            };
        }
        opacity=LabelAt("",24,421,false,136);
        var down=ActionButton("−",162,414,40,false);
        var up=ActionButton("+",208,414,40,false);
        down.AccessibleName="Decrease opacity";up.AccessibleName="Increase opacity";
        down.Click+=(s,e)=>{draft.Opacity=Math.Max(70,draft.Opacity-2);Preview();};
        up.Click+=(s,e)=>{draft.Opacity=Math.Min(100,draft.Opacity+2);Preview();};
        skyline=ActionButton("",272,414,184,false);
        skyline.Click+=(s,e)=>{draft.Skyline=!draft.Skyline;Preview();};
        info=LabelAt("",24,472,false,432,44);
        var cancel=ActionButton("Cancel",24,520,88,false);
        cancel.Click+=(s,e)=>Close();
        ActionButton("Import",118,520,94,false).Click+=(s,e)=>Share(false);
        ActionButton("Export",218,520,94,false).Click+=(s,e)=>Share(true);
        var apply=ActionButton("Save & apply",318,520,138,true);
        apply.UseMnemonic=false;
        apply.Click+=(s,e)=>{
            try{ThemeBook.Apply(slot,draft);DialogResult=DialogResult.OK;}
            catch(Exception){info.Text="Could not save the theme. Check folder access.";}
        };
        LoadSlot(ThemeBook.Saved.Active);
    }
    internal static Palette Decode(string json){
        var parser=new JavaScriptSerializer{MaxJsonLength=4096,RecursionLimit=5};
        var values=parser.Deserialize<System.Collections.Generic.Dictionary<string,object>>(json);
        if(values.Count!=4 || !(values["Opacity"] is int) || !(values["Liquid"] is bool)
            || !(values["Skyline"] is bool))throw new InvalidDataException();
        var result=parser.Deserialize<Palette>(json);
        if(!result.Valid())throw new InvalidDataException();
        return result;
    }
    void Share(bool export){
        using(FileDialog picker=export?(FileDialog)new SaveFileDialog{FileName="Glance-theme.json"}:new OpenFileDialog()){
            picker.Filter="Glance theme (*.json)|*.json";
            if(picker.ShowDialog(this)!=DialogResult.OK)return;
            try{
                if(export){
                    File.WriteAllText(picker.FileName,new JavaScriptSerializer().Serialize(draft));
                    info.Text="Theme exported.";
                }else{
                    if(new FileInfo(picker.FileName).Length>4096)throw new InvalidDataException();
                    draft=Decode(File.ReadAllText(picker.FileName));
                    Preview();
                    info.Text="Preview imported. Save & apply to keep it.";
                }
            }catch(Exception){info.Text=export?"Could not export the theme.":"Select a valid Glance theme file.";}
        }
    }
    void LoadSlot(int index){slot=index;draft=ThemeBook.Saved.Slots[index].Copy();Preview();}
    void Preview(){
        ThemeBook.Current=draft;
        for(int i=0;i<3;i++)slots[i].Primary=i==slot;
        for(int i=0;i<6;i++){swatches[i].Text=draft.Colors[i];swatches[i].Swatch=draft[i];}
        opacity.Text="Opacity  "+draft.Opacity+"%";
        skyline.Text=draft.Skyline?"Skyline   On":"Skyline   Off";
        info.Text="Previewing slot "+(slot+1)+". Switch slots to discard edits.";
        RefreshTheme();
    }
    protected override void OnFormClosed(FormClosedEventArgs e){
        ThemeBook.Current=ThemeBook.Saved.Slots[ThemeBook.Saved.Active];
        base.OnFormClosed(e);
    }
}

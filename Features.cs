using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Text.RegularExpressions;
using System.Linq;
using System.Collections.Generic;

static class Bindings {
    static string PathName {get{return Path.Combine(Path.GetDirectoryName(Provider.FileName),"bindings.txt");}}
    internal static Keys[] Defaults(){
        return new[]{Keys.Alt|Keys.D1,Keys.Alt|Keys.D2,Keys.Alt|Keys.D3,Keys.Alt|Keys.D4,
                     Keys.Control|Keys.R,Keys.Control|Keys.Shift|Keys.C};
    }
    internal static bool Valid(Keys[] keys,Keys capture){
        return keys.Length==6 && keys.Distinct().Count()==6 && !keys.Contains(capture) && keys.All(CaptureKey.Valid);
    }
    internal static Keys[] Load(){
        try{
            var list=File.ReadAllLines(PathName).Select(s=>(Keys)int.Parse(s)).ToArray();
            if(Valid(list,Keys.None))return list;
        }catch(Exception){}
        return Defaults();
    }
    internal static void Edit(Card owner,Keys capture){
        using(var c=new Card("Overlay shortcuts",520)){
            var keys=Load();
            var labels=Glance.LoadActions().Select(a=>a[0]).Concat(new[]{"Retake","Copy answer"}).ToArray();
            var buttons=new GlassButton[6];
            var note=c.LabelAt("Choose a button, then press a shortcut.",24,398,false,432,48);
            var save=c.ActionButton("Save",320,457,136,true);
            Action refresh=()=>{
                c.Recording=null;
                for(int j=0;j<6;j++)buttons[j].Text=CaptureKey.Display(keys[j]);
                save.Enabled=Valid(keys,capture);
                note.Text=save.Enabled?"Shortcuts work inside the capture and reply windows.":"Choose unique keys, different from Capture.";
            };
            for(int i=0;i<6;i++){
                int j=i;
                c.LabelAt(labels[i],24,99+i*50,false,164);
                buttons[i]=c.ActionButton("",194,91+i*50,262,false);
                buttons[i].Click+=(s,e)=>{
                    refresh();save.Enabled=false;buttons[j].Text="Press keys…";
                    c.Recording=k=>{
                        if(k==Keys.Escape){refresh();return true;}
                        if(!CaptureKey.Valid(k)){note.Text="Use a modifier with a letter or digit, or F1–F11.";return true;}
                        keys[j]=k;refresh();return true;
                    };
                };
            }
            c.ActionButton("Reset defaults",24,457,165,false).Click+=(s,e)=>{keys=Defaults();refresh();};
            save.Click+=(s,e)=>{
                try{
                    Directory.CreateDirectory(Path.GetDirectoryName(PathName));
                    File.WriteAllLines(PathName,keys.Select(k=>((int)k).ToString()));
                    c.Close();
                }catch(Exception){note.Text="Could not save shortcuts.";}
            };
            refresh();c.ShowDialog(owner);
        }
    }
}

static class Markdown {
    static readonly Regex Token=new Regex(@"`[^`]+`|\*\*[^*]+\*\*|__[^_]+__|(?<!\w)\*[^*]+\*(?!\w)|(?<!\w)_[^_]+_(?!\w)|~~[^~]+~~");
    public static void Parse(string source,Action<string,string> emit){
        bool fenced=false,first=true;
        foreach(string raw in source.Replace("\r","").Split('\n')){
            string line=raw;
            if(line.TrimStart().StartsWith("```")){fenced=!fenced;continue;}
            if(!first)emit("\n","plain");
            first=false;
            if(fenced){emit(line,"code");continue;}
            var heading=Regex.Match(line,@"^#{1,6} +");
            string style="plain";
            if(heading.Success){style="heading";line=line.Substring(heading.Length);}
            else if(line.StartsWith("> ")){style="quote";line="│  "+line.Substring(2);}
            else line=Regex.Replace(line,@"^(\s*)[-*+] +","$1•  ");
            int pos=0;
            foreach(Match match in Token.Matches(line)){
                if(match.Index>pos)emit(line.Substring(pos,match.Index-pos),style);
                string v=match.Value;
                int n=v[0]!='`' && v[0]==v[1]?2:1;
                emit(v.Substring(n,v.Length-2*n),v[0]=='`'?"code":v[0]=='~'?"strike":n==2?"bold":"italic");
                pos=match.Index+match.Length;
            }
            if(pos<line.Length)emit(line.Substring(pos),style);
        }
    }
    public static void Render(RichTextBox box,int start,string source){
        box.Select(start,box.TextLength-start);
        box.SelectedText="";
        using(var bold=new Font(box.Font,FontStyle.Bold))
        using(var heading=new Font(box.Font.FontFamily,box.Font.SizeInPoints*1.22f,FontStyle.Bold))
        using(var italic=new Font(box.Font,FontStyle.Italic))
        using(var strike=new Font(box.Font,FontStyle.Strikeout))
        using(var mono=new Font("Consolas",box.Font.SizeInPoints)){
            Parse(source,(v,kind)=>{
                box.SelectionFont=kind=="code"?mono:kind=="heading"?heading:kind=="bold"?bold:
                    kind=="strike"?strike:kind=="italic"?italic:box.Font;
                box.SelectionColor=kind=="quote"||kind=="heading"?Palette.Visible(Card.Sky,Card.Surface):Palette.TextOn(Card.Surface);
                box.SelectedText=v;
            });
            box.SelectionFont=box.Font;
            box.SelectionColor=Palette.TextOn(Card.Surface);
        }
    }
}

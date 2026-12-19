using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Text.RegularExpressions;
using System.Linq;
using System.Collections.Generic;

// Reuse registrations on a swap. Reserve every new key before releasing any old one.
sealed class ActionKeys {
    readonly Dictionary<Keys,int> ids=new Dictionary<Keys,int>();
    Keys[] slots=new Keys[4];
    int next=100;
    internal Card Editor;
    internal int Slot(int id){
        int value;
        for(int i=0;i<4;i++)if(ids.TryGetValue(slots[i],out value) && value==id)return i;
        return -1;
    }
    internal void Stop(IntPtr hwnd){
        foreach(int id in ids.Values)CaptureKey.UnregisterHotKey(hwnd,id);
        ids.Clear();
    }
    internal string Apply(IntPtr hwnd,Keys[] keys,bool save){
        if(!Bindings.Valid(keys,Keys.None))return "Select a unique shortcut for each action.";
        var added=new Dictionary<Keys,int>();
        bool committed=false;
        try{
            foreach(var key in keys.Take(4)){
                if(key==Keys.None || ids.ContainsKey(key) || added.ContainsKey(key))continue;
                if(next>=0xBFFF)next=100;
                while(ids.ContainsValue(next))next++;
                if(!CaptureKey.RegisterHotKey(hwnd,next,CaptureKey.Mods(key),(uint)(key&Keys.KeyCode)))
                    return CaptureKey.Display(key)+" is in use. Choose another shortcut.";
                added.Add(key,next++);
            }
            if(save)Bindings.Save(keys);
            foreach(var key in ids.Keys.Except(keys.Take(4)).ToArray()){
                CaptureKey.UnregisterHotKey(hwnd,ids[key]);ids.Remove(key);
            }
            foreach(var pair in added)ids.Add(pair.Key,pair.Value);
            slots=keys.Take(4).ToArray();
            committed=true;
            return null;
        }catch(Exception){return "Could not save action shortcuts.";}
        finally{if(!committed)foreach(int id in added.Values)CaptureKey.UnregisterHotKey(hwnd,id);}
    }
    internal bool Record(int slot){
        if(Editor==null || Editor.Recording==null)return false;
        return Editor.Recording(slots[slot]);
    }
}

static class Bindings {
    static string PathName {get{return Path.Combine(Path.GetDirectoryName(Provider.FileName),"bindings.txt");}}
    internal static Keys[] Defaults(){
        return new[]{Keys.None,Keys.None,Keys.None,Keys.None,
                     Keys.Control|Keys.R,Keys.Control|Keys.Shift|Keys.C};
    }
    internal static bool Valid(Keys[] keys,Keys capture){
        var set=keys.Where(k=>k!=Keys.None).ToArray();
        return keys.Length==6 && keys[4]!=Keys.None && keys[5]!=Keys.None &&
            set.Distinct().Count()==set.Length && !set.Contains(capture) && set.All(CaptureKey.Valid);
    }
    internal static string Storage {get{return Path.ChangeExtension(PathName,"v2.txt");}}
    internal static void Save(Keys[] keys){
        Directory.CreateDirectory(Path.GetDirectoryName(Storage));
        File.WriteAllLines(Storage,keys.Select(k=>((int)k).ToString()));
    }
    internal static Keys[] Load(){
        try{
            bool legacy=!File.Exists(Storage);
            var list=File.ReadAllLines(legacy?PathName:Storage).Select(s=>(Keys)int.Parse(s)).ToArray();
            // Old bindings were local only. Never promote them to global captures.
            if(legacy)Array.Clear(list,0,4);
            if(Valid(list,Keys.None))return list;
        }catch(Exception){}
        return Defaults();
    }
    internal static void Edit(Card owner,Keys capture,ActionKeys globalKeys,IntPtr hwnd){
        using(var c=new Card("Action shortcuts",578)){
            c.LabelAt("Drag to select. Release to send the chosen action.\nRetake and Copy work inside Glance.",24,87,false,432,52);
            var keys=Load();
            var labels=Glance.LoadActions().Select(a=>a[0]).Concat(new[]{"Retake","Copy answer"}).ToArray();
            var buttons=new GlassButton[6];
            var note=c.LabelAt("Choose a button, then press a shortcut.",24,456,false,432,48);
            var save=c.ActionButton("Save",320,515,136,true);
            Action refresh=()=>{
                c.Recording=null;
                for(int j=0;j<6;j++)buttons[j].Text=keys[j]==Keys.None?"Not bound":CaptureKey.Display(keys[j]);
                save.Enabled=Valid(keys,capture);
                note.Text=save.Enabled?"Press Backspace while recording to clear an action.":"Choose unique keys, different from Capture.";
            };
            for(int i=0;i<6;i++){
                int j=i;
                c.LabelAt(labels[i],24,157+i*50,false,164);
                buttons[i]=c.ActionButton("",194,149+i*50,262,false);
                buttons[i].Click+=(s,e)=>{
                    refresh();save.Enabled=false;buttons[j].Text="Press keys…";
                    c.Recording=k=>{
                        if(k==Keys.Escape){refresh();return true;}
                        if(k==Keys.Back && j<4){keys[j]=Keys.None;refresh();return true;}
                        if(!CaptureKey.Valid(k)){note.Text="Use a modifier with a letter or digit, or F1–F11.";return true;}
                        keys[j]=k;refresh();return true;
                    };
                };
            }
            c.ActionButton("Reset defaults",24,515,165,false).Click+=(s,e)=>{keys=Defaults();refresh();};
            save.Click+=(s,e)=>{
                string error=globalKeys.Apply(hwnd,keys,true);
                if(error!=null){note.Text=error;return;}
                c.Close();
            };
            refresh();globalKeys.Editor=c;
            try{c.ShowDialog(owner);}finally{globalKeys.Editor=null;}
        }
    }
}

static class Markdown {
    static readonly Regex Token=new Regex(@"`[^`]+`|\*\*[^*]+\*\*|__[^_]+__|(?<!\w)\*[^*]+\*(?!\w)|(?<!\w)_[^_]+_(?!\w)|~~[^~]+~~");
    // Only the current line can have an unfinished inline style. Match its
    // opening marker provisionally until the matching delimiter arrives.
    static readonly Regex LiveInline=new Regex(
        @"(?<!\w)(?:(?<bold>\*\*[^*]*\*?|__[^_]*_?)|(?<strike>~~[^~]*~?))\z|"+
        Token.ToString()+@"|(?<code>`[^`]*)\z|(?<!\w)(?<italic>\*[^*\s][^*]*|_[^_\s][^_]*)\z");
    // Protect TeX before Markdown interprets * or _ inside a formula.
    static readonly Regex Delimiters=new Regex(@"(?m)^[ \t]*```[^\n]*(?:\n(?s:.*?)(?:^[ \t]*```[^\n]*|(?![\s\S])))?|`[^`\n]+`|(?<!\\)(?:\\\[(?s:.{1,1200}?)\\\]|\\\((?s:.{1,1200}?)\\\)|\$\$(?s:.{1,1200}?)\$\$|(?<!\$)\$(?![\s$])(?:\\\$|[^$\n]){1,1200}?(?<![\s\\])\$(?![\d$]))");
    // During streaming an unclosed code span is still literal. Hold the tail
    // of an open formula (including a split opener) until it can be typeset.
    internal static readonly Regex LiveTokens=new Regex(Delimiters.ToString()+
        @"|`[^`\n]*(?=\n|\z)|(?<pending>(?<!\\)(?:\\\z|(?:\\\[|\\\(|\$\$)(?s:.{0,1200})\z|(?<!\$)\$(?![\s\d$])[^$\n]{0,1200}\z))");
    static readonly Regex Placeholder=new Regex(@"\uE000([0-9]+)\uE001");
    public static void Parse(string source,Action<string,string> emit,bool live=false){
        var formulas=new List<string>();
        string masked=(live?LiveTokens:Delimiters).Replace(source.Replace("\r","").Replace('\uE000','\uFFFD'),m=>{
            if(live && m.Groups["pending"].Success)return "";
            string v=m.Value;
            if(v.TrimStart().StartsWith("`") || formulas.Count>=128)return v;
            formulas.Add(v);
            return "\uE000"+(formulas.Count-1)+"\uE001";
        });
        ParseText(masked,(s,kind)=>{
            int pos=0;
            foreach(Match m in Placeholder.Matches(s)){
                if(m.Index>pos)emit(s.Substring(pos,m.Index-pos),kind);
                string v=formulas[int.Parse(m.Groups[1].Value)];
                emit(v,v.StartsWith(@"\[") || v.StartsWith("$$")?"display":"math");
                pos=m.Index+m.Length;
            }
            if(pos<s.Length)emit(s.Substring(pos),kind);
        },live);
    }
    static void ParseText(string source,Action<string,string> emit,bool live){
        bool fenced=false,first=true;
        var lines=source.Split('\n');
        for(int i=0;i<lines.Length;i++){
            string line=lines[i];
            bool partial=live && i==lines.Length-1;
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
            foreach(Match match in (partial?LiveInline:Token).Matches(line)){
                if(match.Index>pos)emit(line.Substring(pos,match.Index-pos),style);
                string v=match.Value;
                if(partial && (match.Groups["bold"].Success || match.Groups["strike"].Success ||
                                  match.Groups["code"].Success || match.Groups["italic"].Success)){
                    bool pair=match.Groups["bold"].Success || match.Groups["strike"].Success;
                    string value=v.Substring(pair?2:1);
                    if(pair)value=value.TrimEnd(v[0]);
                    if(value.Length>0)emit(value,match.Groups["bold"].Success?"bold":match.Groups["strike"].Success?
                        "strike":match.Groups["code"].Success?"code":"italic");
                    pos=match.Index+match.Length;
                    continue;
                }
                int n=v[0]!='`' && v[0]==v[1]?2:1;
                emit(v.Substring(n,v.Length-2*n),v[0]=='`'?"code":v[0]=='~'?"strike":n==2?"bold":"italic");
                pos=match.Index+match.Length;
            }
            if(pos<line.Length)emit(line.Substring(pos),style);
        }
    }
    public static void Render(RichTextBox box,int start,string source){
        var spans=new List<Run>();
        Parse(source,(v,k)=>spans.Add(new Run(v,k)));
        Write(box,start,spans,0,0);
    }
    internal sealed class Run {
        internal readonly string Text,Style;
        internal int End;
        internal Run(string text,string style){Text=text;Style=style;}
    }
    internal static void Write(RichTextBox box,int start,List<Run> spans,int first,int skip){
        box.Select(start,box.TextLength-start);
        if(box.SelectionLength>0)box.SelectedRtf=@"{\rtf1\ansi }";
        using(var bold=new Font(box.Font,FontStyle.Bold))
        using(var heading=new Font(box.Font.FontFamily,box.Font.SizeInPoints*1.22f,FontStyle.Bold))
        using(var italic=new Font(box.Font,FontStyle.Italic))
        using(var strike=new Font(box.Font,FontStyle.Strikeout))
        using(var mono=new Font("Consolas",box.Font.SizeInPoints)){
            for(int i=first;i<spans.Count;i++){
                Run span=spans[i];
                string v=span.Text.Substring(i==first?skip:0),kind=span.Style;
                if(kind=="math" || kind=="display"){
                    int n=v.StartsWith("$") && !v.StartsWith("$$")?1:2;
                    if(Equations.Insert(box,v.Substring(n,v.Length-2*n),kind=="display")){
                        span.End=box.SelectionStart;
                        continue;
                    }
                    kind="code";
                }
                box.SelectionFont=kind=="code"?mono:kind=="heading"?heading:kind=="bold"?bold:
                    kind=="strike"?strike:kind=="italic"?italic:box.Font;
                box.SelectionColor=kind=="quote"||kind=="heading"?Palette.Visible(Card.Sky,Card.Surface):Palette.TextOn(Card.Surface);
                box.SelectedText=v;
                span.End=box.SelectionStart;
            }
            box.SelectionFont=box.Font;
            box.SelectionColor=Palette.TextOn(Card.Surface);
        }
    }
}

// Reconcile styled runs, keeping the actual RichEdit offset of each one.
// An equation is one embedded object even when its TeX spans several lines.
sealed class LiveMarkdown {
    readonly System.Text.StringBuilder source=new System.Text.StringBuilder();
    List<Markdown.Run> previous=new List<Markdown.Run>();
    int start=-1;

    internal void Append(RichTextBox box,string batch){
        if(start<0)start=box.TextLength;
        source.Append(batch);
        Update(box,source.ToString(),true);
    }
    internal void Update(RichTextBox box,string value,bool live){
        var next=new List<Markdown.Run>();
        Markdown.Parse(value,(v,k)=>next.Add(new Markdown.Run(v,k)),live);
        int i=0,skip=0,offset=start;
        while(i<previous.Count && i<next.Count){
            var a=previous[i];var b=next[i];
            if(a.Style!=b.Style)break;
            if(a.Text!=b.Text){
                if(a.Style!="math" && a.Style!="display" && b.Text.StartsWith(a.Text,StringComparison.Ordinal)){
                    skip=a.Text.Length;
                    offset=a.End;
                }
                break;
            }
            offset=b.End=a.End;
            i++;
        }
        if(i<previous.Count || i<next.Count)Markdown.Write(box,offset,next,i,skip);
        previous=next;
    }
}

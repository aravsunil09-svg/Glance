using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Text.RegularExpressions;
using System.Linq;
using System.Runtime.InteropServices;
using System.Collections.Generic;

// RegisterHotKey handles keyboard input only. Keep the mouse callback on its
// own message loop so capture, rendering and network waits cannot stall input.
static class SideButtons {
    internal const int LocalMessage=0x8000+42;
    const int Down=0x020B,Up=0x020C,CheckIdle=0x8000+43;
    delegate IntPtr MouseProc(int code,IntPtr message,IntPtr data);
    static readonly MouseProc callback=Hook;
    static readonly object gate=new object();
    static readonly Dictionary<Keys,Tuple<IntPtr,int>> global=new Dictionary<Keys,Tuple<IntPtr,int>>();
    // null means a focused shortcut recorder. Otherwise only Retake and Copy.
    static readonly Dictionary<IntPtr,Keys[]> local=new Dictionary<IntPtr,Keys[]>();
    static readonly HashSet<Keys> held=new HashSet<Keys>();
    static System.Threading.Thread thread;
    static uint threadId;
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id,MouseProc proc,IntPtr module,uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr msg,IntPtr data);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(Keys key);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] static extern bool PostThreadMessage(uint tid,int msg,IntPtr w,IntPtr l);
    [StructLayout(LayoutKind.Sequential)]
    struct NativeMessage { public IntPtr hwnd; public uint msg; public IntPtr w,l; public uint time; public int x,y; public uint reserved; }
    [DllImport("user32.dll")] static extern int GetMessage(out NativeMessage msg,IntPtr hwnd,uint min,uint max);

    internal static bool IsMouse(Keys key){
        var code=key&Keys.KeyCode;
        return code==Keys.XButton1 || code==Keys.XButton2;
    }
    static bool Ensure(){
        if(thread!=null && thread.IsAlive)return true;
        using(var ready=new System.Threading.ManualResetEvent(false)){
            bool ok=false;
            thread=new System.Threading.Thread(()=>{
                threadId=GetCurrentThreadId();
                IntPtr hook=SetWindowsHookEx(14,callback,GetModuleHandle(null),0);
                ok=hook!=IntPtr.Zero;
                ready.Set();
                if(!ok)return;
                try{
                    NativeMessage msg;
                    while(GetMessage(out msg,IntPtr.Zero,0,0)>0){
                        if(msg.msg!=CheckIdle)continue;
                        lock(gate){
                            if(global.Count!=0 || local.Count!=0 || held.Count!=0)continue;
                            UnhookWindowsHookEx(hook);
                            hook=IntPtr.Zero;
                            thread=null;
                            break;
                        }
                    }
                }finally{if(hook!=IntPtr.Zero)UnhookWindowsHookEx(hook);}
            }){IsBackground=true,Name="Glance mouse shortcuts"};
            thread.Start();
            ready.WaitOne();
            if(!ok)thread=null;
            return ok;
        }
    }
    static void ReleaseIfIdle(){
        if(thread!=null && global.Count==0 && local.Count==0 && held.Count==0)
            PostThreadMessage(threadId,CheckIdle,IntPtr.Zero,IntPtr.Zero);
    }
    internal static void Shutdown(){
        if(thread!=null && thread.IsAlive)PostThreadMessage(threadId,0x12,IntPtr.Zero,IntPtr.Zero);
    }
    internal static bool Register(IntPtr hwnd,int id,Keys key){
        lock(gate){
            if(global.ContainsKey(key) || !Ensure())return false;
            global.Add(key,Tuple.Create(hwnd,id));
            return true;
        }
    }
    internal static bool Remove(IntPtr hwnd,int id){
        lock(gate){
            foreach(var pair in global){
                if(pair.Value.Item1!=hwnd || pair.Value.Item2!=id)continue;
                global.Remove(pair.Key);
                ReleaseIfIdle();
                return true;
            }
            return false;
        }
    }
    internal static bool Watch(IntPtr hwnd,Keys[] keys){
        if(keys!=null && !keys.Any(IsMouse)){Forget(hwnd);return true;}
        lock(gate){
            if(!Ensure())return false;
            local[hwnd]=keys;
        }
        return true;
    }
    internal static void Forget(IntPtr hwnd){lock(gate)if(local.Remove(hwnd))ReleaseIfIdle();}

    internal static bool Route(Keys key,bool down,IntPtr foreground){
        var button=key&Keys.KeyCode;
        if(!IsMouse(button))return false;
        lock(gate){
            if(!down){
                if(!held.Remove(button))return false;
                ReleaseIfIdle();
                return true;
            }
            if(held.Contains(button))return true;
            Keys[] keys;
            Tuple<IntPtr,int> target;
            if(local.TryGetValue(foreground,out keys) && (keys==null || Array.IndexOf(keys,key)>=0)){
                if(!PostMessage(foreground,LocalMessage,(IntPtr)(int)key,IntPtr.Zero))return false;
            }else if(global.TryGetValue(key,out target)){
                if(!PostMessage(target.Item1,0x312,(IntPtr)target.Item2,IntPtr.Zero))return false;
            }else return false;
            held.Add(button);
            return true;
        }
    }
    static IntPtr Hook(int code,IntPtr message,IntPtr data){
        if(code>=0 && (message==(IntPtr)Down || message==(IntPtr)Up)){
            int x=Marshal.ReadInt32(data,8)>>16;
            if(x==1 || x==2){
                Keys key=x==1?Keys.XButton1:Keys.XButton2;
                bool down=message==(IntPtr)Down;
                if(down){
                    if(GetAsyncKeyState(Keys.LWin)<0 || GetAsyncKeyState(Keys.RWin)<0)
                        return CallNextHookEx(IntPtr.Zero,code,message,data);
                    if(GetAsyncKeyState(Keys.ControlKey)<0)key|=Keys.Control;
                    if(GetAsyncKeyState(Keys.Menu)<0)key|=Keys.Alt;
                    if(GetAsyncKeyState(Keys.ShiftKey)<0)key|=Keys.Shift;
                }
                if(Route(key,down,GetForegroundWindow()))return (IntPtr)1;
            }
        }
        return CallNextHookEx(IntPtr.Zero,code,message,data);
    }
}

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
                if(!CaptureKey.Register(hwnd,next,key))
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
                    refresh();save.Enabled=false;buttons[j].Text="Press shortcut…";
                    note.Text="Press MB4, MB5 or a keyboard shortcut.";
                    c.Recording=k=>{
                        var code=k&Keys.KeyCode;
                        if(code==Keys.ControlKey || code==Keys.Menu || code==Keys.ShiftKey)return true;
                        if(k==Keys.Escape){refresh();return true;}
                        if(k==Keys.Back && j<4){keys[j]=Keys.None;refresh();return true;}
                        if(!CaptureKey.Valid(k)){note.Text="Use MB4, MB5, a modified key or F1–F11.";return true;}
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
    const string EnvironmentName=@"(?:equation|align|alignat|flalign|gather|multline|aligned|alignedat|gathered|[pbBvV]?matrix|smallmatrix|array|d?cases|split)\*?";
    static readonly Regex Delimiters=new Regex(@"(?m)^[ \t]*```[^\n]*(?:\n(?s:.*?)(?:^[ \t]*```[^\n]*|(?![\s\S])))?|`[^`\n]+`|(?<!\\)(?:\\begin\{(?<env>"+EnvironmentName+@")\}(?s:.{1,4096}?)\\end\{\k<env>\}|\\\[(?s:.{1,4096}?)\\\]|\\\((?s:.{1,4096}?)\\\)|\$\$(?s:.{1,4096}?)\$\$|(?<!\$)\$(?![\s$])(?:\\\$|[^$\n]){1,4096}?(?<![\s\\])\$(?![\d$]))");
    // During streaming an unclosed code span is still literal. Hold the tail
    // of an open formula (including a split opener) until it can be typeset.
    internal static readonly Regex LiveTokens=new Regex(Delimiters.ToString()+
        @"|`[^`\n]*(?=\n|\z)|(?<pending>(?<!\\)(?:\\\z|(?:\\begin\{"+EnvironmentName+@"\}|\\\[|\\\(|\$\$)(?s:.{0,4096})\z|(?<!\$)\$(?![\s\d$])[^$\n]{0,4096}\z))");
    static readonly Regex Placeholder=new Regex(@"\uE000([0-9]+)\uE001");
    public static void Parse(string source,Action<string,string> emit,bool live=false,int columns=32){
        var formulas=new List<string>();
        string masked=(live?LiveTokens:Delimiters).Replace(source.Replace("\r","").Replace('\uE000','\uFFFD'),m=>{
            if(live && m.Groups["pending"].Success)return "";
            string v=m.Value;
            if(v.TrimStart().StartsWith("`") || formulas.Count>=128)return v;
            if(v.StartsWith(@"\begin{"))v=@"\["+v+@"\]";
            formulas.Add(v);
            return "\uE000"+(formulas.Count-1)+"\uE001";
        });
        ParseText(masked,(s,kind)=>{
            int pos=0;
            foreach(Match m in Placeholder.Matches(s)){
                if(m.Index>pos)emit(s.Substring(pos,m.Index-pos),kind);
                string v=formulas[int.Parse(m.Groups[1].Value)];
                emit(v,kind.StartsWith("cell:")?kind:v.StartsWith(@"\[") || v.StartsWith("$$")?"display":"math");
                pos=m.Index+m.Length;
            }
            if(pos<s.Length)emit(s.Substring(pos),kind);
        },live,columns);
    }
    static void ParseText(string source,Action<string,string> emit,bool live,int columns){
        string[] header=null,align=null;
        bool fenced=false,first=true;
        var lines=source.Split('\n');
        for(int i=0;i<lines.Length;i++){
            string line=lines[i];
            bool partial=live && i==lines.Length-1;
            if(line.TrimStart().StartsWith("```")){header=null;fenced=!fenced;continue;}
            if(!first)emit("\n","plain");
            first=false;
            if(fenced){emit(line,"code");continue;}
            if(header!=null){
                var values=Cells(line);
                if(values!=null || (partial && line.Trim().Length>0)){
                    if(values==null && line.Trim()=="|")continue;
                    Row(values??new[]{line.Trim()},header,align,columns,partial,false,emit);
                    continue;
                }
                header=null;
            }
            if(line.Contains("|") && i+1<lines.Length && lines[i+1].Contains("-")){
                var marks=Cells(lines[i+1]);
                var labels=Cells(line);
                if(labels!=null && marks!=null && labels.Length<=64 && labels.Length==marks.Length && marks.All(m=>Regex.IsMatch(m,@"^:?-+:?$"))){
                    header=labels;
                    align=marks.Select(m=>m.EndsWith(":")?(m.StartsWith(":")?"center":"right"):"left").ToArray();
                    Row(header,header,align,columns,false,true,emit);
                    i++;
                    continue;
                }
            }
            var heading=Regex.Match(line,@"^#{1,6} +");
            string style="plain";
            if(heading.Success){style="heading";line=line.Substring(heading.Length);}
            else if(line.StartsWith("> ")){style="quote";line="│  "+line.Substring(2);}
            else line=Regex.Replace(line,@"^(\s*)[-*+] +","$1•  ");
            Inline(line,style,partial,emit);
        }
    }
    static void Inline(string line,string style,bool partial,Action<string,string> emit){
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

    static string[] Cells(string line){
        if(!line.Contains("|"))return null;
        var cells=new List<string>();
        var value=new System.Text.StringBuilder();
        foreach(Match token in Regex.Matches(line.Trim(),@"\\.|\x60[^\x60]*\x60|[^\\|\x60]+|.")){
            if(token.Value=="|"){cells.Add(value.ToString());value.Clear();}
            else value.Append(token.Value.Replace(@"\|","|"));
        }
        if(cells.Count==0)return null;
        if(value.Length>0)cells.Add(value.ToString());
        if(cells[0]=="")cells.RemoveAt(0);
        return cells.Count==0?null:cells.Select(s=>s.Trim()).ToArray();
    }

    // Parse styles before wrapping so a line break never exposes markup.
    static List<List<Run>> Cell(string value,int width,string align,bool title,bool partial){
        var lines=new List<List<Run>>();
        var text=new System.Text.StringBuilder();
        var styles=new List<string>();
        Action flush=()=>{
            string raw=text.ToString();
            int pos=0;
            while(pos<raw.Length){
                while(pos<raw.Length && raw[pos]==' ')pos++;
                if(pos==raw.Length)break;
                int end=Math.Min(pos+width,raw.Length);
                if(end<raw.Length && raw[end]!=' '){
                    int space=raw.LastIndexOf(' ',end-1,end-pos);
                    if(space>pos)end=space;
                    else if(char.IsHighSurrogate(raw[end-1]))end--;
                }
                int gap=width-(end-pos);
                int left=align=="right"?gap:align=="center"?gap/2:0;
                var row=new List<Run>();
                if(left>0)row.Add(new Run(new string(' ',left),"grid"));
                while(pos<end){
                    int begin=pos++;
                    while(pos<end && styles[pos]==styles[begin])pos++;
                    row.Add(new Run(raw.Substring(begin,pos-begin),"grid-"+styles[begin]));
                }
                if(gap>left)row.Add(new Run(new string(' ',gap-left),"grid"));
                lines.Add(row);
            }
            text.Clear();styles.Clear();
        };
        Inline(value.Replace('\t',' '),title?"header":"plain",partial,(v,k)=>{
            int pos=0;
            foreach(Match m in Placeholder.Matches(v)){
                text.Append(v,pos,m.Index-pos);
                styles.AddRange(Enumerable.Repeat(k,m.Index-pos));
                flush();
                lines.Add(new List<Run>{new Run(m.Value,"cell:"+width+":"+align)});
                pos=m.Index+m.Length;
            }
            text.Append(v.Substring(pos));
            styles.AddRange(Enumerable.Repeat(k,v.Length-pos));
        });
        flush();
        return lines;
    }

    static void Row(string[] values,string[] header,string[] align,int columns,bool partial,bool title,Action<string,string> emit){
        int count=header.Length,width=(columns-3*(count-1))/count;
        if(width<5){
            if(title){
                Inline(string.Join(" · ",header),"bold",false,emit);
                emit("\n","plain");
            }else for(int i=0;i<Math.Min(count,values.Length);i++){
                Inline(header[i]+": ","bold",false,emit);
                Inline(values[i],"plain",partial && i==values.Length-1,emit);
                emit("\n","plain");
            }
            emit(new string('─',columns),"grid");
            return;
        }
        var cells=align.Select((a,i)=>Cell(i<values.Length?values[i]:"",width,a,title,partial && i==values.Length-1)).ToList();
        int height=Math.Max(1,cells.Max(c=>c.Count));
        for(int j=0;j<height;j++){
            if(j>0)emit("\n","plain");
            for(int i=0;i<count;i++){
                if(i>0)emit(" │ ","grid");
                if(j>=cells[i].Count)emit(new string(' ',width),"grid");
                else foreach(var run in cells[i][j])emit(run.Text,run.Style);
            }
        }
        if(title){
            emit("\n","plain");
            emit(string.Join("─┼─",Enumerable.Repeat(new string('─',width),count)),"grid");
        }
    }

    static int Unit(RichTextBox box){
        using(var font=new Font("Consolas",box.Font.SizeInPoints*.9f))
            using(var g=box.CreateGraphics())
                return Math.Max(1,(int)Math.Ceiling(g.MeasureString("0000000000",font,PointF.Empty,StringFormat.GenericTypographic).Width/10));
    }
    internal static int Columns(RichTextBox box){
        // Reserve the scrollbar even before the first overflow.
        return Math.Max(10,(box.Width-SystemInformation.VerticalScrollBarWidth-12)/Unit(box));
    }
    public static void Render(RichTextBox box,int start,string source){
        var spans=new List<Run>();
        Parse(source,(v,k)=>spans.Add(new Run(v,k)),false,Columns(box));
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
        using(var grid=new Font("Consolas",box.Font.SizeInPoints*.9f))
        using(var gridBold=new Font(grid,FontStyle.Bold))
        using(var gridItalic=new Font(grid,FontStyle.Italic))
        using(var gridStrike=new Font(grid,FontStyle.Strikeout))
        using(var mono=new Font("Consolas",box.Font.SizeInPoints)){
            for(int i=first;i<spans.Count;i++){
                Run span=spans[i];
                string v=span.Text.Substring(i==first?skip:0),kind=span.Style;
                if(kind.StartsWith("grid")){
                    box.SelectionFont=kind=="grid-bold" || kind=="grid-header"?gridBold:
                        kind=="grid-italic"?gridItalic:kind=="grid-strike"?gridStrike:grid;
                    box.SelectionColor=kind=="grid" || kind=="grid-header" || kind=="grid-code"?
                        Palette.Visible(Card.Sky,Card.Surface):Palette.TextOn(Card.Surface);
                    box.SelectedText=v;
                    span.End=box.SelectionStart;
                    continue;
                }
                bool cell=kind.StartsWith("cell:");
                if(cell || kind=="math" || kind=="display"){
                    int n=v.StartsWith("$") && !v.StartsWith("$$")?1:2;
                    if(Equations.Insert(box,v.Substring(n,v.Length-2*n),v.StartsWith("$$") || v.StartsWith(@"\["),
                        cell?int.Parse(kind.Split(':')[1])*Unit(box):0,cell?kind.Split(':')[2]:"left")){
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
        Markdown.Parse(value,(v,k)=>next.Add(new Markdown.Run(v,k)),live,Markdown.Columns(box));
        int i=0,skip=0,offset=start;
        while(i<previous.Count && i<next.Count){
            var a=previous[i];var b=next[i];
            if(a.Style!=b.Style)break;
            if(a.Text!=b.Text){
                if(!a.Style.StartsWith("cell:") && a.Style!="math" && a.Style!="display" && b.Text.StartsWith(a.Text,StringComparison.Ordinal)){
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

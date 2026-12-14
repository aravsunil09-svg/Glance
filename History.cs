using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Text;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

internal sealed class ChatRecord {
    [ScriptIgnore] public string FilePath;
    [ScriptIgnore] public DateTime Updated;
    public string Destination,Model,Picture;
    public int ProviderId;
    public List<string[]> Turns=new List<string[]>();
    public override string ToString(){
        return Updated.ToLocalTime().ToString("MMM d  HH:mm")+"   "+Provider.Names[ProviderId]+"   "+Turns[0][0].Replace("\r"," ").Replace("\n"," ");
    }
    internal bool Matches(Provider p){
        return p!=null && ProviderId==p.Index && Destination==p.Url;
    }
    internal string Transcript(){
        var text=new StringBuilder();
        foreach(var pair in Turns)text.AppendLine(pair[0]).AppendLine().AppendLine(pair[1]).AppendLine();
        return text.ToString();
    }
}
internal sealed class HistoryOptions {
    public int Mode; // 0 off, 1 text, 2 text and crop
    public int Days=30;
    public bool Incognito;
    internal bool Enabled {get{return Mode!=0 && !Incognito;}}
}
internal static class Archive {
    internal static string Folder {get{return Path.Combine(Path.GetDirectoryName(Provider.FileName),"history");}}
    static string Config {get{return Path.Combine(Folder,"preferences.json");}}
    static JavaScriptSerializer Serializer(){return new JavaScriptSerializer{MaxJsonLength=Int32.MaxValue};}
    internal static HistoryOptions Options(){
        try{
            if(File.Exists(Config)){
                var x=Serializer().Deserialize<HistoryOptions>(File.ReadAllText(Config));
                if(x!=null && x.Mode>=0 && x.Mode<=2 && (x.Days==7 || x.Days==30 || x.Days==90))return x;
            }
        }catch(Exception){}
        return new HistoryOptions();
    }
    static void Replace(string path,byte[] data){
        Directory.CreateDirectory(Folder);
        string tmp=Path.Combine(Folder,Guid.NewGuid().ToString("N")+".tmp");
        try{
            File.WriteAllBytes(tmp,data);
            if(File.Exists(path))File.Replace(tmp,path,null);
            else File.Move(tmp,path);
        }finally{File.Delete(tmp);}
    }
    internal static void Configure(HistoryOptions options){
        Replace(Config,Encoding.UTF8.GetBytes(Serializer().Serialize(options)));
        Prune();
    }
    static string[] Files(){
        return Directory.Exists(Folder)?Directory.GetFiles(Folder,"*.chat"):new string[0];
    }
    internal static void Prune(){
        var cutoff=DateTime.UtcNow.AddDays(-Options().Days);
        foreach(string file in Files())if(File.GetLastWriteTimeUtc(file)<=cutoff)File.Delete(file);
    }
    internal static void Clear(){
        foreach(string path in Files())File.Delete(path);
    }
    internal static bool Save(ChatRecord record,Provider provider,byte[] png,bool incognito){
        var opt=Options();
        if(incognito || !opt.Enabled)return false;
        Prune();
        if(record.FilePath!=null && (!File.Exists(record.FilePath) || !record.Matches(provider)))
            throw new InvalidOperationException("This saved chat is no longer available.");
        record.ProviderId=provider.Index;
        record.Destination=provider.Url;
        record.Model=provider.Model;
        record.Picture=opt.Mode==2 && png!=null?Convert.ToBase64String(png):null;
        string path=record.FilePath??Path.Combine(Folder,Guid.NewGuid().ToString("N")+".chat");
        var bytes=Encoding.UTF8.GetBytes(Serializer().Serialize(record));
        Replace(path,ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser));
        record.FilePath=path;
        return true;
    }
    internal static ChatRecord Read(string path){
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
        var item=Serializer().Deserialize<ChatRecord>(Encoding.UTF8.GetString(bytes));
        item.FilePath=path;item.Updated=File.GetLastWriteTimeUtc(path);
        return item;
    }
    internal static List<ChatRecord> ListChats(out int unreadable){
        Prune();
        unreadable=0;
        var chats=new List<ChatRecord>();
        foreach(var path in Files()){
            try{
                var chat=Read(path);
                if(chat.Picture!=null)chat.Picture="";
                chats.Add(chat);
            }catch(Exception){unreadable++;}
        }
        chats.Sort((a,b)=>b.Updated.CompareTo(a.Updated));
        return chats;
    }
    internal static ChatRecord Browse(Card owner,Provider provider,Action<Card> inspect=null){
        var opt=Options();
        var chats=new List<ChatRecord>();
        ChatRecord selected=null;
        using(var c=new Card("Chat history",642)){
            var mode=c.ActionButton("",24,92,207,false);
            var days=c.ActionButton("",239,92,217,false);
            var privacy=c.ActionButton("",24,141,207,false);
            var apply=c.ActionButton("Apply settings",239,141,217,true);
            var info=c.LabelAt("",24,190,false,432,44);
            var search=c.Field(236,432,"Search questions and replies");
            var list=c.Add(new ListBox{BorderStyle=BorderStyle.None,IntegralHeight=false,HorizontalScrollbar=true},24,284,432,104);
            list.DrawMode=DrawMode.OwnerDrawFixed;
            list.ItemHeight=c.Px(32);
            list.DrawItem+=(s,e)=>{
                if(e.Index<0)return;
                bool chosen=(e.State & DrawItemState.Selected)!=0;
                Color bg=chosen?Palette.Mix(Card.Surface,Card.Sky,.24):Card.Surface;
                using(var fill=new SolidBrush(bg))e.Graphics.FillRectangle(fill,e.Bounds);
                var rect=Rectangle.Inflate(e.Bounds,-c.Px(7),0);
                TextRenderer.DrawText(e.Graphics,list.Items[e.Index].ToString(),c.Font,rect,Palette.TextOn(bg),
                    TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
            };
            var meta=c.LabelAt("",24,397,false,432,26);
            var body=c.Add(new TextBox{ReadOnly=true,Multiline=true,BorderStyle=BorderStyle.None,ScrollBars=ScrollBars.Vertical},24,428,432,137);
            var delete=c.ActionButton("Delete",24,580,94,false);
            var clear=c.ActionButton("Clear all",126,580,110,false);
            var resume=c.ActionButton("Continue",305,580,151,true);
            Action refresh=()=>{
                mode.Text=new[]{"History off","Save text","Save text + crop"}[opt.Mode];
                days.Text="Expire after "+opt.Days+" days";
                privacy.Text=opt.Incognito?"Incognito on":"Incognito off";
                privacy.Primary=opt.Incognito;privacy.Invalidate();
                info.Text=opt.Incognito?"Incognito pauses local saving. Existing chats remain until expiry.":
                    "Encrypted on this device. Expiry runs from the last saved reply.";
            };
            Action filter=()=>{
                list.Items.Clear();
                var term=search.Text.Trim();
                foreach(var chat in chats)
                    if(term=="" || chat.Transcript().IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)list.Items.Add(chat);
                list.SelectedIndex=list.Items.Count>0?0:-1;
                if(list.SelectedIndex<0){
                    meta.Text=chats.Count>0?"No matching chats":"No saved chats";
                    body.Clear();delete.Enabled=resume.Enabled=false;
                }
            };
            Action load=()=>{
                try{
                    int unreadable;
                    chats=ListChats(out unreadable);
                    if(unreadable>0)info.Text=unreadable+" saved chats could not be decrypted.";
                    filter();
                }catch(Exception){info.Text="Could not read chat history.";}
            };
            list.SelectedIndexChanged+=(s,e)=>{
                var item=list.SelectedItem as ChatRecord;
                if(item==null)return;
                body.Text=item.Transcript();
                meta.Text=(item.Picture==null?"Text only":"View crop")+"   /   "+item.Model;
                meta.Cursor=item.Picture==null?Cursors.Default:Cursors.Hand;
                resume.Enabled=delete.Enabled=true;
            };
            meta.Click+=(s,e)=>{
                var item=list.SelectedItem as ChatRecord;
                if(item==null || item.Picture==null)return;
                try{
                    using(var stream=new MemoryStream(Convert.FromBase64String(Read(item.FilePath).Picture)))
                    using(var image=new Bitmap(stream))
                    using(var popup=new Card("Saved crop",456)){
                        popup.Opacity=1;
                        popup.Add(new PictureBox{Image=image,SizeMode=PictureBoxSizeMode.Zoom},20,90,440,342);
                        popup.ShowDialog(c);
                    }
                }catch(Exception){info.Text="Crop unavailable.";}
            };
            search.TextChanged+=(s,e)=>filter();
            mode.Click+=(s,e)=>{opt.Mode=(opt.Mode+1)%3;refresh();};
            days.Click+=(s,e)=>{opt.Days=opt.Days==7?30:opt.Days==30?90:7;refresh();};
            privacy.Click+=(s,e)=>{opt.Incognito=!opt.Incognito;refresh();};
            apply.Click+=(s,e)=>{
                if(opt.Days<Options().Days && chats.Count>0 && MessageBox.Show(c,"Delete chats older than "+opt.Days+" days now?","Shorter retention",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                try{Configure(opt);info.Text="History settings saved.";load();}
                catch(Exception){info.Text="Could not apply history settings.";}
            };
            delete.Click+=(s,e)=>{
                var item=list.SelectedItem as ChatRecord;
                if(item==null || MessageBox.Show(c,"Delete this saved chat?","Chat history",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                try{File.Delete(item.FilePath);load();}catch(Exception){info.Text="Could not delete chat.";}
            };
            clear.Click+=(s,e)=>{
                if(MessageBox.Show(c,"Delete every saved chat and crop from this device?","Chat history",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                try{Clear();load();}catch(Exception){info.Text="Could not clear history.";}
            };
            resume.Click+=(s,e)=>{
                var saved=Options();
                if(saved.Incognito!=opt.Incognito || saved.Days!=opt.Days || saved.Mode!=opt.Mode){
                    info.Text="Apply your history settings before continuing.";return;
                }
                var item=list.SelectedItem as ChatRecord;
                if(item==null)return;
                if(!item.Matches(provider)){info.Text="Save the original connection in Settings before continuing this chat.";return;}
                try{Prune();selected=Read(item.FilePath);c.Close();}
                catch(Exception){info.Text="Chat expired or unavailable.";load();}
            };
            refresh();load();
            if(inspect!=null)inspect(c);
            c.ShowDialog(owner);
        }
        return selected;
    }
}

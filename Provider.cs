using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

public class Provider {
    public static readonly string[] Names = {"OpenAI", "OpenRouter", "Ollama (local)", "Custom", ChatPlan.Name, "Google Gemini", "Anthropic Claude"};
    public static readonly string[] Urls = {
        "https://api.openai.com/v1/chat/completions",
        "https://openrouter.ai/api/v1/chat/completions",
        "http://127.0.0.1:11434/v1/chat/completions", "", "",
        "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions",
        "https://api.anthropic.com/v1/chat/completions"
    };
    public static readonly string[] Models = {"gpt-5.4-mini", "openai/gpt-5.4-mini", "llama3.2-vision", "", "Automatic", "gemini-4-hydrogen", "claude-sonnet-5-5"};
    public int Index;
    public string Url, Model, Key;
    public static string FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Glance","connection.dat");
    static readonly HttpClient Client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) {Timeout=TimeSpan.FromSeconds(120)};
    public void Validate() {
        if(Index==4){
            if(Url!="" || Model!=Models[4] || !String.IsNullOrEmpty(Key))throw new ArgumentException("ChatGPT uses Codex sign-in only.");
            return;
        }
        Uri u;
        if (!Uri.TryCreate(Url, UriKind.Absolute, out u) || u.UserInfo.Length>0 ||
            !(u.Scheme=="https" || (u.Scheme=="http" && u.IsLoopback)))
            throw new ArgumentException("Use HTTPS or a local loopback HTTP endpoint.");
        if (Index<0 || Index>=Names.Length || (Index!=3 && Url!=Urls[Index]))
            throw new ArgumentException("Select a valid provider.");
        if (String.IsNullOrWhiteSpace(Model)) throw new ArgumentException("Enter a vision model ID.");
        if ((Index<2 || Index>=5) && String.IsNullOrWhiteSpace(Key)) throw new ArgumentException("Enter your provider API key.");
    }
    public void Save() {
        Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(FileName));
        byte[] data=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(this));
        File.WriteAllBytes(FileName,ProtectedData.Protect(data,null,DataProtectionScope.CurrentUser));
    }
    public static Provider Load() {
        if (!File.Exists(FileName)) return null;
        var data=ProtectedData.Unprotect(File.ReadAllBytes(FileName),null,DataProtectionScope.CurrentUser);
        var p=new JavaScriptSerializer().Deserialize<Provider>(Encoding.UTF8.GetString(data));
        p.Validate();
        return p;
    }
    public string Body(string question, byte[] png,List<string[]> history=null) {
        var content=new List<object>();
        content.Add(new {type="text",text=question});
        if(png!=null)content.Add(new {type="image_url",image_url=new {url="data:image/png;base64,"+Convert.ToBase64String(png)}});
        var messages=new List<object>();
        if(history!=null)foreach(var pair in history){
            messages.Add(new {role="user",content=pair[0]});
            messages.Add(new {role="assistant",content=pair[1]});
        }
        messages.Add(new {role="user",content=content});
        var payload=new Dictionary<string,object>{{"model",Model},{"stream",true},{"messages",messages}};
        if(Index==6)payload.Add("max_tokens",8192);
        return new JavaScriptSerializer { MaxJsonLength=Int32.MaxValue }.Serialize(payload);
    }
    public class Reply { public Choice[] choices {get;set;} }
    public class Choice { public Message delta {get;set;} public Message message {get;set;} }
    public class Message { public string content {get;set;} }
    public async Task<string> Ask(string question,byte[] png,CancellationToken token,List<string[]> history=null,Action<string> update=null) {
        Validate();
        if(Index==4){
            if(history!=null && history.Count>0)
                question="Earlier question/answer pairs for this crop (context only): "+new JavaScriptSerializer().Serialize(history)+"\nCurrent question: "+question;
            return await ChatPlan.Request(question,png,token,update);
        }
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token))
        using (var req=new HttpRequestMessage(HttpMethod.Post,Url)) {
            if (!String.IsNullOrEmpty(Key)) req.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",Key);
            req.Content=new StringContent(Body(question,png,history),Encoding.UTF8,"application/json");
            timeout.CancelAfter(TimeSpan.FromMinutes(2));
            using (var res=await Client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,timeout.Token))
            using (timeout.Token.Register(()=>res.Dispose())) {
                if (!res.IsSuccessStatusCode) {
                    int code=(int)res.StatusCode;
                    throw new InvalidOperationException("HTTP "+code+"  "+(code==401 || code==403 ? "Check your API key and model access." : code==429 ? "Rate limit reached. Check quota or retry later." : "Check the endpoint, vision model ID and image size."));
                }
                if(res.Content.Headers.ContentType!=null && String.Equals(res.Content.Headers.ContentType.MediaType,"text/event-stream",StringComparison.OrdinalIgnoreCase)){
                    var json=new JavaScriptSerializer();
                    var text=new StringBuilder();
                    using(var reader=new StreamReader(await res.Content.ReadAsStreamAsync())){
                        while(true){
                            string line=await reader.ReadLineAsync();
                            if(line==null)throw new InvalidOperationException("Stream interrupted. Please retry.");
                            if(!line.StartsWith("data:"))continue;
                            string data=line.Substring(5).Trim();
                            if(data=="[DONE]")break;
                            var item=json.Deserialize<Reply>(data);
                            if(item==null || item.choices==null)throw new InvalidOperationException("Provider stream failed.");
                            if(item.choices.Length==0 || item.choices[0].delta==null)continue;
                            string chunk=item.choices[0].delta.content;
                            if(String.IsNullOrEmpty(chunk))continue;
                            text.Append(chunk);
                            if(update!=null)update(chunk);
                        }
                    }
                    if(text.ToString().Trim().Length==0)throw new InvalidOperationException("No text returned.");
                    return text.ToString();
                }
                var reply=new JavaScriptSerializer().Deserialize<Reply>(await res.Content.ReadAsStringAsync());
                if(reply==null || reply.choices==null || reply.choices.Length==0 || reply.choices[0].message==null ||
                   String.IsNullOrWhiteSpace(reply.choices[0].message.content))
                    throw new InvalidOperationException("No text returned. Check your model supports images.");
                return reply.choices[0].message.content;
            }
        }
    }
}

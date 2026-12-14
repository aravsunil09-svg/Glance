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
    static readonly HttpClient Client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) {Timeout=Timeout.InfiniteTimeSpan};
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
    // Report actionable categories, never raw provider errors (which can echo secrets).
    internal static string GeminiError(int code,string detail){
        string prefix="Gemini HTTP "+code+". ";
        string message=(detail??"").ToLowerInvariant();
        if(code==503)return prefix+"Service busy or unavailable. Try later.";
        if(code==429)return prefix+"Check this model's quota in AI Studio or try again later.";
        if(code==401 || message.Contains("api_key_invalid") || message.Contains("api key not valid") || message.Contains("api_key_expired"))
            return prefix+"Paste a valid AI Studio key without a Bearer prefix.";
        if(message.Contains("free tier") || message.Contains("location is not supported"))
            return prefix+"Check regional availability and project tier in AI Studio.";
        if(code==403)return prefix+"Check key restrictions and Gemini API access in AI Studio.";
        if(code==404)return prefix+"Model unavailable. Check the model ID in AI Studio.";
        if(code==400)return prefix+"Check the model ID, API key and image format.";
        if(code>=500)return prefix+"Google service unavailable. Retry later.";
        return prefix+"Check your Google AI Studio project.";
    }
    internal static HttpRequestMessage ModelLookup(string model,string key){
        if(!System.Text.RegularExpressions.Regex.IsMatch(model,@"\A[a-zA-Z0-9][a-zA-Z0-9._-]*\z"))
            throw new ArgumentException("Enter just the model ID, without models/ or a URL.");
        if(!System.Text.RegularExpressions.Regex.IsMatch(key,@"\A[A-Za-z0-9_-]+\z"))
            throw new ArgumentException("Paste the API key from Google AI Studio without a Bearer prefix.");
        var req=new HttpRequestMessage(HttpMethod.Get,"https://generativelanguage.googleapis.com/v1beta/models/"+model);
        req.Headers.Add("x-goog-api-key",key);
        return req;
    }
    internal static async Task<string> CheckGemini(string model,string key,CancellationToken token){
        using(var req=ModelLookup(model,key))
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token)){
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            using(var response=await Client.SendAsync(req,timeout.Token)){
                var body=await response.Content.ReadAsStringAsync();
                if(!response.IsSuccessStatusCode)return GeminiError((int)response.StatusCode,body);
                var info=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(body);
                if(info==null || !info.ContainsKey("name"))return "Google did not return a model. Check the model ID.";
                return "Google accepted the key and found the model. Generation quota was not tested.";
            }
        }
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
    // Retry only explicit HTTP 503 responses. Once accepted, a generation
    // may already be billable even if the stream later times out.
    internal static TimeSpan Backoff(int attempt,System.Net.Http.Headers.RetryConditionHeaderValue after){
        var wait=TimeSpan.FromSeconds(2<<attempt)+TimeSpan.FromMilliseconds(Guid.NewGuid().ToByteArray()[0]*3);
        if(after!=null){
            var minimum=after.Delta??(after.Date.Value-DateTimeOffset.UtcNow);
            if(minimum>wait)wait=minimum;
        }
        return wait;
    }
    internal async Task<HttpResponseMessage> Send(HttpClient client,string body,CancellationToken token,
            Action<int> retry,Func<TimeSpan,CancellationToken,Task> delay){
        for(int attempt=0;;attempt++){
            token.ThrowIfCancellationRequested();
            using(var req=new HttpRequestMessage(HttpMethod.Post,Url)){
                if(!String.IsNullOrEmpty(Key))req.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",Key);
                req.Content=new StringContent(body,Encoding.UTF8,"application/json");
                var response=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,token);
                if(Index!=5 || (int)response.StatusCode!=503 || attempt>=2)return response;
                var wait=Backoff(attempt,response.Headers.RetryAfter);
                if(wait>TimeSpan.FromSeconds(60))return response;
                response.Dispose();
                if(retry!=null)retry(attempt+1);
                await delay(wait,token);
            }
        }
    }
    public async Task<string> Ask(string question,byte[] png,CancellationToken token,List<string[]> history=null,Action<string> update=null,Action<int> retry=null) {
        Validate();
        if(Index==4){
            if(history!=null && history.Count>0)
                question="Earlier question/answer pairs for this crop (context only): "+new JavaScriptSerializer().Serialize(history)+"\nCurrent question: "+question;
            return await ChatPlan.Request(question,png,token,update);
        }
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token)){
            timeout.CancelAfter(TimeSpan.FromMinutes(Index==5?5:2));
            try{
                using(var res=await Send(Client,Body(question,png,history),timeout.Token,retry,Task.Delay))
                using(timeout.Token.Register(()=>res.Dispose())){
                    return await ReadReply(res,timeout,update);
                }
            }catch(Exception){
                token.ThrowIfCancellationRequested();
                if(timeout.IsCancellationRequested){
                    if(Index==5)throw new InvalidOperationException("Gemini timed out after 5 min without progress.");
                    throw new OperationCanceledException();
                }
                throw;
            }
        }
    }
    async Task<string> ReadReply(HttpResponseMessage res,CancellationTokenSource timeout,Action<string> update){
        if(Index==5)timeout.CancelAfter(TimeSpan.FromMinutes(5));
        if (!res.IsSuccessStatusCode) {
            int code=(int)res.StatusCode;
            if(Index==5 && code==503)throw new InvalidOperationException(GeminiError(code,null));
            if(Index==5)throw new InvalidOperationException(GeminiError(code,await res.Content.ReadAsStringAsync()));
            throw new InvalidOperationException("HTTP "+code+"  "+(code==401 || code==403 ? "Check your API key and model access." : code==429 ? "Rate limit reached. Check quota or retry later." : "Check the endpoint, vision model ID and image size."));
        }
        if(res.Content.Headers.ContentType!=null && String.Equals(res.Content.Headers.ContentType.MediaType,"text/event-stream",StringComparison.OrdinalIgnoreCase)){
            var json=new JavaScriptSerializer();
            var text=new StringBuilder();
            using(var reader=new StreamReader(await res.Content.ReadAsStreamAsync())){
                while(true){
                    string line=await reader.ReadLineAsync();
                    if(line==null)throw new InvalidOperationException("Stream interrupted. Please retry.");
                    if(Index==5)timeout.CancelAfter(TimeSpan.FromMinutes(5));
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

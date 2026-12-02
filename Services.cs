using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Web;
using System.Web.Script.Serialization;
using System.Diagnostics;

public class Entry {
    public string Kind, Text, Day, Mood;
    public decimal Amount;
    public bool Done;
}
public class Book {
    public List<Entry> Entries = new List<Entry>();
    public bool Floating, LevelHud=true, LightHud=true;
    public long FocusEnd; public int FocusLeft;
    public bool Whisper; public string Model="", Persona="Muse", Client="", Secret="", Refresh="", Voice="";
    public List<string> Keys=new List<string>(); public string GeminiModel="gemini-flash-latest";
    public bool Ollama, AutoScreen, Mute, NoClips, NoTracking, AutoBreak=true; public bool InstallAsked; public int FocusMinutes=25, Pomodoros, Water, Limit; public string LimitWarned=""; public long BreakEnd; public string PomodoroDay="";
    public List<string> Links=new List<string>(),Zones=new List<string>(),Pins=new List<string>(),Shelf=new List<string>();
    public string City="กรุงเทพมหานคร"; public double Lat=13.7563, Lon=100.5018; public bool Fahrenheit; public Dictionary<string,Dictionary<string,int>> Usage=new Dictionary<string,Dictionary<string,int>>();
}
public static class Services {
    public static JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength=8388608 };
    public static readonly string Dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NocturneHelper");
    static readonly string FileName=Path.Combine(Dir,"notebook.dat");
    public static Book Load() {
        if(!File.Exists(FileName)) return new Book();
        return Json.Deserialize<Book>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(FileName),null,DataProtectionScope.CurrentUser)));
    }
    public static void Save(Book book) {
        Directory.CreateDirectory(Dir);
        string temp=FileName+".tmp";
        File.WriteAllBytes(temp,ProtectedData.Protect(Encoding.UTF8.GetBytes(Json.Serialize(book)),null,DataProtectionScope.CurrentUser));
        if(File.Exists(FileName)) File.Replace(temp,FileName,FileName+".bak",true); else File.Move(temp,FileName);
    }
    public static void Open(string url) { Process.Start(new ProcessStartInfo(url){UseShellExecute=true}); }
    static readonly HttpClient Http=new HttpClient(){Timeout=TimeSpan.FromSeconds(90)};
    static readonly HttpClient Local=new HttpClient(new HttpClientHandler {UseProxy=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromMinutes(3)};
    public static async Task<dynamic> Request(string uri,HttpContent body=null,string token=null) {
        using(var req=new HttpRequestMessage(body==null?HttpMethod.Get:HttpMethod.Post,uri)) {
            req.Content=body;
            if(token!=null) req.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",token);
            var client=new Uri(uri).IsLoopback?Local:Http;
            using(var res=await client.SendAsync(req)) {
                if(!res.IsSuccessStatusCode) throw new Exception("บริการตอบ HTTP "+(int)res.StatusCode+" · ตรวจการเชื่อมต่อ สิทธิ์ หรือโมเดลที่เลือก");
                return Json.DeserializeObject(await res.Content.ReadAsStringAsync());
            }
        }
    }
    public static async Task<string[]> Models() {
        dynamic data=await Request("http://127.0.0.1:11434/api/tags");
        return ((object[])data["models"]).Cast<IDictionary<string,object>>().Select(m=>(string)m["name"]).ToArray();
    }
    public static async Task<string> Chat(Book book,string system,List<KeyValuePair<string,string>> turns,string text,string image) {
        if(book.Ollama) {
            if(String.IsNullOrEmpty(book.Model)) throw new Exception("เปิด ตั้งค่า แล้วเลือกโมเดล Ollama ในเครื่อง");
            var messages=new List<object>{new {role="system",content=system}};
            foreach(var t in turns) messages.Add(new {role=t.Key,content=t.Value});
            if(image==null) messages.Add(new {role="user",content=text}); else messages.Add(new {role="user",content=text,images=new[]{image}});
            var body=new StringContent(Json.Serialize(new {model=book.Model,messages=messages,stream=false}),Encoding.UTF8,"application/json");
            dynamic data=await Request("http://127.0.0.1:11434/api/chat",body);
            return (string)data["message"]["content"];
        }
        var contents=new List<object>();
        foreach(var t in turns) contents.Add(new {role=t.Key=="assistant"?"model":"user",parts=new object[]{new {text=t.Value}}});
        var parts=new List<object>{new {text=text}};
        if(image!=null) parts.Add(new {inline_data=new {mime_type="image/jpeg",data=image}});
        contents.Add(new {role="user",parts=parts});
        var reply=(IDictionary<string,object>)Json.DeserializeObject(await Gemini(book.Keys,"models/"+Uri.EscapeDataString(book.GeminiModel)+":generateContent",
            await GeminiWithConfig(book,Json.Serialize(new {system_instruction=new {parts=new[]{new {text=system}}},contents=contents,
                generationConfig=new {maxOutputTokens=1024,thinkingConfig=new {thinkingBudget=0}}}),
                Json.Serialize(new {system_instruction=new {parts=new[]{new {text=system}}},contents=contents}))));
        object found;
        if(!reply.TryGetValue("candidates",out found) || ((object[])found).Length==0) throw new Exception("Gemini ไม่ตอบคำถามนี้ · ลองเปลี่ยนคำถาม");
        var first=(IDictionary<string,object>)((object[])found)[0];
        if(!first.TryGetValue("content",out found) || !((IDictionary<string,object>)found).TryGetValue("parts",out found)) throw new Exception("Gemini หยุดตอบ ("+(first.ContainsKey("finishReason")?first["finishReason"]:"ไม่ทราบเหตุ")+")");
        return String.Concat(((object[])found).Cast<IDictionary<string,object>>().Where(x=>x.ContainsKey("text") && !x.ContainsKey("thought")).Select(x=>(string)x["text"])).Trim();
    }
    // Thinking is off for short assistant replies (it multiplies output tokens); models that refuse that setting get the plain request instead.
    static async Task<string> GeminiWithConfig(Book book,string lean,string plain) {
        string path="models/"+Uri.EscapeDataString(book.GeminiModel)+":generateContent";
        try {return await Gemini(book.Keys,path,lean);}
        catch(Exception ex) {if(ex.Message.IndexOf("hinking",StringComparison.Ordinal)<0) throw;}
        return await Gemini(book.Keys,path,plain);
    }
    static int keyIndex;
    // Tries each key in turn, starting from the one that last worked; only quota and key errors move on to the next key.
    public static async Task<string> Gemini(IList<string> keys,string path,string body) {
        if(keys==null || keys.Count==0) throw new Exception("ใส่ Gemini API key ใน ตั้งค่า → สมองของผู้ช่วย ก่อน");
        string last="";int wait=0;bool noFreeQuota=false;
        for(int i=0;i<keys.Count;i++) for(int attempt=0;;attempt++) {
            int index=(keyIndex+i)%keys.Count;
            using(var req=new HttpRequestMessage(body==null?HttpMethod.Get:HttpMethod.Post,"https://generativelanguage.googleapis.com/v1beta/"+path)) {
                if(body!=null) req.Content=new StringContent(body,Encoding.UTF8,"application/json");
                req.Headers.Add("x-goog-api-key",keys[index]);
                using(var res=await Http.SendAsync(req)) {
                    string text=await res.Content.ReadAsStringAsync(); int code=(int)res.StatusCode;
                    if(res.IsSuccessStatusCode) {if(keys.Count>1) keyIndex=index; return text;}
                    try {last=(string)((dynamic)Json.DeserializeObject(text))["error"]["message"];} catch {last="HTTP "+code;}
                    // Google overloaded: same key, wait a moment, at most twice.
                    if(code>=500 && attempt<2) {await Task.Delay(1500*(attempt+1));continue;}
                    if(code>=500) throw new Exception("เซิร์ฟเวอร์ Gemini ไม่ว่าง (HTTP "+code+") · ลองใหม่อีกสักครู่ หรือเปลี่ยนเป็นรุ่น flash-lite ในตั้งค่า");
                    if(code==429){var delay=System.Text.RegularExpressions.Regex.Match(text,"\"retryDelay\"\\s*:\\s*\"(\\d+)");if(delay.Success)wait=Math.Max(wait,Int32.Parse(delay.Groups[1].Value));if(text.Contains("limit: 0"))noFreeQuota=true;}
                    if(code!=429 && code!=401 && code!=403 && !(code==400 && text.Contains("API_KEY"))) throw new Exception("Gemini: "+last);
                    break; // quota or key problem: try the next key
                }
            }
        }
        if(noFreeQuota) throw new Exception("รุ่นนี้ไม่มีโควตาฟรีสำหรับคีย์นี้ · ไปที่ ตั้งค่า → โหลดรายชื่อโมเดล แล้วเลือกรุ่น flash หรือ flash-lite");
        if(wait>0) throw new Exception("ส่งถี่เกินโควตาต่อนาทีของ Gemini · รอประมาณ "+wait+" วินาทีแล้วถามใหม่"+(keys.Count>1?"":" หรือเพิ่มคีย์สำรองในตั้งค่า"));
        throw new Exception((keys.Count>1?"Gemini API key ทั้ง "+keys.Count+" ตัว":"Gemini API key นี้")+"ใช้ไม่ได้หรือโควตาหมด · "+last);
    }
    public static async Task<string[]> GeminiModels(IList<string> keys) {
        var data=(IDictionary<string,object>)Json.DeserializeObject(await Gemini(keys,"models?pageSize=200",null));
        return ((object[])data["models"]).Cast<IDictionary<string,object>>()
            .Where(m=>m.ContainsKey("supportedGenerationMethods") && ((object[])m["supportedGenerationMethods"]).Contains("generateContent") && ((string)m["name"]).Contains("gemini"))
            .Select(m=>((string)m["name"]).Substring("models/".Length)).ToArray();
    }
    public static string CleanKey(string raw,IList<string> keys) {
        string key=(raw??"").Trim();
        if(key.Length<20 || key.Length>200 || key.Any(c=>c<'!' || c>'~')) throw new Exception("คีย์ไม่ถูกต้อง · คัดลอกจาก Google AI Studio ทั้งบรรทัด");
        if(keys.Contains(key)) throw new Exception("มีคีย์นี้อยู่แล้ว");
        return key;
    }
    public static string Mask(string key) {return key.Length<12?"••••":key.Substring(0,4)+" •••• "+key.Substring(key.Length-4);}
    static string Nonce() {
        byte[] bytes=new byte[32]; using(var rng=RandomNumberGenerator.Create()) rng.GetBytes(bytes); return Url64(bytes);
    }
    static string Url64(byte[] bytes) {return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');}
    const string TokenUrl="https://oauth2.googleapis.com/token";
    public static async Task<string> Connect(string id,string secret) {
        string state=Nonce(), verifier=Nonce(), challenge;
        using(var sha=SHA256.Create()) challenge=Url64(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
        var listener=new TcpListener(IPAddress.Loopback,0); listener.Start();
        try {
            var redirect="http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port+"/";
            var query=HttpUtility.ParseQueryString("");
            query["client_id"]=id; query["response_type"]="code"; query["redirect_uri"]=redirect;
            query["scope"]="https://www.googleapis.com/auth/gmail.metadata https://www.googleapis.com/auth/calendar.events.readonly";
            query["access_type"]="offline"; query["prompt"]="consent"; query["state"]=state;
            query["code_challenge"]=challenge; query["code_challenge_method"]="S256";
            Open("https://accounts.google.com/o/oauth2/v2/auth?"+query);
            var accept=listener.AcceptTcpClientAsync();
            if(await Task.WhenAny(accept,Task.Delay(120000))!=accept) throw new Exception("หมดเวลาลงชื่อเข้าใช้");
            using(var socket=await accept) using(var stream=socket.GetStream()) {
                byte[] bytes=new byte[8192]; int length=0;
                while(length<bytes.Length && !Encoding.ASCII.GetString(bytes,0,length).Contains("\r\n")) {
                    var read=stream.ReadAsync(bytes,length,bytes.Length-length);
                    if(await Task.WhenAny(read,Task.Delay(5000))!=read) throw new Exception("หมดเวลารับคำตอบ");
                    int n=await read; if(n==0) break; length+=n;
                }
                var parts=Encoding.ASCII.GetString(bytes,0,length).Split(' ');
                if(parts.Length<3 || parts[0]!="GET" || !parts[1].StartsWith("/?")) throw new Exception("คำตอบลงชื่อเข้าใช้ไม่ถูกต้อง");
                var values=HttpUtility.ParseQueryString(parts[1].Substring(2));
                byte[] reply=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nConnection: close\r\nContent-Type: text/plain\r\n\r\nReturn to Nocturne to see the result.");
                await stream.WriteAsync(reply,0,reply.Length);
                if(values["state"]!=state || String.IsNullOrEmpty(values["code"])) throw new Exception("ไม่ได้รับสิทธิ์จาก Google");
                dynamic data=await Request(TokenUrl,new FormUrlEncodedContent(new Dictionary<string,string>{{"code",values["code"]},{"redirect_uri",redirect},{"code_verifier",verifier},{"client_id",id},{"client_secret",secret},{"grant_type","authorization_code"}}));
                return (string)data["refresh_token"];
            }
        } finally {listener.Stop();}
    }
    static async Task<string> Token(Book book) {
        if(String.IsNullOrEmpty(book.Refresh)) throw new Exception("เชื่อมบัญชี Google ที่หน้าแอปก่อน");
        dynamic auth=await Request(TokenUrl,new FormUrlEncodedContent(new Dictionary<string,string>{{"client_id",book.Client},{"client_secret",book.Secret},{"refresh_token",book.Refresh},{"grant_type","refresh_token"}}));
        return (string)auth["access_token"];
    }
    // Each event is {yyyy-MM-dd, HH:mm or "" for all-day, title} in local time.
    public static async Task<List<string[]>> Events(Book book,DateTime from,DateTime? to,int max) {
        string token=await Token(book);
        dynamic data=await Request("https://www.googleapis.com/calendar/v3/calendars/primary/events?singleEvents=true&orderBy=startTime&maxResults="+max+"&timeMin="+Uri.EscapeDataString(from.ToUniversalTime().ToString("o"))
            +(to.HasValue?"&timeMax="+Uri.EscapeDataString(to.Value.ToUniversalTime().ToString("o")):""),null,token);
        var list=new List<string[]>();
        if(data.ContainsKey("items")) foreach(dynamic ev in data["items"]) {
            dynamic start=ev["start"]; bool timed=start.ContainsKey("dateTime");
            DateTime at=timed?DateTimeOffset.Parse((string)start["dateTime"],System.Globalization.CultureInfo.InvariantCulture).LocalDateTime:DateTime.ParseExact((string)start["date"],"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
            list.Add(new[]{at.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture),timed?at.ToString("HH:mm",System.Globalization.CultureInfo.InvariantCulture):"",ev.ContainsKey("summary")?(string)ev["summary"]:"นัดหมาย"});
        }
        return list;
    }
    public static async Task<string> Google(Book book,bool mail) {
        var lines=new List<string>();
        if(mail) {
            string token=await Token(book),root="https://gmail.googleapis.com/gmail/v1/users/me/messages";
            dynamic data=await Request(root+"?labelIds=INBOX&maxResults=5",null,token);
            if(data.ContainsKey("messages")) foreach(dynamic item in data["messages"]) {
                dynamic msg=await Request(root+"/"+Uri.EscapeDataString((string)item["id"])+"?format=metadata&metadataHeaders=Subject",null,token);
                string title="(ไม่มีหัวเรื่อง)";
                if(msg["payload"].ContainsKey("headers")) foreach(dynamic h in msg["payload"]["headers"]) if(String.Equals((string)h["name"],"Subject",StringComparison.OrdinalIgnoreCase)) title=h["value"];
                lines.Add(title);
            }
        } else foreach(var ev in await Events(book,DateTime.Now,null,10)) lines.Add(ev[0]+" "+ev[1]+"   "+ev[2]);
        return lines.Count==0?"ไม่มีรายการ":String.Join("\n",lines);
    }
}


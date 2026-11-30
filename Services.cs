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
    public string Kind, Text, Day;
    public decimal Amount;
    public bool Done;
}
public class Book {
    public List<Entry> Entries = new List<Entry>();
    public bool Floating, LevelHud=true, LightHud=true;
    public long FocusEnd; public int FocusLeft;
    public bool Whisper; public string Model="", Persona="Muse", Client="", Secret="", Refresh="", Voice="";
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
    public static async Task<string> Chat(string model,List<object> messages) {
        var body=new StringContent(Json.Serialize(new {model=model,messages=messages,stream=false}),Encoding.UTF8,"application/json");
        dynamic data=await Request("http://127.0.0.1:11434/api/chat",body);
        return (string)data["message"]["content"];
    }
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
    public static async Task<string> Google(Book book,bool mail) {
        if(String.IsNullOrEmpty(book.Refresh)) throw new Exception("เชื่อมบัญชี Google ที่หน้าแอปก่อน");
        dynamic auth=await Request(TokenUrl,new FormUrlEncodedContent(new Dictionary<string,string>{{"client_id",book.Client},{"client_secret",book.Secret},{"refresh_token",book.Refresh},{"grant_type","refresh_token"}}));
        string token=auth["access_token"];
        var lines=new List<string>();
        if(mail) {
            string root="https://gmail.googleapis.com/gmail/v1/users/me/messages";
            dynamic data=await Request(root+"?labelIds=INBOX&maxResults=5",null,token);
            if(data.ContainsKey("messages")) foreach(dynamic item in data["messages"]) {
                dynamic msg=await Request(root+"/"+Uri.EscapeDataString((string)item["id"])+"?format=metadata&metadataHeaders=Subject",null,token);
                string title="(ไม่มีหัวเรื่อง)";
                if(msg["payload"].ContainsKey("headers")) foreach(dynamic h in msg["payload"]["headers"]) if(String.Equals((string)h["name"],"Subject",StringComparison.OrdinalIgnoreCase)) title=h["value"];
                lines.Add(title);
            }
        } else {
            dynamic data=await Request("https://www.googleapis.com/calendar/v3/calendars/primary/events?singleEvents=true&orderBy=startTime&maxResults=10&timeMin="+Uri.EscapeDataString(DateTime.UtcNow.ToString("o")),null,token);
            foreach(dynamic ev in data["items"]) {
                dynamic start=ev["start"]; string time=start.ContainsKey("dateTime")?DateTimeOffset.Parse((string)start["dateTime"]).ToLocalTime().ToString("dd MMM HH:mm"):(string)start["date"];
                lines.Add(time+"   "+(ev.ContainsKey("summary")?ev["summary"]:"นัดหมาย"));
            }
        }
        return lines.Count==0?"ไม่มีรายการ":String.Join("\n",lines);
    }
}


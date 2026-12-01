using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Collections.Generic;

// Tiny LAN file drop: a phone on the same Wi-Fi opens Url in its browser to send files here or download the shared ones.
// Only reachable with the random token in the path, and only while the owner keeps it running.
sealed class DropServer {
    const long MaxUpload=2L*1024*1024*1024;
    readonly TcpListener listener; volatile bool running;
    public readonly string Token,Folder,Url; public readonly int Port;
    public readonly List<string> Shared=new List<string>(); // lock it: server threads read it
    public Action<string> Received;
    public DropServer(string folder,int port,string ip){
        var bytes=new byte[8];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);
        Token=String.Concat(bytes.Select(b=>b.ToString("x2")));Folder=folder;
        listener=new TcpListener(IPAddress.Any,port);listener.Start();Port=((IPEndPoint)listener.LocalEndpoint).Port;
        Url="http://"+ip+":"+Port+"/"+Token+"/";running=true;Task.Run(()=>Loop());
    }
    public void Stop(){running=false;try{listener.Stop();}catch(SocketException){}}
    async Task Loop(){
        while(running){
            TcpClient client;
            try{client=await listener.AcceptTcpClientAsync();}catch(ObjectDisposedException){break;}catch(SocketException){if(!running)break;continue;}catch(InvalidOperationException){break;}
            var ignored=Task.Run(()=>Handle(client));
        }
    }
    void Handle(TcpClient client){
        using(client)try{
            client.ReceiveTimeout=20000;client.SendTimeout=20000;var stream=client.GetStream();
            var head=new byte[16384];int count=0,end=-1;
            while(end<0&&count<head.Length){int n=stream.Read(head,count,head.Length-count);if(n<=0)return;count+=n;end=HeaderEnd(head,count);}
            string method,target;long length;
            if(end<0||!Parse(head,end,out method,out target,out length)){Reply(stream,"400 Bad Request","text/plain",Encoding.UTF8.GetBytes("bad request"));return;}
            string prefix="/"+Token+"/";
            if(!target.StartsWith(prefix,StringComparison.Ordinal)){Reply(stream,"404 Not Found","text/plain",Encoding.UTF8.GetBytes("not found"));return;}
            string rest=target.Substring(prefix.Length);string[] files;lock(Shared)files=Shared.ToArray();
            if(method=="GET"&&(rest==""||rest.StartsWith("?"))){Reply(stream,"200 OK","text/html; charset=utf-8",Encoding.UTF8.GetBytes(Page(files)));return;}
            int index;
            if(method=="GET"&&rest.StartsWith("f/")&&Int32.TryParse(rest.Substring(2),out index)&&index>=0&&index<files.Length&&File.Exists(files[index])){Send(stream,files[index]);return;}
            if(method=="POST"&&rest.StartsWith("up?name=")){
                if(length<=0||length>MaxUpload){Reply(stream,"413 Payload Too Large","text/plain",Encoding.UTF8.GetBytes("too large"));return;}
                Directory.CreateDirectory(Folder);string part=Path.Combine(Folder,Guid.NewGuid().ToString("N")+".part");
                try{
                    using(var file=File.Create(part)){
                        int early=(int)Math.Min(count-(end+4),length);if(early>0)file.Write(head,end+4,early);
                        long left=length-Math.Max(0,early);var buffer=new byte[81920];
                        while(left>0){int n=stream.Read(buffer,0,(int)Math.Min(buffer.Length,left));if(n<=0)throw new IOException("upload cut off");file.Write(buffer,0,n);left-=n;}
                    }
                    string saved=Unique(Path.Combine(Folder,SafeName(Uri.UnescapeDataString(rest.Substring(8)))));File.Move(part,saved);
                    Reply(stream,"200 OK","text/plain",Encoding.UTF8.GetBytes("ok"));var done=Received;if(done!=null)done(saved);
                }finally{if(File.Exists(part))File.Delete(part);}
                return;
            }
            Reply(stream,"404 Not Found","text/plain",Encoding.UTF8.GetBytes("not found"));
        }catch(IOException){}catch(SocketException){}catch(UnauthorizedAccessException){} // phone went away or the folder is not writable: drop this request only
    }
    public static int HeaderEnd(byte[] b,int count){for(int i=3;i<count;i++)if(b[i-3]==13&&b[i-2]==10&&b[i-1]==13&&b[i]==10)return i-3;return -1;}
    public static bool Parse(byte[] b,int end,out string method,out string target,out long length){
        method=target=null;length=0;
        var lines=Encoding.ASCII.GetString(b,0,end).Split(new[]{"\r\n"},StringSplitOptions.None);var first=lines[0].Split(' ');
        if(first.Length!=3||!first[2].StartsWith("HTTP/1."))return false;method=first[0];target=first[1];
        foreach(var line in lines.Skip(1)){int colon=line.IndexOf(':');
            if(colon>0&&line.Substring(0,colon).Trim().Equals("Content-Length",StringComparison.OrdinalIgnoreCase)&&!Int64.TryParse(line.Substring(colon+1).Trim(),out length))return false;}
        return true;
    }
    static readonly string[] reserved={"CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9","LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9"};
    // Phone-supplied names are untrusted: keep only the last segment, replace characters Windows rejects, dodge device names.
    public static string SafeName(string name){
        name=(name??"").Replace('\\','/');name=name.Substring(name.LastIndexOf('/')+1);
        foreach(char c in Enumerable.Concat("<>:\"|?*",Enumerable.Range(0,32).Select(i=>(char)i)))name=name.Replace(c,'_');
        name=name.Trim().TrimStart('.').TrimEnd('.',' ');
        if(name.Length>120)name=name.Substring(name.Length-120);
        if(name=="")return "file";
        string stem=name.Split('.')[0].ToUpperInvariant();return reserved.Contains(stem)?"_"+name:name;
    }
    public static string Unique(string path){
        string folder=Path.GetDirectoryName(path),name=Path.GetFileNameWithoutExtension(path),ext=Path.GetExtension(path);
        for(int i=2;File.Exists(path);i++)path=Path.Combine(folder,name+" ("+i+")"+ext);
        return path;
    }
    static void Reply(Stream s,string status,string type,byte[] body){
        var head=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+"\r\nContent-Type: "+type+"\r\nContent-Length: "+body.Length+"\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
        s.Write(head,0,head.Length);s.Write(body,0,body.Length);
    }
    static void Send(Stream s,string path){
        var info=new FileInfo(path);
        var head=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: "+info.Length+"\r\nContent-Disposition: attachment; filename*=UTF-8''"+Uri.EscapeDataString(info.Name)+"\r\nConnection: close\r\n\r\n");
        s.Write(head,0,head.Length);using(var file=File.OpenRead(path))file.CopyTo(s);
    }
    static string Page(string[] files){
        var list=new StringBuilder();for(int i=0;i<files.Length;i++)list.Append("<a href=\"f/"+i+"\">"+WebUtility.HtmlEncode(Path.GetFileName(files[i]))+"</a>");
        if(files.Length==0)list.Append("<p class=muted>ยังไม่มีไฟล์ · เลือกไฟล์ในหน้า Drop บนคอม</p>");
        return "<!doctype html><html lang=th><meta charset=utf-8><meta name=viewport content=\"width=device-width,initial-scale=1\"><title>Nocturne Drop</title>"
            +"<style>body{margin:0;background:#000;color:#f4f4f5;font:16px system-ui,sans-serif;padding:20px}h1{font-size:20px;margin:4px 0 12px}.card{background:#111114;border:1px solid #1f1f24;border-radius:16px;padding:16px;margin:12px 0}"
            +"label{display:block;text-align:center;background:#2563eb;color:#fff;border-radius:12px;padding:14px;font-weight:600}input{display:none}a{color:#60a5fa;display:block;padding:12px 0;border-bottom:1px solid #1f1f24;text-decoration:none;word-break:break-all}"
            +".muted,#log{color:#a1a1aa;font-size:14px;white-space:pre-line}</style><h1>Nocturne Drop</h1>"
            +"<div class=card><label>ส่งรูปหรือไฟล์ไปที่คอม<input id=f type=file multiple></label><div id=log></div></div>"
            +"<div class=card><b>ไฟล์จากคอม</b>"+list+"</div>"
            +"<script>f.onchange=async()=>{for(const file of f.files){log.textContent+='กำลังส่ง '+file.name+'…\\n';"
            +"try{const r=await fetch('up?name='+encodeURIComponent(file.name),{method:'POST',body:file});log.textContent+=(r.ok?'✓ ส่งแล้ว ':'✗ ไม่สำเร็จ ')+file.name+'\\n';}catch(e){log.textContent+='✗ '+file.name+'\\n';}}f.value='';};</script>";
    }
    public static string LanAddress(){
        var address=NetworkInterface.GetAllNetworkInterfaces()
            .Where(n=>n.OperationalStatus==OperationalStatus.Up&&n.NetworkInterfaceType!=NetworkInterfaceType.Loopback&&n.NetworkInterfaceType!=NetworkInterfaceType.Tunnel)
            .OrderByDescending(n=>n.GetIPProperties().GatewayAddresses.Any(g=>g.Address.AddressFamily==AddressFamily.InterNetwork&&!g.Address.Equals(IPAddress.Any)))
            .SelectMany(n=>n.GetIPProperties().UnicastAddresses).Select(u=>u.Address)
            .FirstOrDefault(a=>a.AddressFamily==AddressFamily.InterNetwork&&!IPAddress.IsLoopback(a));
        return address==null?null:address.ToString();
    }
}

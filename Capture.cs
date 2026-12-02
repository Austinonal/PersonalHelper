using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Net.Http;
using System.Threading.Tasks;

static class Capture {
    [DllImport("winmm.dll",CharSet=CharSet.Unicode)] static extern int mciSendString(string command,StringBuilder result,int length,IntPtr window);
    static void Audio(string command){if(mciSendString(command,null,0,IntPtr.Zero)!=0)throw new Exception("ใช้ไมโครโฟนไม่ได้ · ตรวจอุปกรณ์และสิทธิ์ไมโครโฟนของ Windows");}
    public static void Close(){mciSendString("close nocturnemic",null,0,IntPtr.Zero);}
    public static void Start(){
        Audio("open new type waveaudio alias nocturnemic");
        try{Audio("set nocturnemic time format milliseconds bitspersample 16 channels 1 samplespersec 16000 bytespersec 32000 alignment 2");Audio("record nocturnemic to 60000");}catch{Close();throw;}
    }
    public static async Task<string> Transcribe(){
        string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".wav");
        try{
            try{Audio("stop nocturnemic");Audio("save nocturnemic \""+file+"\"");}finally{Close();}
            using(var form=new MultipartFormDataContent()){
                var bytes=new ByteArrayContent(File.ReadAllBytes(file));bytes.Headers.ContentType=new System.Net.Http.Headers.MediaTypeHeaderValue("audio/wav");
                form.Add(bytes,"file","speech.wav");form.Add(new StringContent("th"),"language");form.Add(new StringContent("json"),"response_format");
                dynamic result=await Services.Request("http://127.0.0.1:8080/inference",form);
                return ((string)result["text"]).Trim();
            }
        }finally{if(File.Exists(file))File.Delete(file);}
    }
    public static string Screen(){
        var rect=System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).Bounds;
        using(var image=new Bitmap(rect.Width,rect.Height)){
            using(var g=Graphics.FromImage(image))g.CopyFromScreen(rect.Location,Point.Empty,rect.Size);
            double scale=Math.Min(1,1280.0/Math.Max(rect.Width,rect.Height)); // 1280 px keeps screen text legible at about a third of the image tokens of 1600
            using(var small=new Bitmap(image,Math.Max(1,(int)(rect.Width*scale)),Math.Max(1,(int)(rect.Height*scale))))
            using(var ms=new MemoryStream()){small.Save(ms,ImageFormat.Jpeg);return Convert.ToBase64String(ms.ToArray());}
        }
    }
}


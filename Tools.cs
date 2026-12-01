using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using FontFamily=System.Windows.Media.FontFamily;

partial class Nocturne {
    // ---------- Timers ----------
    DateTime? watchStart; TimeSpan watchSoFar; DateTime waterDue; TextBlock timerBig,timerNote,watchBig;
    TimeSpan Elapsed(){return watchSoFar+(watchStart.HasValue?DateTime.UtcNow-watchStart.Value:TimeSpan.Zero);}
    static string Clock(TimeSpan t){return (t.TotalHours>=1?((int)t.TotalHours)+":":"")+t.Minutes.ToString("00")+":"+t.Seconds.ToString("00");}
    int Rounds(){return book.PomodoroDay==Stamp(DateTime.Today)?book.Pomodoros:0;}
    // Runs every second from Tick: finishes focus and break sessions, nudges for water, refreshes the timers page.
    void TimerTick(DateTime now){
        if(book.BreakEnd>0&&now.Ticks>=book.BreakEnd){book.BreakEnd=0;try{Services.Save(book);}catch{}Flash("หมดเวลาพัก · เริ่มโฟกัสต่อได้",8);System.Media.SystemSounds.Asterisk.Play();}
        if(book.Water>0){if(waterDue==DateTime.MinValue)waterDue=now.AddMinutes(book.Water);else if(now>=waterDue){waterDue=now.AddMinutes(book.Water);Flash("ได้เวลาดื่มน้ำ",8);System.Media.SystemSounds.Asterisk.Play();}}
        if(tab!="เวลา"||drawer.Visibility!=Visibility.Visible||timerBig==null)return;
        int left=Remaining(book,now);
        timerBig.Text=book.BreakEnd>0?Duration((int)Math.Ceiling((book.BreakEnd-now.Ticks)/(double)TimeSpan.TicksPerSecond)):Duration(left>0?left:FocusLength());
        timerNote.Text=book.BreakEnd>0?"พักอยู่":book.FocusEnd>0?"กำลังโฟกัส · รอบที่ "+(Rounds()+1):book.FocusLeft>0?"หยุดไว้":"พร้อม";
        watchBig.Text=Clock(Elapsed());
    }
    void FinishFocus(){
        string today=Stamp(DateTime.Today);if(book.PomodoroDay!=today){book.PomodoroDay=today;book.Pomodoros=0;}
        book.Pomodoros++;int rest=book.Pomodoros%4==0?15:5;
        if(book.AutoBreak)book.BreakEnd=DateTime.UtcNow.AddMinutes(rest).Ticks;
        Flash(book.AutoBreak?"ครบโฟกัส · พัก "+rest+" นาที":"ครบเวลาโฟกัสแล้ว",8);
    }
    void Timers(){
        Title("Timers","โฟกัสวันนี้ "+Rounds()+" รอบ · ทุก 4 รอบพักยาว 15 นาที");
        int pomodoro=page.Children.Count;Label("POMODORO",12,"#8B8B94");
        timerBig=Label("",30);timerBig.FontFamily=new FontFamily("Cascadia Mono, Consolas");timerNote=Label("",12,"#A1A1AA");
        var run=Row();
        Action(run,book.FocusEnd>0?"พัก":book.FocusLeft>0?"ทำต่อ":"เริ่ม",()=>{book.BreakEnd=0;ToggleFocus(false);Show(tab);return Done();}).Background=Paint("#2563EB");
        Action(run,"รีเซ็ต",()=>{book.BreakEnd=0;ToggleFocus(true);Show(tab);return Done();});
        if(book.BreakEnd>0)Action(run,"ข้ามการพัก",()=>{book.BreakEnd=0;Services.Save(book);Show(tab);return Done();});
        var lengths=Row();foreach(int minutes in new[]{15,25,50}){int m=minutes;var chip=Action(lengths,m+" นาที",()=>{book.FocusMinutes=m;Services.Save(book);Show(tab);return Done();});chip.MinHeight=26;chip.FontSize=12;if(m==book.FocusMinutes)chip.Background=Paint("#33333B");}
        Toggle("พักอัตโนมัติ","ครบโฟกัสแล้วนับเวลาพักต่อทันที",book.AutoBreak,v=>{book.AutoBreak=v;Services.Save(book);});
        Group(pomodoro);
        int stopwatch=page.Children.Count;Label("STOPWATCH",12,"#8B8B94");
        watchBig=Label(Clock(Elapsed()),30);watchBig.FontFamily=new FontFamily("Cascadia Mono, Consolas");Label("แสดงบนแถบด้านบนขณะเดิน",12,"#A1A1AA");
        var watch=Row();
        Action(watch,watchStart.HasValue?"หยุด":"เริ่ม",()=>{if(watchStart.HasValue){watchSoFar=Elapsed();watchStart=null;}else watchStart=DateTime.UtcNow;Show(tab);return Done();}).Background=Paint("#2563EB");
        Action(watch,"รีเซ็ต",()=>{watchStart=null;watchSoFar=TimeSpan.Zero;Show(tab);return Done();});
        Group(stopwatch);
        int water=page.Children.Count;Label("ดื่มน้ำ",15);
        Label(book.Water>0?"เตือนทุก "+book.Water+" นาที · ครั้งถัดไป "+(waterDue==DateTime.MinValue?"อีก "+book.Water+" นาที":waterDue.ToLocalTime().ToString("HH:mm")):"ปิดการเตือนอยู่",12,"#A1A1AA");
        var every=Row();foreach(int minutes in new[]{0,30,45,60,90}){int m=minutes;var chip=Action(every,m==0?"ปิด":m+" นาที",()=>{book.Water=m;waterDue=DateTime.MinValue;Services.Save(book);Show(tab);return Done();});chip.MinHeight=26;chip.FontSize=12;if(m==book.Water)chip.Background=Paint("#33333B");}
        if(book.Water>0)Action(Row(),"ดื่มแล้ว",()=>{waterDue=DateTime.UtcNow.AddMinutes(book.Water);Show(tab);Hint("เก่งมาก · เตือนอีกครั้งใน "+book.Water+" นาที");return Done();});
        Group(water);
        TimerTick(DateTime.UtcNow);
    }
    // ---------- Screen time ----------
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [StructLayout(LayoutKind.Sequential)] struct LastInput{public uint Size,Time;}
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);
    readonly Dictionary<uint,string> appNames=new Dictionary<uint,string>(); int unsaved;
    static string Span(int seconds){var t=TimeSpan.FromSeconds(seconds);return t.TotalHours>=1?(int)t.TotalHours+" ชม. "+t.Minutes+" นาที":t.Minutes+" นาที";}
    // Adds one second to the app in front, skipping when nobody has touched mouse or keyboard for 2 minutes. Kept 14 days, encrypted with the notebook.
    void TrackUsage(){
        if(book.NoTracking)return;
        var input=new LastInput{Size=8};
        if(!GetLastInputInfo(ref input)||unchecked((uint)Environment.TickCount-input.Time)>120000)return;
        uint pid;GetWindowThreadProcessId(GetForegroundWindow(),out pid);if(pid==0)return;
        string name;if(!appNames.TryGetValue(pid,out name)){name=AppName(pid);if(appNames.Count>500)appNames.Clear();appNames[pid]=name;}
        string today=Stamp(DateTime.Today);Dictionary<string,int> day;
        if(!book.Usage.TryGetValue(today,out day)){
            book.Usage[today]=day=new Dictionary<string,int>();string oldest=Stamp(DateTime.Today.AddDays(-13));
            foreach(var old in book.Usage.Keys.Where(k=>String.CompareOrdinal(k,oldest)<0).ToList())book.Usage.Remove(old);
        }
        int seconds;day.TryGetValue(name,out seconds);day[name]=seconds+1;
        if(++unsaved>=60){unsaved=0;try{Services.Save(book);}catch{}}
    }
    static string AppName(uint pid){
        try{using(var p=Process.GetProcessById((int)pid)){
            try{string about=p.MainModule.FileVersionInfo.FileDescription;if(!String.IsNullOrWhiteSpace(about))return about.Trim();}
            catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){} // elevated or exiting: fall back to the process name
            return p.ProcessName;}}
        catch(ArgumentException){return "อื่น ๆ";}
    }
    int Used(DateTime day){Dictionary<string,int> d;return book.Usage.TryGetValue(Stamp(day),out d)?d.Values.Sum():0;}
    void ScreenTime(){
        var today=DateTime.Today;Dictionary<string,int> day;if(!book.Usage.TryGetValue(Stamp(today),out day))day=new Dictionary<string,int>();
        int total=day.Values.Sum(),average=(int)Enumerable.Range(1,7).Select(i=>Used(today.AddDays(-i))).Average();
        Title("Screen time",book.NoTracking?"ปิดการนับอยู่":"วันนี้ "+Span(total)+" · ใช้ "+day.Count+" แอป");
        int summary=page.Children.Count;Label("วันนี้",12,"#8B8B94");var big=Label(Span(total),28);big.FontWeight=FontWeights.SemiBold;
        Label("เฉลี่ย 7 วันก่อน "+Span(average),12,"#A1A1AA");
        Toggle("นับเวลาใช้งาน","นับเฉพาะตอนใช้เครื่อง หยุดเมื่อไม่ขยับ 2 นาที · เก็บในเครื่อง 14 วัน",!book.NoTracking,v=>{book.NoTracking=!v;Services.Save(book);});
        Group(summary);
        int week=page.Children.Count;Label("7 วันล่าสุด",12,"#8B8B94");
        var bars=new Grid{Height=96,Margin=new Thickness(0,6,0,0)};var labels=new Grid();
        var days=Enumerable.Range(0,7).Select(i=>today.AddDays(i-6)).ToList();int most=Math.Max(60,days.Max(d=>Used(d)));
        for(int i=0;i<7;i++){
            bars.ColumnDefinitions.Add(new ColumnDefinition());labels.ColumnDefinitions.Add(new ColumnDefinition());int used=Used(days[i]);
            var bar=new Border{CornerRadius=new CornerRadius(4),Margin=new Thickness(4,0,4,0),VerticalAlignment=VerticalAlignment.Bottom,Height=Math.Max(3,88.0*used/most),
                Background=Paint(days[i]==today?"#60A5FA":"#3A3A42"),ToolTip=days[i].ToString("dddd",Thai)+" · "+Span(used)};
            Grid.SetColumn(bar,i);bars.Children.Add(bar);
            var name=new TextBlock{Text=days[i].ToString("ddd",Thai),FontSize=10.5,Foreground=Paint("#8B8B94"),HorizontalAlignment=HorizontalAlignment.Center};Grid.SetColumn(name,i);labels.Children.Add(name);
        }
        page.Children.Add(bars);page.Children.Add(labels);
        Group(week);
        int top=page.Children.Count;Label("แอปที่ใช้วันนี้",12,"#8B8B94");
        foreach(var app in day.OrderByDescending(x=>x.Value).Take(6)){ProgressBar bar;var text=Meter(app.Key,out bar);bar.Value=total==0?0:100.0*app.Value/total;bar.Foreground=Paint("#60A5FA");text.Text=Span(app.Value);}
        if(day.Count==0)Label(book.NoTracking?"เปิดการนับเพื่อดูสถิติ":"ยังไม่มีข้อมูลวันนี้",13,"#8B8B94");
        Group(top);
    }
    // ---------- Image converter ----------
    readonly List<string> toConvert=new List<string>(); string convertTo="JPG"; int quality=85,scale=100;
    static readonly string[] imageTypes={".jpg",".jpeg",".png",".bmp",".gif",".tif",".tiff"};
    static bool IsImage(string path){return imageTypes.Contains(Path.GetExtension(path).ToLowerInvariant());}
    void AddImages(IEnumerable<string> paths){
        var images=paths.Where(IsImage).ToList();
        foreach(var p in images)if(!toConvert.Contains(p))toConvert.Add(p);
        Show("แปลงไฟล์");Hint(images.Count==0?"รองรับ JPG, PNG, BMP, GIF และ TIFF":"เพิ่ม "+images.Count+" รูป");
    }
    void Converter(){
        Title("Convert","แปลงรูปเป็น JPG, PNG, ICO หรือ PDF · บันทึกข้างไฟล์เดิม ไม่ทับไฟล์ต้นฉบับ");
        int files=page.Children.Count;Label(toConvert.Count==0?"ลากรูปมาวางบนแผงนี้ หรือกดเลือกรูป":toConvert.Count+" รูป",15);
        foreach(var p in toConvert.Take(5))Label(Path.GetFileName(p),12,"#A1A1AA").TextTrimming=TextTrimming.CharacterEllipsis;
        if(toConvert.Count>5)Label("และอีก "+(toConvert.Count-5)+" รูป",12,"#8B8B94");
        var pick=Row();
        Action(pick,"เลือกรูป",()=>{var dialog=new OpenFileDialog{Multiselect=true,Filter="Images|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff"};if(PickFile(dialog))AddImages(dialog.FileNames);return Done();});
        if(toConvert.Count>0)Action(pick,"ล้าง",()=>{toConvert.Clear();Show(tab);return Done();});
        Group(files);
        int options=page.Children.Count;Label("รูปแบบ",12,"#8B8B94");
        var formats=Row();foreach(var f in new[]{"JPG","PNG","ICO","PDF"}){string format=f;var chip=Action(formats,format,()=>{convertTo=format;Show(tab);return Done();});if(format==convertTo)chip.Background=Paint("#33333B");}
        if(convertTo=="JPG"||convertTo=="PDF"){Label("คุณภาพ",12,"#8B8B94");var q=Row();foreach(int v in new[]{60,85,95}){int level=v;var chip=Action(q,level+"%",()=>{quality=level;Show(tab);return Done();});if(level==quality)chip.Background=Paint("#33333B");}}
        Label("ขนาด",12,"#8B8B94");var size=Row();foreach(int v in new[]{100,75,50,25}){int percent=v;var chip=Action(size,percent==100?"เท่าเดิม":percent+"%",()=>{scale=percent;Show(tab);return Done();});if(percent==scale)chip.Background=Paint("#33333B");}
        if(convertTo=="ICO")Label("ICO ย่อให้ไม่เกิน 256 px",12,"#8B8B94");
        Group(options);
        int run=page.Children.Count;Label("พร้อมแปลง",15);
        var go=Row();
        Action(go,"แปลง "+toConvert.Count+" รูป",async()=>{
            if(toConvert.Count==0)throw new Exception("เลือกรูปก่อน");
            var list=toConvert.ToList();string format=convertTo;int q=quality,s=scale;
            var made=await Task.Run(()=>list.Select(p=>ConvertImage(p,format,q,s)).ToList());
            lastOutput=made.Last();toConvert.Clear();Show(tab);Hint("แปลงแล้ว "+made.Count+" ไฟล์ · "+Path.GetFileName(lastOutput));
        }).Background=Paint("#2563EB");
        if(lastOutput!=null)Action(go,"เปิดโฟลเดอร์",()=>{Process.Start("explorer.exe","/select,\""+lastOutput+"\"");return Done();});
        Group(run);
    }
    string lastOutput;
    static string Unique(string path){
        string folder=Path.GetDirectoryName(path),name=Path.GetFileNameWithoutExtension(path),ext=Path.GetExtension(path);
        for(int i=2;File.Exists(path);i++)path=Path.Combine(folder,name+" ("+i+")"+ext);
        return path;
    }
    static string ConvertImage(string path,string format,int quality,int scale){
        using(var source=new Bitmap(path)){
            int w=Math.Max(1,source.Width*scale/100),h=Math.Max(1,source.Height*scale/100);
            if(format=="ICO"){double fit=Math.Min(1,256.0/Math.Max(w,h));w=Math.Max(1,(int)(w*fit));h=Math.Max(1,(int)(h*fit));}
            using(var image=new Bitmap(w,h)){
                using(var g=Graphics.FromImage(image)){
                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    if(format=="JPG"||format=="PDF")g.Clear(System.Drawing.Color.White); // JPEG has no transparency
                    g.DrawImage(source,0,0,w,h);
                }
                string target=Unique(Path.Combine(Path.GetDirectoryName(path),Path.GetFileNameWithoutExtension(path)+"-nocturne."+format.ToLowerInvariant()));
                byte[] data;
                using(var ms=new MemoryStream()){
                    if(format=="PNG"||format=="ICO")image.Save(ms,ImageFormat.Png);
                    else using(var settings=new EncoderParameters(1)){
                        settings.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,(long)quality);
                        image.Save(ms,ImageCodecInfo.GetImageEncoders().First(c=>c.FormatID==ImageFormat.Jpeg.Guid),settings);
                    }
                    data=ms.ToArray();
                }
                File.WriteAllBytes(target,format=="ICO"?IcoFile(data,w,h):format=="PDF"?Pdf(data,w,h):data);
                return target;
            }
        }
    }
    // Single-image .ico holding a PNG (supported since Windows Vista).
    static byte[] IcoFile(byte[] png,int w,int h){
        using(var o=new MemoryStream())using(var b=new BinaryWriter(o)){
            b.Write((short)0);b.Write((short)1);b.Write((short)1);
            b.Write((byte)(w>=256?0:w));b.Write((byte)(h>=256?0:h));b.Write((byte)0);b.Write((byte)0);b.Write((short)1);b.Write((short)32);b.Write(png.Length);b.Write(22);
            b.Write(png);b.Flush();return o.ToArray();
        }
    }
    // One-page PDF with the JPEG embedded as-is (DCTDecode), page size = image size in points.
    static byte[] Pdf(byte[] jpeg,int w,int h){
        using(var o=new MemoryStream()){
            var offsets=new List<long>();Action<string> put=t=>{var bytes=Encoding.ASCII.GetBytes(t);o.Write(bytes,0,bytes.Length);};
            string draw="q "+w+" 0 0 "+h+" 0 0 cm /I Do Q";
            put("%PDF-1.4\n");
            offsets.Add(o.Position);put("1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n");
            offsets.Add(o.Position);put("2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n");
            offsets.Add(o.Position);put("3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 "+w+" "+h+"]/Resources<</XObject<</I 4 0 R>>>>/Contents 5 0 R>>endobj\n");
            offsets.Add(o.Position);put("4 0 obj<</Type/XObject/Subtype/Image/Width "+w+"/Height "+h+"/ColorSpace/DeviceRGB/BitsPerComponent 8/Filter/DCTDecode/Length "+jpeg.Length+">>stream\n");
            o.Write(jpeg,0,jpeg.Length);put("\nendstream endobj\n");
            offsets.Add(o.Position);put("5 0 obj<</Length "+draw.Length+">>stream\n"+draw+"\nendstream endobj\n");
            long xref=o.Position;put("xref\n0 6\n0000000000 65535 f \n");foreach(var at in offsets)put(at.ToString("0000000000")+" 00000 n \n");
            put("trailer<</Size 6/Root 1 0 R>>\nstartxref\n"+xref+"\n%%EOF");
            return o.ToArray();
        }
    }
}

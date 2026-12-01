using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

partial class Nocturne {
    [StructLayout(LayoutKind.Sequential)] class MemoryStatus {public uint Length=64,Load;public ulong Total,Free,PageTotal,PageFree,VirtualTotal,VirtualFree,ExtendedFree;}
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In,Out] MemoryStatus status);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
    [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr hwnd);

    static string[] specs; static bool readingSpecs;
    string topApps="กำลังอ่าน…"; DateTime appsCheck; bool readingApps,awake;
    long lastIdle,lastTotal; int cpuLoad;
    ProgressBar cpuBar,ramBar; TextBlock cpuText,ramText,appsText;
    readonly List<string> clips=new List<string>();

    static string Size(double bytes){
        string[] units={"B","KB","MB","GB","TB"};int i=0;
        while(bytes>=1024&&i<units.Length-1){bytes/=1024;i++;}
        return bytes.ToString(i<3?"0":"0.0",CultureInfo.InvariantCulture)+" "+units[i];
    }
    // Busy share between two GetSystemTimes samples; kernel time already includes idle time.
    static int Busy(long idle,long total){return total<=0?0:(int)Math.Round(Math.Max(0,Math.Min(100,100.0*(total-idle)/total)));}
    static string[] ReadSpecs(){
        string cpu="",os="Windows",gpu="";
        using(var key=Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))if(key!=null)cpu=((key.GetValue("ProcessorNameString") as string)??"").Trim();
        using(var key=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))if(key!=null){
            string product=(key.GetValue("ProductName") as string)??"Windows",build=(key.GetValue("CurrentBuild") as string)??"0",release=(key.GetValue("DisplayVersion") as string)??"";
            int number;if(Int32.TryParse(build,out number)&&number>=22000)product=product.Replace("Windows 10","Windows 11"); // Windows 11 still says "Windows 10" in ProductName
            os=product+" "+release+" · build "+build;
        }
        try{using(var search=new System.Management.ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
            gpu=String.Join(", ",search.Get().Cast<System.Management.ManagementBaseObject>().Select(x=>x["Name"] as string).Where(x=>!String.IsNullOrEmpty(x)));}
        catch{gpu="อ่านไม่ได้";}
        return new[]{Environment.MachineName,os,cpu+" · "+Environment.ProcessorCount+" threads",gpu==""?"ไม่พบ":gpu};
    }
    async void LoadSpecs(){
        readingSpecs=true;
        try{specs=await Task.Run(()=>ReadSpecs());}catch{specs=new[]{Environment.MachineName,"อ่านไม่ได้","อ่านไม่ได้","อ่านไม่ได้"};}
        finally{readingSpecs=false;}
        if(tab=="ระบบ"&&opened)Show(tab);
    }
    static MemoryStatus Memory(){var m=new MemoryStatus();GlobalMemoryStatusEx(m);return m;}
    static string Battery(){
        var power=System.Windows.Forms.SystemInformation.PowerStatus;
        if(power.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery))return "ไม่มีแบตเตอรี่ · ใช้ไฟบ้าน";
        return Math.Round(power.BatteryLifePercent*100)+"%"+(power.PowerLineStatus==System.Windows.Forms.PowerLineStatus.Online?" · เสียบสายอยู่":" · ใช้แบต");
    }
    static string Uptime(){var t=TimeSpan.FromMilliseconds(GetTickCount64());return (t.Days>0?t.Days+" วัน ":"")+t.Hours+" ชม. "+t.Minutes+" นาที";}
    static IEnumerable<DriveInfo> Disks(){return DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed&&d.IsReady);}
    static string TopApps(){
        var usage=new Dictionary<string,long>();
        foreach(var p in Process.GetProcesses())using(p){try{long sum;usage.TryGetValue(p.ProcessName,out sum);usage[p.ProcessName]=sum+p.WorkingSet64;}catch(InvalidOperationException){}}
        return String.Join("\n",usage.OrderByDescending(x=>x.Value).Take(5).Select(x=>x.Key+"   "+Size(x.Value)));
    }
    async void ReadApps(){
        readingApps=true;
        try{topApps=await Task.Run(()=>TopApps());}catch{topApps="อ่านรายการแอปไม่ได้";}finally{readingApps=false;}
        if(appsText!=null)appsText.Text=topApps;
    }
    static void Gauge(ProgressBar bar,TextBlock text,double percent,string value){
        bar.Value=percent;bar.Foreground=Paint(percent>=90?"#F87171":percent>=75?"#FBBF24":"#60A5FA");text.Text=value;
    }
    TextBlock Meter(string name,out ProgressBar bar){
        var row=new DockPanel{Margin=new Thickness(2,5,2,0)};
        var value=new TextBlock{FontSize=12,Foreground=Paint("#A1A1AA"),TextWrapping=TextWrapping.NoWrap};DockPanel.SetDock(value,Dock.Right);row.Children.Add(value);
        row.Children.Add(new TextBlock{Text=name,FontSize=13,Foreground=Paint("#F4F4F5"),TextWrapping=TextWrapping.NoWrap,TextTrimming=TextTrimming.CharacterEllipsis});
        page.Children.Add(row);bar=new ProgressBar{Height=5,Maximum=100,Margin=new Thickness(2,4,2,4)};page.Children.Add(bar);return value;
    }
    void Fact(string name,string value){Label(name,12,"#8B8B94").Margin=new Thickness(2,4,2,0);Label(value,13).Margin=new Thickness(2,0,2,2);}
    // Called every second by Tick while this page is open.
    readonly Queue<int> cpuHistory=new Queue<int>(),ramHistory=new Queue<int>(); System.Windows.Shapes.Polyline cpuLine,ramLine; TextBlock wifiText; string wifi="กำลังอ่าน…";
    // Called every second from Tick so the last minute of load is always there when the page opens.
    void SampleLoad(){
        long idle,kernel,user;
        if(GetSystemTimes(out idle,out kernel,out user)){if(lastTotal>0)cpuLoad=Busy(idle-lastIdle,kernel+user-lastTotal);lastIdle=idle;lastTotal=kernel+user;}
        cpuHistory.Enqueue(cpuLoad);ramHistory.Enqueue((int)Memory().Load);while(cpuHistory.Count>60)cpuHistory.Dequeue();while(ramHistory.Count>60)ramHistory.Dequeue();
    }
    System.Windows.Shapes.Polyline Spark(string color){var line=new System.Windows.Shapes.Polyline{Stroke=Paint(color),StrokeThickness=1.5,Height=24,Margin=new Thickness(2,0,2,2),Stretch=System.Windows.Media.Stretch.None};page.Children.Add(line);return line;}
    static void Plot(System.Windows.Shapes.Polyline line,IEnumerable<int> values,double width){
        var points=new System.Windows.Media.PointCollection();int i=0;foreach(int v in values)points.Add(new Point(width*i++/59.0,22-22*v/100.0));line.Points=points;
    }
    static string WiFi(){
        try{
            var start=new ProcessStartInfo("netsh","wlan show interfaces"){UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true};
            using(var proc=Process.Start(start)){
                string output=proc.StandardOutput.ReadToEnd();proc.WaitForExit(3000);string ssid=null,signal=null;
                foreach(var raw in output.Split('\n')){var line=raw.Trim();int c=line.IndexOf(':');if(c<0)continue;string key=line.Substring(0,c).Trim(),value=line.Substring(c+1).Trim();
                    if(key=="SSID")ssid=value;else if(signal==null&&value.EndsWith("%"))signal=value;}
                return ssid==null?"ไม่ได้ต่อ Wi-Fi":ssid+(signal!=null?" · สัญญาณ "+signal:"");
            }
        }catch(System.ComponentModel.Win32Exception){return "อ่านไม่ได้";}
    }
    async void ReadWifi(){wifi=await Task.Run(()=>WiFi());if(wifiText!=null)wifiText.Text=wifi;}
    void RefreshMachine(){
        var m=Memory();
        if(cpuBar!=null){Gauge(cpuBar,cpuText,cpuLoad,cpuLoad+"%");Gauge(ramBar,ramText,m.Load,Size(m.Total-m.Free)+" / "+Size(m.Total));
            double width=Math.Floor((OpenWidth()-60)/3)-28;Plot(cpuLine,cpuHistory,width);Plot(ramLine,ramHistory,width);}
        if(DateTime.UtcNow>=appsCheck&&!readingApps){appsCheck=DateTime.UtcNow.AddSeconds(5);ReadApps();}
    }
    void Machine(){
        if(specs==null&&!readingSpecs)LoadSpecs();
        var s=specs??new[]{Environment.MachineName,"กำลังอ่าน…","กำลังอ่าน…","กำลังอ่าน…"};
        Title("This PC",s[0]+" · เปิดเครื่องมา "+Uptime());
        int info=page.Children.Count;Fact("Windows",s[1]);Fact("CPU",s[2]);Fact("GPU",s[3]);Fact("แบตเตอรี่",Battery());
        Label("Wi-Fi",12,"#8B8B94").Margin=new Thickness(2,4,2,0);wifiText=Label(wifi,13);ReadWifi();
        int? volume=null;try{volume=AudioLevel.Read();}catch(InvalidCastException){}Fact("เสียง",volume.HasValue?volume+"%":"อ่านไม่ได้");
        Action(Row(),awake?"✓ กันเครื่องหลับอยู่ · ปิด":"กันเครื่องหลับ",()=>{
            awake=!awake;SetThreadExecutionState(awake?0x80000003u:0x80000000u);Show(tab);
            Hint(awake?"เครื่องและจอจะไม่หลับจนกว่าจะปิดปุ่มนี้หรือออกจากโปรแกรม":"กลับไปใช้การตั้งค่าพลังงานของ Windows");return Done();});
        Group(info);
        int live=page.Children.Count;cpuText=Meter("CPU",out cpuBar);cpuLine=Spark("#60A5FA");ramText=Meter("RAM",out ramBar);ramLine=Spark("#C084FC");
        Label("กราฟคือ 60 วินาทีล่าสุด",11,"#8B8B94");
        Label("ใช้แรมมากที่สุด",12,"#8B8B94").Margin=new Thickness(2,8,2,0);appsText=Label(topApps,13);
        Group(live);
        int storage=page.Children.Count;
        foreach(var d in Disks()){ProgressBar bar;var text=Meter(d.Name.TrimEnd('\\')+"  "+d.VolumeLabel,out bar);Gauge(bar,text,100.0*(d.TotalSize-d.TotalFreeSpace)/d.TotalSize,"ว่าง "+Size(d.TotalFreeSpace)+" / "+Size(d.TotalSize));}
        var tools=Row();tools.Margin=new Thickness(0,6,0,0);
        Action(tools,"Task Manager",()=>{Process.Start("taskmgr.exe");return Done();});
        Action(tools,"จัดการพื้นที่",()=>{Services.Open("ms-settings:storagesense");return Done();});
        Action(tools,"ถามผู้ช่วยเรื่องเครื่องนี้",()=>{
            fileName="ข้อมูลเครื่อง.txt";fileText=Report();draft="ช่วยดูสเปคและการใช้งานเครื่องนี้ แล้วแนะนำวิธีทำให้เร็วขึ้นหรือมีพื้นที่มากขึ้น";
            Show("คุย");input.Focus();return Done();}).Background=Paint("#2563EB");
        Group(storage);
        appsCheck=DateTime.MinValue;RefreshMachine();
    }
    string Report(){
        var s=specs??ReadSpecs();var m=Memory();var text=new StringBuilder();
        text.AppendLine("เครื่อง: "+s[0]).AppendLine("Windows: "+s[1]).AppendLine("CPU: "+s[2]+" · ใช้อยู่ "+cpuLoad+"%").AppendLine("GPU: "+s[3]);
        text.AppendLine("RAM: ใช้ "+Size(m.Total-m.Free)+" จาก "+Size(m.Total)+" ("+m.Load+"%)");
        foreach(var d in Disks())text.AppendLine("ดิสก์ "+d.Name+": ว่าง "+Size(d.TotalFreeSpace)+" จาก "+Size(d.TotalSize));
        return text.AppendLine("แบตเตอรี่: "+Battery()).AppendLine("เปิดเครื่องมา: "+Uptime()).AppendLine("แอปที่ใช้แรมมากสุด:").Append(topApps).ToString();
    }
    void ClipboardChanged(){
        if(book.NoClips)return;
        try{
            var data=Clipboard.GetDataObject();
            // Password managers mark their copies with these formats; never keep those.
            if(data==null||!data.GetDataPresent(DataFormats.UnicodeText)||data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing"))return;
            var allowed=data.GetData("CanIncludeInClipboardHistory") as MemoryStream;
            if(allowed!=null&&allowed.Length>=4&&BitConverter.ToInt32(allowed.ToArray(),0)==0)return;
            string text=data.GetData(DataFormats.UnicodeText) as string;
            if(String.IsNullOrWhiteSpace(text)||text.Length>20000)return;
            clips.Remove(text);clips.Insert(0,text);if(clips.Count>25)clips.RemoveAt(25);
            if(opened&&tab=="คลิป")Show(tab);
        }catch(ExternalException){} // another app is holding the clipboard; skip this copy
    }
    string clipFilter="ทั้งหมด";
    static bool IsLink(string text){Uri u;string t=(text??"").Trim();return t.Length>0&&!t.Any(Char.IsWhiteSpace)&&Uri.TryCreate(t,UriKind.Absolute,out u)&&(u.Scheme==Uri.UriSchemeHttp||u.Scheme==Uri.UriSchemeHttps);}
    void SaveLink(string text){
        string t=(text??"").Trim();if(!IsLink(t))throw new Exception("ใส่ลิงก์ที่ขึ้นต้นด้วย http:// หรือ https://");if(book.Links.Contains(t))throw new Exception("บันทึกลิงก์นี้แล้ว");
        book.Links.Insert(0,t);try{Services.Save(book);}catch{book.Links.Remove(t);throw;}Hint("บันทึกลิงก์แล้ว · ดูได้ที่หน้าแอป");
    }
    void Clips(){
        Title("Clipboard",book.NoClips?"ปิดการเก็บประวัติอยู่":"คัดลอกล่าสุด "+clips.Count+" รายการ · เก็บในหน่วยความจำ ล้างเมื่อปิดโปรแกรม");
        int control=page.Children.Count;
        Toggle("เก็บประวัติคัดลอก","ข้ามข้อความจากโปรแกรมจัดการรหัสผ่าน",!book.NoClips,v=>{book.NoClips=!v;if(!v)clips.Clear();Services.Save(book);Show(tab);});
        var filters=Row();foreach(var f in new[]{"ทั้งหมด","ข้อความ","ลิงก์"}){string kind=f;var chip=Action(filters,kind,()=>{clipFilter=kind;Show(tab);return Done();});chip.MinHeight=26;chip.FontSize=12;if(kind==clipFilter)chip.Background=Paint("#33333B");}
        if(clips.Count>0)Action(Row(),"ล้างทั้งหมด",()=>{clips.Clear();Show(tab);return Done();});
        var find=Field("");System.Windows.Automation.AutomationProperties.SetName(find,"ค้นหาในคลิปบอร์ด");Label("พิมพ์เพื่อค้นหา · ปักหมุดสิ่งที่วางบ่อยให้อยู่ถาวร",11,"#8B8B94");
        Group(control);var cards=new List<KeyValuePair<Border,string>>();
        if(clips.Count==0&&!book.NoClips){int empty=page.Children.Count;Label("ยังไม่มีข้อความที่คัดลอก",14);Label("กด Ctrl+C ที่ไหนก็ได้ ข้อความจะมาอยู่ที่นี่ให้คัดลอกซ้ำหรือส่งให้ผู้ช่วย",12,"#A1A1AA");Group(empty);}
        foreach(var saved in book.Pins.Concat(clips.Where(x=>!book.Pins.Contains(x))).Where(x=>clipFilter=="ทั้งหมด"||(clipFilter=="ลิงก์")==IsLink(x)).ToList()){
            string text=saved;int card=page.Children.Count;bool pinned=book.Pins.Contains(text);if(pinned)Label("ปักหมุด",11,"#FBBF24");
            var preview=Label(text.Length>280?text.Substring(0,280)+"…":text,13);preview.MaxHeight=72;preview.TextTrimming=TextTrimming.CharacterEllipsis;
            var row=Row();
            Action(row,"คัดลอก",()=>{Clipboard.SetText(text);Hint("คัดลอกแล้ว");return Done();});
            Action(row,"ถามผู้ช่วย",()=>{draft=text;Show("คุย");input.Focus();return Done();});
            if(IsLink(text)){Action(row,"เปิด",()=>{Services.Open(text.Trim());return Done();});Action(row,"บันทึกลิงก์",()=>{SaveLink(text);return Done();});}
            Action(row,pinned?"เลิกปักหมุด":"ปักหมุด",()=>{if(pinned)book.Pins.Remove(text);else{if(book.Pins.Count>=30)throw new Exception("ปักหมุดได้สูงสุด 30 รายการ");book.Pins.Insert(0,text);}Services.Save(book);Show(tab);return Done();});
            if(!pinned)Action(row,"ลบ",()=>{clips.Remove(text);Show(tab);return Done();});
            cards.Add(new KeyValuePair<Border,string>(Group(card),text));
        }
        find.TextChanged+=(s,e)=>{string q=find.Text.Trim();foreach(var c in cards)c.Key.Visibility=q==""||c.Value.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0?Visibility.Visible:Visibility.Collapsed;};
    }
}

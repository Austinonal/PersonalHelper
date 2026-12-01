using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Runtime.InteropServices;

partial class Nocturne {
    readonly DispatcherTimer pulse=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
    readonly SystemMedia media=new SystemMedia();
    TextBlock clock,focusTime,track,artist,homeDate;
    Button focusButton,play; WrapPanel transports;
    string fileName,fileText;
    bool readingMedia,hotkey,lookKey; int? previousLevel; int blinks; ScaleTransform blink;
    DateTime hudUntil,mediaCheck;
    System.Management.ManagementEventWatcher lightWatcher;
    bool mediaKeysOnly;
    void WatchBrightness(){
        if(lightWatcher!=null){try{lightWatcher.Stop();}catch(System.Management.ManagementException){}lightWatcher.Dispose();lightWatcher=null;}
        if(!book.LightHud)return;
        try{
            var watcher=new System.Management.ManagementEventWatcher(@"root\wmi","SELECT * FROM WmiMonitorBrightnessEvent");
            lightWatcher=watcher;
            watcher.EventArrived+=(s,e)=>{int level=Convert.ToInt32(e.NewEvent["Brightness"]);win.Dispatcher.BeginInvoke(new Action(()=>{
                if(book.LightHud&&win.IsVisible)LevelFlash("ความสว่าง",level);
            }));};
            watcher.Start();
        }catch{if(lightWatcher!=null)lightWatcher.Dispose();lightWatcher=null;}
    }
    void LevelFlash(string label,int level){
        var bar=Find<ProgressBar>("HudBar");bar.Value=level;bar.Visibility=Visibility.Visible;Flash(label+"  "+level+"%",3);
    }
    const int HotId=0x4E43,LookId=0x4E44;
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);

    void SetupIsland(){
        var eyes=Find<Canvas>("Eyes");
        var gaze=new TranslateTransform();blink=new ScaleTransform(1,1,17,9);var look=new TransformGroup();look.Children.Add(blink);look.Children.Add(gaze);eyes.RenderTransform=look;
        win.MouseMove+=(s,e)=>{if(!Motion())return;
            var point=e.GetPosition(eyes);double x=Math.Max(-3,Math.Min(3,(point.X-17)/14)),y=Math.Max(-2,Math.Min(2,(point.Y-10)/18));
            gaze.BeginAnimation(TranslateTransform.XProperty,Ease(null,x,180));gaze.BeginAnimation(TranslateTransform.YProperty,Ease(null,y,180));};
        win.MouseLeave+=(s,e)=>{gaze.BeginAnimation(TranslateTransform.XProperty,Ease(null,0,300));gaze.BeginAnimation(TranslateTransform.YProperty,Ease(null,0,300));};
        win.AllowDrop=true;
        win.PreviewDragOver+=(s,e)=>{e.Effects=!thinking&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
        win.Drop+=(s,e)=>{e.Handled=true;if(thinking||!e.Data.GetDataPresent(DataFormats.FileDrop))return;
            var paths=(string[])e.Data.GetData(DataFormats.FileDrop);tab="คุย";Expand(true);
            try{if(paths.Length!=1)throw new IOException("เลือกไฟล์ข้อความครั้งละหนึ่งไฟล์");Attach(paths[0]);}catch(Exception ex){Hint(ex.Message);}};
        win.SourceInitialized+=(s,e)=>{
            var source=(HwndSource)PresentationSource.FromVisual(win);
            hotkey=RegisterHotKey(source.Handle,HotId,0x4003,0x20);lookKey=RegisterHotKey(source.Handle,LookId,0x4003,0x53);
            source.AddHook(delegate(IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled){
                if(msg==0x312&&wp.ToInt32()==HotId){bool open=!opened;Expand(open);if(open)win.Activate();handled=true;}
                else if(msg==0x312&&wp.ToInt32()==LookId){handled=true;var ignored=AskAboutScreen();}
                return IntPtr.Zero;});
            source.Disposed+=(a,b)=>{hotkey=lookKey=false;};
        };
        win.Closing+=(s,e)=>{if(hotkey)UnregisterHotKey(new WindowInteropHelper(win).Handle,HotId);if(lookKey)UnregisterHotKey(new WindowInteropHelper(win).Handle,LookId);pulse.Stop();if(lightWatcher!=null){lightWatcher.Dispose();lightWatcher=null;}};
        pulse.Tick+=(s,e)=>Tick();win.Loaded+=(s,e)=>{WatchBrightness();Tick();pulse.Start();};
    }
    Task AskAboutScreen(){
        if(thinking)return Done();
        return Guard(async()=>{await Look();tab="คุย";Expand(true);Show(tab);input.Focus();Hint("เห็นจอแล้ว · พิมพ์หรือกดพูดเพื่อถาม");});
    }
    static string ReadAttachment(string path){
        string ext=Path.GetExtension(path).ToLowerInvariant();
        if(!new[]{".txt",".md",".csv",".json"}.Contains(ext))throw new IOException("รองรับ TXT, MD, CSV และ JSON");
        using(var stream=File.OpenRead(path)){
            if(stream.Length>65536)throw new IOException("รองรับไฟล์ไม่เกิน 64 KB");
            using(var reader=new StreamReader(stream,new UTF8Encoding(false,true),true)){
                string text=reader.ReadToEnd();if(String.IsNullOrWhiteSpace(text)||text.Contains("\0"))throw new IOException("ไฟล์นี้ไม่มีข้อความที่อ่านได้");return text;
            }
        }
    }
    void Attach(string path){
        fileText=ReadAttachment(path);fileName=Path.GetFileName(path);Show("คุย");input.Focus();Hint("แนบ "+fileName+" แล้ว · พิมพ์คำถามแล้วกดส่ง");
    }
    static int Remaining(Book data,DateTime utc){
        if(data.FocusEnd<=0)return Math.Max(0,data.FocusLeft);
        return (int)Math.Max(0,Math.Min(86400,Math.Ceiling((data.FocusEnd-utc.Ticks)/(double)TimeSpan.TicksPerSecond)));
    }
    static string Duration(int seconds){return (seconds/60).ToString("00")+":"+(seconds%60).ToString("00");}
    void ToggleFocus(bool reset){
        int left=Remaining(book,DateTime.UtcNow);
        if(reset){book.FocusEnd=0;book.FocusLeft=0;}
        else if(book.FocusEnd>0&&left>0){book.FocusLeft=left;book.FocusEnd=0;}
        else {book.FocusEnd=DateTime.UtcNow.AddSeconds(left>0?left:1500).Ticks;book.FocusLeft=0;}
        Services.Save(book);Tick();
    }
    void Tick(){
        var now=DateTime.UtcNow;int left=Remaining(book,now);
        if(Motion()&&++blinks%7==0){var shut=new DoubleAnimationUsingKeyFrames{Duration=TimeSpan.FromMilliseconds(230)};
            shut.KeyFrames.Add(new EasingDoubleKeyFrame(.1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(90))));shut.KeyFrames.Add(new EasingDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(230))));
            blink.BeginAnimation(ScaleTransform.ScaleYProperty,shut);}
        if(book.FocusEnd>0 && left==0){
            book.FocusEnd=0;book.FocusLeft=0;try{Services.Save(book);}catch(Exception ex){Hint(ex.Message);}
            Flash("ครบเวลาโฟกัสแล้ว",8);
        }
        if(book.LevelHud){try{var level=AudioLevel.Read();if(level.HasValue&&previousLevel.HasValue&&level!=previousLevel)LevelFlash("เสียง",level.Value);previousLevel=level;}catch{previousLevel=null;}}
        else previousLevel=null;
        string timer=Duration(left>0?left:1500);
        if(now>=hudUntil)Find<ProgressBar>("HudBar").Visibility=Visibility.Collapsed;
        if(now>=hudUntil)mode.Text=recording||listener!=null?"กำลังฟัง":thinking?"กำลังคิด…":book.FocusEnd>0?timer:book.FocusLeft>0?"พัก "+timer:book.Persona.ToUpperInvariant();
        if(clock!=null)clock.Text=DateTime.Now.ToString("HH:mm");
        if(tab!="หน้าแรก"||drawer.Visibility!=Visibility.Visible)return;
        if(homeDate!=null)homeDate.Text=DateTime.Now.ToString("dddd d MMMM",System.Globalization.CultureInfo.GetCultureInfo("th-TH"));
        if(focusTime!=null)focusTime.Text=timer;
        if(focusButton!=null)focusButton.Content=book.FocusEnd>0?"พักเวลา":book.FocusLeft>0?"ทำต่อ":"เริ่มโฟกัส";
        if(now>=mediaCheck&&!readingMedia){mediaCheck=now.AddSeconds(3);RefreshMedia();}
    }
    void Flash(string text,int seconds){mode.Text=text;hudUntil=DateTime.UtcNow.AddSeconds(seconds);}
    async void RefreshMedia(){
        if(readingMedia)return;readingMedia=true;
        try{var result=await media.Read();if(tab!="หน้าแรก"||track==null)return;
            mediaKeysOnly=false;track.Text=result[0];artist.Text=result[1];play.Content=result[2]=="playing"?"Ⅱ":"▶";transports.IsEnabled=result[2]!="";}
        catch{if(tab=="หน้าแรก"&&track!=null){mediaKeysOnly=true;track.Text="คุมสื่อด้วยปุ่มระบบ";artist.Text="Windows ยังไม่ส่งข้อมูลเพลง";transports.IsEnabled=true;mediaCheck=DateTime.UtcNow.AddSeconds(30);}}
        finally{readingMedia=false;}
    }
    static TextBlock CardText(Panel panel,string text,int size,string color){
        var label=new TextBlock{Text=text,FontSize=size,Foreground=Paint(color),TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap,Margin=new Thickness(0,2,0,2)};
        panel.Children.Add(label);return label;
    }
    StackPanel Card(Grid grid,int column,string top,string bottom){
        var content=new StackPanel();
        var box=new Border{CornerRadius=new CornerRadius(14),Padding=new Thickness(14),Margin=new Thickness(3,4,3,4),Child=content,
            Background=new LinearGradientBrush((Color)ColorConverter.ConvertFromString(top),(Color)ColorConverter.ConvertFromString(bottom),65)};
        Grid.SetColumn(box,column);grid.Children.Add(box);return content;
    }
    void Home(){
        homeDate=Label(DateTime.Now.ToString("dddd d MMMM",System.Globalization.CultureInfo.GetCultureInfo("th-TH")),14,"#B7D8CD");clock=Label(DateTime.Now.ToString("HH:mm"),38);clock.FontFamily=new FontFamily("Georgia");
        var cards=new Grid();cards.ColumnDefinitions.Add(new ColumnDefinition());cards.ColumnDefinitions.Add(new ColumnDefinition());page.Children.Add(cards);
        var focus=Card(cards,0,"#23233B","#48426C");CardText(focus,"FOCUS  /  สมาธิ",12,"#D4CEE8");focusTime=CardText(focus,Duration(Remaining(book,DateTime.UtcNow)>0?Remaining(book,DateTime.UtcNow):1500),29,"#FAF6FF");
        var focusRow=new WrapPanel();focus.Children.Add(focusRow);
        focusButton=Action(focusRow,book.FocusEnd>0?"พักเวลา":book.FocusLeft>0?"ทำต่อ":"เริ่มโฟกัส",()=>{ToggleFocus(false);return Done();});Action(focusRow,"รีเซ็ต",()=>{ToggleFocus(true);return Done();});
        var music=Card(cards,1,"#202237","#483045");CardText(music,"NOW PLAYING  /  สื่อ",12,"#E7BBCA");
        track=CardText(music,"กำลังตรวจสื่อ…",18,"#FAF6FF");artist=CardText(music,"",12,"#DCD1E1");transports=new WrapPanel{IsEnabled=false};music.Children.Add(transports);
        foreach(int d in new[]{-1,0,1}){int step=d;var b=Action(transports,d<0?"◀":d>0?"▶|":"▶",async()=>{if(mediaKeysOnly){
                byte key=(byte)(step<0?0xB1:step>0?0xB0:0xB3);keybd_event(key,0,0,UIntPtr.Zero);keybd_event(key,0,2,UIntPtr.Zero);
            }else await media.Control(step);mediaCheck=DateTime.MinValue;Tick();});
            b.Padding=new Thickness(8,4,8,4);b.ToolTip=d<0?"เพลงก่อนหน้า":d>0?"เพลงถัดไป":"เล่นหรือพัก";System.Windows.Automation.AutomationProperties.SetName(b,(string)b.ToolTip);if(d==0)play=b;}
        var next=book.Entries.Where(x=>x.Kind=="Planner"&&!x.Done).OrderBy(x=>x.Day).FirstOrDefault();
        Label("งานถัดไป",13,"#B7D8CD");Label(next==null?"ไม่มีงานค้าง":next.Day+"   "+next.Text,17);
        var links=Row();Action(links,"เปิด Planner",()=>{Show("Planner");return Done();});Action(links,"คุยกับผู้ช่วย",()=>{Show("คุย");input.Focus();return Done();});
        Action(links,"ถามเรื่องบนจอ",AskAboutScreen).Background=Paint("#345C9B");Action(links,"โฟลเดอร์",()=>{System.Diagnostics.Process.Start("explorer.exe");return Done();});
        Action(links,"เปิด Spotify",()=>{Services.Open("https://open.spotify.com/");return Done();});mediaCheck=DateTime.MinValue;
    }
    void IslandSettings(){
        Label("แถบด้านบน",18);
        Toggle("แคปซูลลอย","ปิดไว้เพื่อให้แถบติดขอบบนแบบ notch",book.Floating,v=>{book.Floating=v;Services.Save(book);Place();});
        Toggle("แสดงระดับเสียง","กะพริบแถบเมื่อเปลี่ยนระดับเสียง",book.LevelHud,v=>{book.LevelHud=v;Services.Save(book);});
        Toggle("แสดงความสว่าง","ต้องใช้จอที่รายงาน WMI brightness events",book.LightHud,v=>{book.LightHud=v;Services.Save(book);WatchBrightness();});
        Label(hotkey?"Ctrl + Alt + Space   เปิดหรือพับแถบ":"คลิกดวงตาเพื่อเปิดหรือพับแถบ",13,"#B7D8CD");
    }
}

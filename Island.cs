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
    TextBlock clock,focusTime,focusNote,track,artist;
    Button focusButton,play; WrapPanel transports;
    string fileName,fileText;
    bool readingMedia,hotkey,lookKey,talkKey; int? previousLevel; int blinks; ScaleTransform blink;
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
    const int HotId=0x4E43,LookId=0x4E44,TalkId=0x4E45;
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
        // Dragging files over the folded pill springs it open on a page that takes files.
        win.PreviewDragEnter+=(s,e)=>{if(opened||thinking||!e.Data.GetDataPresent(DataFormats.FileDrop))return;if(!TakesFiles())tab="ชั้นวาง";snap=true;try{Expand(true);}finally{snap=false;}};
        win.PreviewDragOver+=(s,e)=>{e.Effects=!thinking&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
        win.Drop+=(s,e)=>{e.Handled=true;if(thinking||!e.Data.GetDataPresent(DataFormats.FileDrop))return;
            var paths=(string[])e.Data.GetData(DataFormats.FileDrop);
            // Converter and chat take drops while open; everywhere else files are parked on the shelf.
            if(opened&&tab=="แปลงไฟล์"&&paths.Any(IsImage)){AddImages(paths);return;}
            if(opened&&tab=="ส่งไฟล์"&&drop!=null){lock(drop.Shared)drop.Shared.AddRange(paths.Where(File.Exists).Where(f=>!drop.Shared.Contains(f)));Show(tab);return;}
            if(!(opened&&tab=="คุย"&&paths.Length==1&&!IsImage(paths[0]))){Shelve(paths);return;}
            try{if(paths.Length!=1)throw new IOException("เลือกไฟล์ข้อความครั้งละหนึ่งไฟล์");Attach(paths[0]);}catch(Exception ex){Hint(ex.Message);}};
        win.SourceInitialized+=(s,e)=>{
            var source=(HwndSource)PresentationSource.FromVisual(win);
            hotkey=RegisterHotKey(source.Handle,HotId,0x4003,0x20);lookKey=RegisterHotKey(source.Handle,LookId,0x4003,0x53);talkKey=RegisterHotKey(source.Handle,TalkId,0x4003,0x4A);AddClipboardFormatListener(source.Handle);
            source.AddHook(delegate(IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled){
                if(msg==0x312&&wp.ToInt32()==HotId){bool open=!opened;snap=true;try{Expand(open);}finally{snap=false;}if(open)win.Activate();handled=true;}
                else if(msg==0x312&&wp.ToInt32()==LookId){handled=true;var ignored=AskAboutScreen();}
                else if(msg==0x312&&wp.ToInt32()==TalkId){handled=true;OpenTalk();}
                else if(msg==0x031D)win.Dispatcher.BeginInvoke(new Action(ClipboardChanged));
                return IntPtr.Zero;});
            source.Disposed+=(a,b)=>{hotkey=lookKey=talkKey=false;};
        };
        win.Closing+=(s,e)=>{StopDrop();if(live&&unsaved>0)try{Services.Save(book);}catch{}if(talkKey)UnregisterHotKey(new WindowInteropHelper(win).Handle,TalkId);if(hotkey)UnregisterHotKey(new WindowInteropHelper(win).Handle,HotId);if(lookKey)UnregisterHotKey(new WindowInteropHelper(win).Handle,LookId);pulse.Stop();if(lightWatcher!=null){lightWatcher.Dispose();lightWatcher=null;}};
        pulse.Tick+=(s,e)=>Tick();win.Loaded+=(s,e)=>{WatchBrightness();Tick();Greet();pulse.Start();};
    }
    Task AskAboutScreen(){
        if(thinking)return Done();
        return Guard(async()=>{await Look();tab="คุย";snap=true;try{Expand(true);}finally{snap=false;}Show(tab);input.Focus();Hint("เห็นจอแล้ว · พิมพ์หรือกดพูดเพื่อถาม");});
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
        else {book.FocusEnd=DateTime.UtcNow.AddSeconds(left>0?left:FocusLength()).Ticks;book.FocusLeft=0;}
        Services.Save(book);Tick();
    }
    void Tick(){
        var now=DateTime.UtcNow;int left=Remaining(book,now);
        if(Motion()&&++blinks%7==0){var shut=new DoubleAnimationUsingKeyFrames{Duration=TimeSpan.FromMilliseconds(230)};
            shut.KeyFrames.Add(new EasingDoubleKeyFrame(.1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(90))));shut.KeyFrames.Add(new EasingDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(230))));
            blink.BeginAnimation(ScaleTransform.ScaleYProperty,shut);}
        if(book.FocusEnd>0 && left==0){
            book.FocusEnd=0;book.FocusLeft=0;FinishFocus();try{Services.Save(book);}catch(Exception ex){Hint(ex.Message);}
            System.Media.SystemSounds.Asterisk.Play();
        }
        TimerTick(now);TrackUsage();SampleLoad();LoadWeather(false);
        if(opened&&tab=="เวลาโลก"&&DateTime.Now.Second==0)Show(tab);
        if(QuickOn()&&now>quickUntil&&!quick.IsKeyboardFocusWithin&&!quick.IsMouseOver&&!thinking&&!recording&&listener==null)HideQuick();
        if(book.LevelHud){try{var level=AudioLevel.Read();if(level.HasValue&&previousLevel.HasValue&&level!=previousLevel)LevelFlash("เสียง",level.Value);previousLevel=level;}catch{previousLevel=null;}}
        else previousLevel=null;
        string timer=Duration(left>0?left:FocusLength());
        if(now>=hudUntil)Find<ProgressBar>("HudBar").Visibility=Visibility.Collapsed;
        int busy=(int)Math.Max(0,(now-busySince).TotalSeconds);string since=(busy/60)+":"+(busy%60).ToString("00");
        if(now>=hudUntil)mode.Text=recording||listener!=null?"● กำลังฟัง "+since:thinking?"✱ กำลังคิด "+since:banner!=null?banner:book.FocusEnd>0?timer:book.BreakEnd>0?"พัก "+Duration((int)Math.Max(0,Math.Ceiling((book.BreakEnd-now.Ticks)/(double)TimeSpan.TicksPerSecond)))
            :countdownEnd.HasValue?"◔ "+Clock(countdownEnd.Value-now):watchStart.HasValue?"◷ "+Clock(Elapsed()):book.FocusLeft>0?"หยุด "+timer:(book.AutoScreen?"◉ ":"")+book.Persona.ToUpperInvariant();
        string eye=thinking?"#FBBF24":recording||listener!=null?"#F87171":now<doneUntil?"#4ADE80":book.Persona=="Trickster"?"#FB7185":"#F4F4F5";
        if(eye!=eyeColor){eyeColor=eye;((System.Windows.Shapes.Path)Find<Canvas>("Eyes").Children[0]).Fill=Paint(eye);}
        if(drawer.Visibility!=Visibility.Visible&&Math.Abs(shell.Width-Math.Min(Folded(),SystemParameters.WorkArea.Width))>1)Place();
        if(book.AutoScreen&&!opened&&!grabbing&&now>=frameDue){frameDue=now.AddSeconds(4);GrabFrame();}
        if(clock!=null){var power=System.Windows.Forms.SystemInformation.PowerStatus;bool battery=!power.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery);
            clock.Text=DateTime.Now.ToString("ddd d MMM  HH:mm",System.Globalization.CultureInfo.GetCultureInfo("th-TH"))+(weather!=null?"  ·  "+Degrees(Part(weather,"current")["temperature_2m"]):"")+(battery?"  ·  "+(power.PowerLineStatus==System.Windows.Forms.PowerLineStatus.Online?"ชาร์จ ":"")+Math.Round(power.BatteryLifePercent*100)+"%":"");}
        if(drop!=null&&now>dropUntil){StopDrop();Flash("ปิด Drop แล้ว",5);if(opened&&tab=="ส่งไฟล์")Show(tab);}
        if(tab=="ระบบ"&&drawer.Visibility==Visibility.Visible)RefreshMachine();
        if(tab!="หน้าแรก"||drawer.Visibility!=Visibility.Visible)return;
        if(focusTime!=null)focusTime.Text=timer;
        if(focusButton!=null)((TextBlock)focusButton.Content).Text=book.FocusEnd>0?"\uE769":"\uE768";
        if(focusNote!=null)focusNote.Text=FocusNote();
        if(now>=mediaCheck&&!readingMedia){mediaCheck=now.AddSeconds(3);RefreshMedia();}
    }
    void Flash(string text,int seconds){mode.Text=text;hudUntil=DateTime.UtcNow.AddSeconds(seconds);}
    // The pill widens while something is running so the live status fits.
    double Folded(){return QuickOn()?420:Pill();}
    double Pill(){return thinking||recording||listener!=null||banner!=null||DateTime.UtcNow<hudUntil?280:212;}
    TextBlock Spinner(){
        var g=Glyph("\uE895");if(!Motion())return g;
        g.RenderTransformOrigin=new Point(.5,.5);spin=new RotateTransform();g.RenderTransform=spin;
        spin.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(0,360,TimeSpan.FromSeconds(1)){RepeatBehavior=RepeatBehavior.Forever});return g;
    }
    // Keeps the latest screen in memory while the panel is folded, so a question uses what was on screen just before opening.
    async void GrabFrame(){
        grabbing=true;
        try{var shot=await Task.Run(()=>Capture.Screen());if(book.AutoScreen)frame=shot;}catch{}
        finally{grabbing=false;}
    }
    async void RefreshMedia(){
        if(readingMedia)return;readingMedia=true;
        try{var result=await media.Read();if(tab!="หน้าแรก"||track==null)return;
            mediaKeysOnly=false;track.Text=result[0];track.ToolTip=result[0];artist.Text=result[1];((TextBlock)play.Content).Text=result[2]=="playing"?"\uE769":"\uE768";transports.IsEnabled=result[2]!="";}
        catch{if(tab=="หน้าแรก"&&track!=null){mediaKeysOnly=true;track.Text="คุมสื่อด้วยปุ่มระบบ";artist.Text="Windows ยังไม่ส่งข้อมูลเพลง";transports.IsEnabled=true;mediaCheck=DateTime.UtcNow.AddSeconds(30);}}
        finally{readingMedia=false;}
    }
    int FocusLength(){return Math.Max(1,Math.Min(180,book.FocusMinutes))*60;}
    string FocusNote(){return book.FocusEnd>0?"กำลังโฟกัส":book.FocusLeft>0?"พักอยู่ · กดเพื่อทำต่อ":"พร้อม · "+FocusLength()/60+" นาที";}
    // Startup nudge: what is due today, shown in the pill for a few seconds.
    void Greet(){
        string today=Stamp(DateTime.Today);int due=book.Entries.Count(x=>x.Kind=="Planner"&&!x.Done&&String.CompareOrdinal(x.Day,today)<=0);
        if(due>0){Flash("วันนี้มี "+due+" งาน",8);Place();}
    }
    Grid Tile(Grid row,int column,string top,string bottom,string caption){
        var inside=new Grid();
        var box=new Border{CornerRadius=new CornerRadius(14),Padding=new Thickness(12,9,9,9),Margin=new Thickness(3),Height=112,Child=inside,
            Background=new LinearGradientBrush((Color)ColorConverter.ConvertFromString(top),(Color)ColorConverter.ConvertFromString(bottom),new Point(0,0),new Point(.35,1))};
        Grid.SetColumn(box,column);row.Children.Add(box);
        inside.Children.Add(new TextBlock{Text=caption,FontSize=11,FontWeight=FontWeights.SemiBold,Foreground=Paint("#E4E4E7"),VerticalAlignment=VerticalAlignment.Top,TextWrapping=TextWrapping.NoWrap});
        return inside;
    }
    // Big value and caption sit bottom-left, leaving room for the round button on the right.
    TextBlock[] Big(Grid tile,string value,string note,double size=22){
        var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,38,0)};tile.Children.Add(stack);
        var big=new TextBlock{Text=value,FontSize=size,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,TextWrapping=TextWrapping.NoWrap,TextTrimming=TextTrimming.CharacterEllipsis};
        var small=new TextBlock{Text=note,FontSize=11,Foreground=Paint("#D4D4D8"),TextWrapping=TextWrapping.NoWrap,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,1,0,0)};
        big.ToolTip=value;if(note!="")small.ToolTip=note; // trimmed text stays readable on hover
        stack.Children.Add(big);stack.Children.Add(small);return new[]{big,small};
    }
    Button Round(Panel parent,string glyph,string name,Func<Task> action){
        var b=Styled(Action(parent,"",action),"Round");b.Content=Glyph(glyph,13);b.Margin=new Thickness(0);b.ToolTip=name;
        b.HorizontalAlignment=HorizontalAlignment.Right;b.VerticalAlignment=VerticalAlignment.Bottom;System.Windows.Automation.AutomationProperties.SetName(b,name);return b;
    }
    Button Mini(Panel parent,string glyph,string name,Func<Task> action){
        var b=Styled(Action(parent,"",action),"Icon");b.Content=Glyph(glyph,13);b.ToolTip=name;b.Margin=new Thickness(0);b.MinHeight=28;b.MinWidth=28;b.Padding=new Thickness(5);
        System.Windows.Automation.AutomationProperties.SetName(b,name);return b;
    }
    void Home(){
        var tiles=new Grid();foreach(double share in new[]{1,1,1.35,1})tiles.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(share,GridUnitType.Star)});page.Children.Add(tiles);
        var pending=book.Entries.Where(x=>x.Kind=="Planner"&&!x.Done).OrderBy(x=>x.Day).ToList();
        var ai=Tile(tiles,0,"#06080F","#1D4ED8",book.Persona=="Muse"?"MOONLIT MUSE":"VELVET TRICKSTER");
        Big(ai,book.Ollama?"Ollama":"Gemini",book.AutoScreen?"◉ เห็นจออยู่":"ดูจอ · Ctrl+Alt+S",18);
        Round(ai,"\uE7B3","ถามเรื่องบนจอ",AskAboutScreen);
        var planner=Tile(tiles,1,"#120804","#C2410C","PLANNER");
        Big(planner,pending.Count==0?"ว่าง":pending.Count+" งาน",pending.Count==0?"ไม่มีงานค้าง":pending[0].Text,18);
        Round(planner,"\uE710","เพิ่มงานใน Planner",()=>{Show("Planner");return Done();});
        var music=Tile(tiles,2,"#12060A","#9F1239","MUSIC");
        var art=new Grid{Width=30,Height=30,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top};
        art.Children.Add(new Border{CornerRadius=new CornerRadius(12),Background=new LinearGradientBrush(Color.FromRgb(0xFB,0x71,0x85),Color.FromRgb(0x88,0x13,0x37),90)});
        art.Children.Add(new System.Windows.Shapes.Ellipse{Width=10,Height=10,Fill=Paint("#FFE4E6"),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,5,5,0)});
        music.Children.Add(art);
        var words=Big(music,"กำลังตรวจสื่อ…","",15);track=words[0];artist=words[1];
        transports=new WrapPanel{IsEnabled=false,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom};music.Children.Add(transports);
        ((FrameworkElement)words[0].Parent).Margin=new Thickness(0,0,0,36);
        foreach(int d in new[]{-1,0,1}){int step=d;Func<Task> press=async()=>{if(mediaKeysOnly){
                byte key=(byte)(step<0?0xB1:step>0?0xB0:0xB3);keybd_event(key,0,0,UIntPtr.Zero);keybd_event(key,0,2,UIntPtr.Zero);
            }else await media.Control(step);mediaCheck=DateTime.MinValue;Tick();};
            string name=d<0?"เพลงก่อนหน้า":d>0?"เพลงถัดไป":"เล่นหรือพัก";
            if(d==0){play=Round(transports,"\uE768",name,press);play.VerticalAlignment=VerticalAlignment.Center;play.Margin=new Thickness(4,0,4,0);}
            else Mini(transports,d<0?"\uE892":"\uE893",name,press).VerticalAlignment=VerticalAlignment.Center;
        }
        var focus=Tile(tiles,3,"#0C0716","#7C3AED","FOCUS");
        var timer=Big(focus,Duration(Remaining(book,DateTime.UtcNow)>0?Remaining(book,DateTime.UtcNow):FocusLength()),FocusNote());focusTime=timer[0];focusNote=timer[1];
        focusButton=Round(focus,book.FocusEnd>0?"\uE769":"\uE768","เริ่มหรือพักโฟกัส",()=>{ToggleFocus(false);return Done();});
        var presets=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,2,0,0)};page.Children.Add(presets);
        presets.Children.Add(new TextBlock{Text="FOCUS",FontSize=11,FontWeight=FontWeights.SemiBold,Foreground=Paint("#8B8B94"),Margin=new Thickness(0,0,8,0)});
        foreach(int minutes in new[]{5,15,25,50}){int length=minutes;var chip=Action(presets,length+" นาที",()=>{
                book.FocusMinutes=length;book.FocusEnd=DateTime.UtcNow.AddMinutes(length).Ticks;book.FocusLeft=0;Services.Save(book);Tick();Hint("เริ่มโฟกัส "+length+" นาที");return Done();});
            chip.MinHeight=24;chip.Padding=new Thickness(9,1,9,1);chip.FontSize=11.5;if(length==book.FocusMinutes)chip.Background=Paint("#26262B");}
        var reset=Mini(focus,"\uE72C","รีเซ็ตโฟกัส",()=>{ToggleFocus(true);return Done();});reset.HorizontalAlignment=HorizontalAlignment.Right;reset.VerticalAlignment=VerticalAlignment.Top;reset.Margin=new Thickness(0,-6,-4,0);
        mediaCheck=DateTime.MinValue;
    }
    void IslandSettings(){
        Label("แถบด้านบน",14);
        Toggle("แคปซูลลอย","ปิดไว้เพื่อให้แถบติดขอบบนแบบ notch",book.Floating,v=>{book.Floating=v;Services.Save(book);Place();});
        Toggle("แสดงระดับเสียง","กะพริบแถบเมื่อเปลี่ยนระดับเสียง",book.LevelHud,v=>{book.LevelHud=v;Services.Save(book);});
        Toggle("แสดงความสว่าง","ต้องใช้จอที่รายงาน WMI brightness events",book.LightHud,v=>{book.LightHud=v;Services.Save(book);WatchBrightness();});
        Label(hotkey?"Ctrl + Alt + Space   เปิดหรือพับแถบ":"คลิกดวงตาเพื่อเปิดหรือพับแถบ",13,"#B7D8CD");
    }
}

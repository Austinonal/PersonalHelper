using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

partial class Nocturne {
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    // ---------- Weather (Open-Meteo, free, no key) ----------
    IDictionary<string,object> weather; DateTime weatherAt; bool loadingWeather;
    static string Sky(int code){return code==0?"ท้องฟ้าแจ่มใส":code<=2?"มีเมฆบางส่วน":code==3?"เมฆมาก":code<=48?"หมอก":code<=57?"ฝนปรอย":code<=67?"ฝนตก":code<=77?"หิมะ":code<=82?"ฝนเป็นช่วง ๆ":code<=86?"หิมะ":"พายุฝนฟ้าคะนอง";}
    string Degrees(object celsius){double c=Convert.ToDouble(celsius,Inv);return Math.Round(book.Fahrenheit?c*9/5+32:c)+"°";}
    static IDictionary<string,object> Part(IDictionary<string,object> d,string key){return (IDictionary<string,object>)d[key];}
    static object[] Series(IDictionary<string,object> d,string part,string key){return (object[])Part(d,part)[key];}
    async void LoadWeather(bool force){
        if(loadingWeather||(!force&&weather!=null&&DateTime.UtcNow-weatherAt<TimeSpan.FromMinutes(30))||(!force&&DateTime.UtcNow<weatherRetry))return;
        loadingWeather=true;string problem=null;
        try{
            weather=(IDictionary<string,object>)await Services.Request("https://api.open-meteo.com/v1/forecast?latitude="+book.Lat.ToString(Inv)+"&longitude="+book.Lon.ToString(Inv)
                +"&current=temperature_2m,relative_humidity_2m,wind_speed_10m,weather_code,uv_index&hourly=temperature_2m,weather_code&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=6");
            weatherAt=DateTime.UtcNow;
        }catch(Exception ex){problem="อ่านสภาพอากาศไม่ได้ · "+ex.GetBaseException().Message;weatherRetry=DateTime.UtcNow.AddMinutes(10);}
        finally{loadingWeather=false;}
        if(opened&&tab=="สภาพอากาศ"){Show(tab);if(problem!=null)Hint(problem);}
    }
    DateTime weatherRetry;
    void WeatherPage(){
        LoadWeather(false);
        Title("Weather",book.City+(weather==null?(loadingWeather?" · กำลังโหลด…":""):" · อัปเดต "+weatherAt.ToLocalTime().ToString("HH:mm")));
        int now=page.Children.Count;
        if(weather!=null){
            var c=Part(weather,"current");var big=Label(Degrees(c["temperature_2m"]),30);big.FontWeight=FontWeights.SemiBold;
            Label(Sky(Convert.ToInt32(c["weather_code"])),14);
            Label("ความชื้น "+c["relative_humidity_2m"]+"%  ·  ลม "+Math.Round(Convert.ToDouble(c["wind_speed_10m"],Inv))+" กม./ชม.  ·  UV "+Math.Round(Convert.ToDouble(c["uv_index"],Inv),1),12,"#A1A1AA");
        }else Label(loadingWeather?"กำลังโหลด…":"ยังไม่มีข้อมูล · ต่ออินเทอร์เน็ตแล้วกดรีเฟรช",13,"#8B8B94");
        var units=Row();
        foreach(bool f in new[]{false,true}){bool fahrenheit=f;var chip=Action(units,f?"°F":"°C",()=>{book.Fahrenheit=fahrenheit;Services.Save(book);Show(tab);return Done();});chip.MinHeight=24;if(f==book.Fahrenheit)chip.Background=Paint("#33333B");}
        Action(units,"รีเฟรช",()=>{LoadWeather(true);return Done();});
        Group(now);
        if(weather!=null){
            int hours=page.Children.Count;Label("ชั่วโมงถัดไป",12,"#8B8B94");
            var times=Series(weather,"hourly","time");string stamp=DateTime.Now.ToString("yyyy-MM-dd'T'HH':00'",Inv);
            int first=Math.Max(0,Array.FindIndex(times,t=>String.CompareOrdinal((string)t,stamp)>=0));
            var strip=new System.Windows.Controls.Primitives.UniformGrid{Columns=6,Margin=new Thickness(0,4,0,0)};page.Children.Add(strip);
            for(int i=first;i<Math.Min(times.Length,first+6);i++){
                var cell=new StackPanel();strip.Children.Add(cell);
                cell.Children.Add(new TextBlock{Text=((string)times[i]).Substring(11,5),FontSize=11,Foreground=Paint("#8B8B94"),HorizontalAlignment=HorizontalAlignment.Center});
                cell.Children.Add(new TextBlock{Text=Degrees(Series(weather,"hourly","temperature_2m")[i]),FontSize=15,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,HorizontalAlignment=HorizontalAlignment.Center});
                string sky=Sky(Convert.ToInt32(Series(weather,"hourly","weather_code")[i]));
                cell.Children.Add(new TextBlock{Text=sky,ToolTip=sky,FontSize=11,Foreground=Paint("#A1A1AA"),HorizontalAlignment=HorizontalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap});
            }
            Group(hours);
            int days=page.Children.Count;Label("วันถัดไป",12,"#8B8B94");var dates=Series(weather,"daily","time");
            for(int i=1;i<dates.Length;i++){
                var row=new DockPanel{Margin=new Thickness(0,2,0,0)};page.Children.Add(row);
                var range=new TextBlock{Text=Degrees(Series(weather,"daily","temperature_2m_min")[i])+" / "+Degrees(Series(weather,"daily","temperature_2m_max")[i]),FontSize=12.5,Foreground=Paint("#F4F4F5")};DockPanel.SetDock(range,Dock.Right);row.Children.Add(range);
                row.Children.Add(new TextBlock{Text=Day((string)dates[i]).ToString("ddd d",Thai)+"  ·  "+Sky(Convert.ToInt32(Series(weather,"daily","weather_code")[i])),FontSize=12.5,Foreground=Paint("#E4E4E7"),TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap});
            }
            Group(days);
        }
        int place=page.Children.Count;Label("เมือง",14);var city=Field(book.City);System.Windows.Automation.AutomationProperties.SetName(city,"ชื่อเมือง");
        Action(Row(),"เปลี่ยนเมือง",async()=>{
            string name=city.Text.Trim();if(name=="")throw new Exception("พิมพ์ชื่อเมืองก่อน");
            var found=(IDictionary<string,object>)await Services.Request("https://geocoding-api.open-meteo.com/v1/search?count=1&language=th&format=json&name="+Uri.EscapeDataString(name));
            object list;if(!found.TryGetValue("results",out list)||((object[])list).Length==0)throw new Exception("ไม่พบเมืองนี้");
            var hit=(IDictionary<string,object>)((object[])list)[0];
            book.City=(string)hit["name"];book.Lat=Convert.ToDouble(hit["latitude"],Inv);book.Lon=Convert.ToDouble(hit["longitude"],Inv);Services.Save(book);
            weather=null;LoadWeather(true);Show(tab);});
        Group(place);
    }
    // ---------- Units ----------
    static readonly string[] unitKinds={"ความยาว","น้ำหนัก","อุณหภูมิ","พื้นที่","ปริมาตร","ความเร็ว","ข้อมูล","เวลา","เงิน"};
    static KeyValuePair<string,double> U(string name,double toBase){return new KeyValuePair<string,double>(name,toBase);}
    static KeyValuePair<string,double>[] UnitList(string kind){
        switch(kind){
            case "ความยาว":return new[]{U("มม.",.001),U("ซม.",.01),U("เมตร",1),U("กม.",1000),U("นิ้ว",.0254),U("ฟุต",.3048),U("หลา",.9144),U("ไมล์",1609.344),U("วา",2)};
            case "น้ำหนัก":return new[]{U("กรัม",.001),U("กก.",1),U("ตัน",1000),U("ออนซ์",.028349523125),U("ปอนด์",.45359237)};
            case "อุณหภูมิ":return new[]{U("°C",0),U("°F",0),U("K",0)};
            case "พื้นที่":return new[]{U("ตร.ม.",1),U("ตร.วา",4),U("งาน",400),U("ไร่",1600),U("ตร.กม.",1e6),U("ตร.ฟุต",.09290304),U("เอเคอร์",4046.8564224)};
            case "ปริมาตร":return new[]{U("มล.",.001),U("ลิตร",1),U("ลบ.ม.",1000),U("แกลลอน US",3.785411784),U("ออนซ์ US",.0295735295625),U("ถ้วย US",.2365882365)};
            case "ความเร็ว":return new[]{U("ม./วินาที",1),U("กม./ชม.",1/3.6),U("ไมล์/ชม.",.44704),U("น็อต",1852/3600.0)};
            case "ข้อมูล":return new[]{U("B",1),U("KB",1024),U("MB",1048576),U("GB",1073741824),U("TB",1099511627776)};
            case "เวลา":return new[]{U("วินาที",1),U("นาที",60),U("ชั่วโมง",3600),U("วัน",86400),U("สัปดาห์",604800)};
            default:return new[]{"THB","USD","EUR","JPY","GBP","CNY","KRW","SGD"}.Select(c=>U(c,0)).ToArray();
        }
    }
    static double ConvertUnit(string kind,double value,string from,string to,IDictionary<string,object> rates){
        if(kind=="อุณหภูมิ"){double c=from=="°F"?(value-32)*5/9:from=="K"?value-273.15:value;return to=="°F"?c*9/5+32:to=="K"?c+273.15:c;}
        if(kind=="เงิน"){if(rates==null)throw new Exception("กำลังโหลดอัตราแลกเปลี่ยน…");return value/Convert.ToDouble(rates[from],Inv)*Convert.ToDouble(rates[to],Inv);}
        var table=UnitList(kind);return value*table.First(u=>u.Key==from).Value/table.First(u=>u.Key==to).Value;
    }
    static string Number(double v){return Math.Abs(v)>=1e12||(Math.Abs(v)<1e-4&&v!=0)?v.ToString("G6",Inv):v.ToString("#,##0.####",Inv);}
    string unitKind="ความยาว",unitValue="1",unitFrom,unitTo; IDictionary<string,object> rates; DateTime ratesAt; readonly List<string> conversions=new List<string>();
    async void LoadRates(){
        if(rates!=null&&DateTime.UtcNow-ratesAt<TimeSpan.FromHours(6))return;
        try{var data=(IDictionary<string,object>)await Services.Request("https://open.er-api.com/v6/latest/USD");rates=(IDictionary<string,object>)data["rates"];ratesAt=DateTime.UtcNow;if(opened&&tab=="แปลงหน่วย")Show(tab);}
        catch(Exception ex){Hint("อ่านอัตราแลกเปลี่ยนไม่ได้ · "+ex.GetBaseException().Message);}
    }
    void UnitsPage(){
        if(unitKind=="เงิน")LoadRates();
        Title("Units","แปลงหน่วยและสกุลเงิน"+(unitKind=="เงิน"&&rates!=null?" · อัตราเมื่อ "+ratesAt.ToLocalTime().ToString("HH:mm"):""));
        int pick=page.Children.Count;Label("หมวด",12,"#8B8B94");var kinds=Row();
        foreach(var k in unitKinds){string kind=k;var chip=Action(kinds,kind,()=>{unitKind=kind;unitFrom=unitTo=null;Show(tab);return Done();});chip.MinHeight=24;chip.FontSize=11.5;if(kind==unitKind)chip.Background=Paint("#33333B");}
        Group(pick);
        var names=UnitList(unitKind).Select(u=>u.Key).ToList();
        if(unitFrom==null||!names.Contains(unitFrom)||!names.Contains(unitTo)){unitFrom=names[unitKind=="เงิน"?1:0];unitTo=names[unitKind=="เงิน"?0:1];}
        int work=page.Children.Count;
        var amount=Field(unitValue);System.Windows.Automation.AutomationProperties.SetName(amount,"จำนวน");
        var from=new ComboBox{ItemsSource=names,SelectedItem=unitFrom};page.Children.Add(from);
        Action(Row(),"⇅ สลับ",()=>{var t=unitFrom;unitFrom=unitTo;unitTo=t;Show(tab);return Done();});
        var to=new ComboBox{ItemsSource=names,SelectedItem=unitTo};page.Children.Add(to);
        var result=Label("",22);result.FontWeight=FontWeights.SemiBold;
        System.Action update=()=>{
            unitValue=amount.Text;unitFrom=(string)from.SelectedItem;unitTo=(string)to.SelectedItem;double v;
            if(!Double.TryParse(amount.Text.Replace(",",""),NumberStyles.Float,Inv,out v)){result.Text="ใส่ตัวเลข";return;}
            try{result.Text=Number(ConvertUnit(unitKind,v,unitFrom,unitTo,rates))+" "+unitTo;}catch(Exception ex){result.Text=ex.Message;}
        };
        amount.TextChanged+=(s,e)=>update();from.SelectionChanged+=(s,e)=>update();to.SelectionChanged+=(s,e)=>update();update();
        Func<Task> keep=()=>{string line=amount.Text.Trim()+" "+unitFrom+" = "+result.Text;conversions.Remove(line);conversions.Insert(0,line);if(conversions.Count>8)conversions.RemoveAt(8);Show(tab);return Done();};
        amount.KeyDown+=async(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;await Guard(keep);}};
        Action(Row(),"เก็บไว้ในรายการล่าสุด",keep);
        Group(work,"#111114",2);
        if(conversions.Count>0){int recent=page.Children.Count;Label("ล่าสุด",12,"#8B8B94");foreach(var c in conversions)Label(c,12,"#E4E4E7");Group(recent);}
    }
    // ---------- World clock ----------
    static string City(TimeZoneInfo zone){string n=zone.DisplayName;int close=n.IndexOf(") ");return close>0?n.Substring(close+2):n;}
    void ClockPage(){
        var now=DateTime.UtcNow;
        Title("World clock","ที่นี่ "+DateTime.Now.ToString("HH:mm · dddd d MMM",Thai));
        int list=page.Children.Count;
        foreach(var id in book.Zones.ToList()){
            TimeZoneInfo zone;try{zone=TimeZoneInfo.FindSystemTimeZoneById(id);}catch(TimeZoneNotFoundException){continue;}catch(InvalidTimeZoneException){continue;}
            var there=TimeZoneInfo.ConvertTimeFromUtc(now,zone);double diff=Math.Round((there-DateTime.Now).TotalHours*2)/2;int shift=(there.Date-DateTime.Today).Days;bool night=there.Hour>=22||there.Hour<7;
            var row=new DockPanel{Margin=new Thickness(0,3,0,1)};page.Children.Add(row);string zoneId=id;
            DockPanel.SetDock(Mini(row,"","เอาออก",()=>{book.Zones.Remove(zoneId);Services.Save(book);Show(tab);return Done();}),Dock.Right);
            var time=new TextBlock{Text=there.ToString("HH:mm"),FontSize=20,FontFamily=new FontFamily("Cascadia Mono, Consolas"),Foreground=Paint(night?"#8B8B94":"#F4F4F5"),Margin=new Thickness(8,0,4,0)};DockPanel.SetDock(time,Dock.Right);row.Children.Add(time);
            var name=new StackPanel();row.Children.Add(name);
            name.Children.Add(new TextBlock{Text=City(zone),ToolTip=zone.DisplayName,FontSize=13,Foreground=Paint("#F4F4F5"),TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap});
            name.Children.Add(new TextBlock{Text=(diff>=0?"+":"")+diff.ToString("0.#",Inv)+" ชม."+(shift>0?" · พรุ่งนี้":shift<0?" · เมื่อวาน":"")+(night?" · กลางคืน":""),FontSize=11,Foreground=Paint("#A1A1AA")});
        }
        if(book.Zones.Count==0){Label("เพิ่มเมืองที่คุยงานด้วย จะได้รู้ก่อนทักว่าที่นั่นกี่โมง",12,"#8B8B94");
            var suggest=Row();foreach(var pair in new[]{new[]{"โตเกียว","Tokyo Standard Time"},new[]{"ลอนดอน","GMT Standard Time"},new[]{"นิวยอร์ก","Eastern Standard Time"},new[]{"ซิดนีย์","AUS Eastern Standard Time"}}){string id=pair[1];Action(suggest,pair[0],()=>{book.Zones.Add(id);Services.Save(book);Show(tab);return Done();});}}
        Group(list,"#111114",2);
        int add=page.Children.Count;Label("เพิ่มเมือง",14);
        var all=TimeZoneInfo.GetSystemTimeZones();var zones=new ComboBox{ItemsSource=all.Select(z=>z.DisplayName).ToList()};page.Children.Add(zones);
        Action(Row(),"เพิ่ม",()=>{var z=all.FirstOrDefault(x=>x.DisplayName==(string)zones.SelectedItem);if(z==null)throw new Exception("เลือกเขตเวลาก่อน");if(!book.Zones.Contains(z.Id)){book.Zones.Add(z.Id);Services.Save(book);}Show(tab);return Done();});
        Group(add);
    }
    // ---------- Message on the pill ----------
    string banner,bannerColor="#60A5FA"; bool bannerPulse;
    static readonly string[] bannerColors={"#60A5FA","#4ADE80","#FBBF24","#F87171","#C084FC"};
    void ApplyBanner(){
        mode.BeginAnimation(UIElement.OpacityProperty,null);mode.Foreground=Paint(banner!=null?bannerColor:"#A1A1AA");if(banner!=null)mode.Text=banner;
        if(banner!=null&&bannerPulse&&Motion())mode.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(1,.45,TimeSpan.FromSeconds(1.2)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});
        Place();
    }
    void MessagePage(){
        Title("Message",banner==null?"ข้อความสั้น ๆ บนแถบด้านบน ใช้ตอนแชร์จอหรือไม่อยู่":"กำลังแสดง “"+banner+"”");
        int write=page.Children.Count;var text=Field(banner??"");System.Windows.Automation.AutomationProperties.SetName(text,"ข้อความบนแถบ");
        var presets=Row();foreach(var p in new[]{"กำลังประชุม","ติดสายอยู่","กลับมาใน 10 นาที","ห้ามรบกวน"}){string preset=p;var chip=Action(presets,preset,()=>{text.Text=preset;return Done();});chip.MinHeight=24;chip.FontSize=11.5;}
        var colors=Row();var dots=new List<Button>();
        foreach(var c in bannerColors){string color=c;var dot=Styled(Action(colors,"",()=>{bannerColor=color;foreach(var d in dots)d.Background=(string)d.Tag==color?Paint("#33333B"):Brushes.Transparent;if(banner!=null)ApplyBanner();return Done();}),"Icon");
            dot.Tag=color;dot.Content=new System.Windows.Shapes.Ellipse{Width=14,Height=14,Fill=Paint(color)};dot.ToolTip="สี";if(color==bannerColor)dot.Background=Paint("#33333B");dots.Add(dot);}
        Toggle("กะพริบเบา ๆ",null,bannerPulse,v=>{bannerPulse=v;if(banner!=null)ApplyBanner();});
        var go=Row();
        Action(go,"แสดงบนแถบ",()=>{string t=text.Text.Trim();if(t=="")throw new Exception("พิมพ์ข้อความก่อน");banner=t.Length>40?t.Substring(0,40):t;ApplyBanner();Show(tab);return Done();}).Background=Paint("#2563EB");
        if(banner!=null)Action(go,"เอาออก",()=>{banner=null;ApplyBanner();Show(tab);return Done();});
        Group(write,"#111114",2);
    }
    // ---------- File shelf ----------
    void Shelve(IEnumerable<string> paths){
        int added=0;foreach(var p in paths)if(!book.Shelf.Contains(p)){book.Shelf.Add(p);added++;}
        try{Services.Save(book);}catch(IOException){}
        Flash("วางไว้บนชั้น "+added+" ไฟล์",4);if(opened)Show("ชั้นวาง");
    }
    // Lets a row be dragged out to Explorer, mail or chat apps as real files.
    void Draggable(FrameworkElement item,Func<string[]> files){
        var start=new Point();bool armed=false;
        item.PreviewMouseLeftButtonDown+=(s,e)=>{start=e.GetPosition(item);armed=true;};
        item.PreviewMouseLeftButtonUp+=(s,e)=>armed=false;
        item.PreviewMouseMove+=(s,e)=>{
            if(!armed||e.LeftButton!=MouseButtonState.Pressed)return;var p=e.GetPosition(item);
            if(Math.Abs(p.X-start.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(p.Y-start.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            armed=false;var paths=files().Where(x=>File.Exists(x)||Directory.Exists(x)).ToArray();if(paths.Length==0)return;
            keepPanelOpen=true;try{DragDrop.DoDragDrop(item,new DataObject(DataFormats.FileDrop,paths),DragDropEffects.Copy);}finally{keepPanelOpen=false;}
        };
    }
    void ShelfPage(){
        book.Shelf.RemoveAll(p=>!File.Exists(p)&&!Directory.Exists(p));
        Title("Shelf",book.Shelf.Count==0?"ลากไฟล์มาวางบนแถบเพื่อพักไว้ แล้วลากออกไปใส่อีเมล แชต หรือโฟลเดอร์ทีหลัง":book.Shelf.Count+" ไฟล์ · ลากแต่ละแถวออกไปวางที่ไหนก็ได้");
        int list=page.Children.Count;
        foreach(var p in book.Shelf.ToList()){
            string path=p;var row=new DockPanel{Background=Brushes.Transparent,Margin=new Thickness(0,2,0,2),Cursor=Cursors.Hand,ToolTip="ลากออกไปวาง · "+path};page.Children.Add(row);
            DockPanel.SetDock(Mini(row,"","เอาออกจากชั้น",()=>{book.Shelf.Remove(path);Services.Save(book);Show(tab);return Done();}),Dock.Right);
            DockPanel.SetDock(Mini(row,"","เปิด",()=>{Services.Open(path);return Done();}),Dock.Right);
            var icon=Glyph(Directory.Exists(path)?"":IsImage(path)?"":"",15);icon.Margin=new Thickness(0,0,8,0);icon.Foreground=Paint("#60A5FA");DockPanel.SetDock(icon,Dock.Left);row.Children.Add(icon);
            var name=new StackPanel();row.Children.Add(name);
            name.Children.Add(new TextBlock{Text=Path.GetFileName(path),FontSize=13,Foreground=Paint("#F4F4F5"),TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap});
            name.Children.Add(new TextBlock{Text=File.Exists(path)?Size(new FileInfo(path).Length):"โฟลเดอร์",FontSize=11,Foreground=Paint("#A1A1AA")});
            Draggable(row,()=>new[]{path});
        }
        if(book.Shelf.Count==0)Label("ยังว่าง",13,"#8B8B94");
        Group(list,"#111114",2);
        int act=page.Children.Count;Label("ทั้งหมด",14);
        if(book.Shelf.Count>0){
            var handle=new Border{Background=Paint("#1C1C21"),CornerRadius=new CornerRadius(12),Padding=new Thickness(10,8,10,8),Margin=new Thickness(2,2,2,4),Cursor=Cursors.Hand,
                Child=new TextBlock{Text="ลากทั้งหมดออกไปวาง",FontSize=12.5,Foreground=Paint("#F4F4F5")},ToolTip="ลากไปวางใน Explorer อีเมล หรือแชต"};
            page.Children.Add(handle);Draggable(handle,()=>book.Shelf.ToArray());
            var all=Row();
            Action(all,"คัดลอกทั้งหมด",()=>{var files=new System.Collections.Specialized.StringCollection();files.AddRange(book.Shelf.ToArray());Clipboard.SetFileDropList(files);Hint("คัดลอกแล้ว · วางด้วย Ctrl+V ใน Explorer");return Done();});
            Action(all,"ส่งไปมือถือ",()=>{if(drop==null)StartDrop();lock(drop.Shared)drop.Shared.AddRange(book.Shelf.Where(File.Exists).Where(f=>!drop.Shared.Contains(f)));Show("ส่งไฟล์");return Done();});
            if(book.Shelf.Any(IsImage))Action(all,"แปลงรูป",()=>{AddImages(book.Shelf.Where(IsImage));return Done();});
            Action(all,"ล้างชั้น",()=>{book.Shelf.Clear();Services.Save(book);Show(tab);return Done();});
        }else Label("ลากไฟล์จาก Explorer มาวางบนแถบด้านบน",12,"#8B8B94");
        Group(act);
    }
    // ---------- AI coding usage (Claude Code logs already on this PC) ----------
    sealed class CodingStats{public long Input,Output,CacheRead,CacheWrite;public int Messages,Files;public readonly Dictionary<string,long> Days=new Dictionary<string,long>(),Models=new Dictionary<string,long>();}
    CodingStats coding; DateTime codingAt; bool readingCoding;
    static long Num(IDictionary<string,object> d,string key){object v;return d.TryGetValue(key,out v)&&v!=null?Convert.ToInt64(v,Inv):0;}
    static string Tokens(long n){return n>=1000000?(n/1e6).ToString("0.0",Inv)+"M":n>=1000?(n/1e3).ToString("0.#",Inv)+"K":n.ToString(Inv);}
    // Reads the last 30 days of transcripts: one usage block per assistant message, counted once even when a reply was streamed in parts.
    static CodingStats ReadCoding(string root){
        var stats=new CodingStats();var seen=new HashSet<string>();if(!Directory.Exists(root))return stats;var since=DateTime.UtcNow.AddDays(-30);
        foreach(var file in Directory.EnumerateFiles(root,"*.jsonl",SearchOption.AllDirectories)){
            if(File.GetLastWriteTimeUtc(file)<since)continue;stats.Files++;
            using(var reader=new StreamReader(new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))){
                string line;
                while((line=reader.ReadLine())!=null){
                    if(line.IndexOf("\"usage\"",StringComparison.Ordinal)<0)continue;
                    IDictionary<string,object> entry;try{entry=Services.Json.DeserializeObject(line) as IDictionary<string,object>;}catch(ArgumentException){continue;}catch(InvalidOperationException){continue;}
                    object m,u,id,ts,model;if(entry==null||!entry.TryGetValue("message",out m))continue;
                    var message=m as IDictionary<string,object>;if(message==null||!message.TryGetValue("usage",out u)||!(u is IDictionary<string,object>))continue;
                    if(message.TryGetValue("id",out id)&&id is string&&!seen.Add((string)id))continue;
                    var usage=(IDictionary<string,object>)u;long spent=Num(usage,"input_tokens")+Num(usage,"output_tokens");
                    stats.Input+=Num(usage,"input_tokens");stats.Output+=Num(usage,"output_tokens");stats.CacheRead+=Num(usage,"cache_read_input_tokens");stats.CacheWrite+=Num(usage,"cache_creation_input_tokens");stats.Messages++;
                    DateTime when;long sum;
                    if(entry.TryGetValue("timestamp",out ts)&&DateTime.TryParse(ts as string,Inv,DateTimeStyles.AdjustToUniversal|DateTimeStyles.AssumeUniversal,out when)){string day=Stamp(when.ToLocalTime().Date);stats.Days.TryGetValue(day,out sum);stats.Days[day]=sum+spent;}
                    if(message.TryGetValue("model",out model)&&model is string){stats.Models.TryGetValue((string)model,out sum);stats.Models[(string)model]=sum+spent;}
                }
            }
        }
        return stats;
    }
    static string CodingRoot(){return Path.Combine(Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".claude"),"projects");}
    async void LoadCoding(bool force){
        if(readingCoding||(!force&&coding!=null&&DateTime.UtcNow-codingAt<TimeSpan.FromMinutes(1)))return;
        readingCoding=true;string problem=null;
        try{coding=await Task.Run(()=>ReadCoding(CodingRoot()));codingAt=DateTime.UtcNow;}catch(Exception ex){problem="อ่าน log ไม่ได้ · "+ex.GetBaseException().Message;}
        finally{readingCoding=false;}
        if(opened&&tab=="AI Coding"){Show(tab);if(problem!=null)Hint(problem);}
    }
    // Seven bars, today highlighted; shared by Screen time and AI Coding.
    void WeekBars(Func<DateTime,long> value,Func<long,string> describe){
        var today=DateTime.Today;var bars=new Grid{Height=70,Margin=new Thickness(0,6,0,0)};var labels=new Grid();
        var days=Enumerable.Range(0,7).Select(i=>today.AddDays(i-6)).ToList();long most=Math.Max(1,days.Max(value));
        for(int i=0;i<7;i++){
            bars.ColumnDefinitions.Add(new ColumnDefinition());labels.ColumnDefinitions.Add(new ColumnDefinition());long v=value(days[i]);
            var bar=new Border{CornerRadius=new CornerRadius(4),Margin=new Thickness(4,0,4,0),VerticalAlignment=VerticalAlignment.Bottom,Height=Math.Max(3,64.0*v/most),
                Background=Paint(days[i]==today?"#60A5FA":"#3A3A42"),ToolTip=days[i].ToString("dddd",Thai)+" · "+describe(v)};
            Grid.SetColumn(bar,i);bars.Children.Add(bar);
            var name=new TextBlock{Text=days[i].ToString("ddd",Thai),FontSize=11,Foreground=Paint("#8B8B94"),HorizontalAlignment=HorizontalAlignment.Center};Grid.SetColumn(name,i);labels.Children.Add(name);
        }
        page.Children.Add(bars);page.Children.Add(labels);
    }
    void CodingPage(){
        LoadCoding(false);
        Title("AI Coding","จาก log ของ Claude Code ในเครื่องนี้ · 30 วันล่าสุด · ไม่ต้องใช้บัญชีหรือ API key");
        int summary=page.Children.Count;
        if(coding==null||coding.Files==0){
            Label(coding==null?"กำลังอ่าน log…":"ไม่พบ log ของ Claude Code",14);
            if(coding!=null)Label("มองหาใน "+CodingRoot()+" · ใช้ Claude Code บนเครื่องนี้แล้วกลับมาดูอีกครั้ง",12,"#8B8B94");
            Group(summary);return;
        }
        long today;coding.Days.TryGetValue(Stamp(DateTime.Today),out today);
        Label("วันนี้",12,"#8B8B94");var big=Label(Tokens(today)+" tokens",24);big.FontWeight=FontWeights.SemiBold;
        Label("ใช้ติดกัน "+Streak(coding.Days.Keys,DateTime.Today)+" วัน · "+coding.Messages.ToString("#,0")+" ข้อความ · "+coding.Files+" เซสชัน",12,"#A1A1AA");
        Action(Row(),"รีเฟรช",()=>{LoadCoding(true);return Done();});
        Group(summary);
        int week=page.Children.Count;Label("7 วันล่าสุด",12,"#8B8B94");
        WeekBars(d=>{long v;coding.Days.TryGetValue(Stamp(d),out v);return v;},v=>Tokens(v)+" tokens");
        Group(week);
        int total=page.Children.Count;Label("รวม 30 วัน",12,"#8B8B94");
        Label("ส่งเข้า "+Tokens(coding.Input)+" · ตอบกลับ "+Tokens(coding.Output),13);
        Label("แคชอ่าน "+Tokens(coding.CacheRead)+" · แคชเขียน "+Tokens(coding.CacheWrite),12,"#A1A1AA");
        foreach(var model in coding.Models.OrderByDescending(x=>x.Value).Take(3))Label(model.Key+"   "+Tokens(model.Value),12,"#A1A1AA");
        Group(total);
    }
}

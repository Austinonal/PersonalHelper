using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

partial class Nocturne {
    DateTime calMonth=new DateTime(DateTime.Today.Year,DateTime.Today.Month,1),calDay=DateTime.Today;
    readonly Dictionary<string,List<string[]>> events=new Dictionary<string,List<string[]>>();
    bool loadingEvents;
    static readonly string[] weekdays={"อา","จ","อ","พ","พฤ","ศ","ส"};
    // shortcut: fixed-date Thai holidays only; มาฆบูชา วิสาขบูชา อาสาฬหบูชา follow the lunar calendar and need a yearly table.
    static readonly Dictionary<string,string> holidays=new Dictionary<string,string>{{"01-01","วันขึ้นปีใหม่"},{"04-06","วันจักรี"},{"04-13","วันสงกรานต์"},{"04-14","วันสงกรานต์"},{"04-15","วันสงกรานต์"},
        {"05-01","วันแรงงาน"},{"05-04","วันฉัตรมงคล"},{"06-03","วันเฉลิมพระชนมพรรษาพระราชินี"},{"07-28","วันเฉลิมพระชนมพรรษา ร.10"},{"08-12","วันแม่แห่งชาติ"},
        {"10-13","วันนวมินทรมหาราช"},{"10-23","วันปิยมหาราช"},{"12-05","วันพ่อแห่งชาติ"},{"12-10","วันรัฐธรรมนูญ"},{"12-31","วันสิ้นปี"}};
    static string Holiday(DateTime day){string name;return holidays.TryGetValue(day.ToString("MM-dd",System.Globalization.CultureInfo.InvariantCulture),out name)?name:null;}
    // Sunday-first grid, as Thai wall calendars are laid out.
    static DateTime GridStart(DateTime month){return month.AddDays(-(int)month.DayOfWeek);}
    static string MonthKey(DateTime day){return day.ToString("yyyy-MM",System.Globalization.CultureInfo.InvariantCulture);}
    async void LoadEvents(DateTime month){
        string key=MonthKey(month);
        if(loadingEvents||events.ContainsKey(key)||String.IsNullOrEmpty(book.Refresh))return;
        loadingEvents=true;string problem=null;
        try{events[key]=await Services.Events(book,month,month.AddMonths(1),250);}
        catch(Exception ex){events[key]=new List<string[]>();problem="อ่าน Google Calendar ไม่ได้ · "+ex.GetBaseException().Message;}
        finally{loadingEvents=false;}
        if(opened&&tab=="ปฏิทิน"){Show(tab);if(problem!=null)Hint(problem);}
    }
    List<string[]> EventsOn(DateTime day){
        List<string[]> month;string stamp=Stamp(day);
        return events.TryGetValue(MonthKey(day),out month)?month.Where(e=>e[0]==stamp).OrderBy(e=>e[1]).ToList():new List<string[]>();
    }
    void Calendar(){
        LoadEvents(calMonth);var today=DateTime.Today;
        Title("Calendar",calDay.ToString("dddd d MMMM yyyy",Thai));
        int month=page.Children.Count;
        var head=new DockPanel{Margin=new Thickness(2,0,0,2)};page.Children.Add(head);
        var arrows=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(arrows,Dock.Right);head.Children.Add(arrows);
        Mini(arrows,"","เดือนก่อน",()=>{calMonth=calMonth.AddMonths(-1);Show(tab);return Done();});
        var back=Action(arrows,"วันนี้",()=>{calDay=today;calMonth=new DateTime(today.Year,today.Month,1);Show(tab);return Done();});back.MinHeight=28;back.Padding=new Thickness(9,2,9,2);back.FontSize=12;
        Mini(arrows,"","เดือนถัดไป",()=>{calMonth=calMonth.AddMonths(1);Show(tab);return Done();});
        head.Children.Add(new TextBlock{Text=calMonth.ToString("MMMM yyyy",Thai),FontSize=14,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White});
        var grid=new UniformGrid{Columns=7};page.Children.Add(grid);
        foreach(var w in weekdays)grid.Children.Add(new TextBlock{Text=w,FontSize=11,Foreground=Paint("#8B8B94"),HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,2,0,2)});
        var marked=new HashSet<string>(book.Entries.Where(x=>x.Kind=="Planner"&&!x.Done).Select(x=>x.Day));
        List<string[]> shown;if(events.TryGetValue(MonthKey(calMonth),out shown))foreach(var e in shown)marked.Add(e[0]);
        var start=GridStart(calMonth);
        for(int i=0;i<42;i++){
            var date=start.AddDays(i);bool inMonth=date.Month==calMonth.Month,isToday=date==today,picked=date==calDay;
            var face=new StackPanel();
            face.Children.Add(new TextBlock{Text=date.Day.ToString(),FontSize=12,HorizontalAlignment=HorizontalAlignment.Center,Foreground=Paint(isToday?"#0A0A0B":Holiday(date)!=null&&inMonth?"#F87171":inMonth?"#F4F4F5":"#6B6B74")});
            face.Children.Add(new TextBlock{Text="•",FontSize=11,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,-5,0,-3),Foreground=Paint(isToday?"#0A0A0B":"#60A5FA"),
                Visibility=marked.Contains(Stamp(date))?Visibility.Visible:Visibility.Hidden});
            var cell=Action(grid,"",()=>{calDay=date;calMonth=new DateTime(date.Year,date.Month,1);Show(tab);return Done();});
            cell.Content=face;cell.Padding=new Thickness(0,1,0,0);cell.MinHeight=24;cell.Margin=new Thickness(1);
            cell.Background=isToday?Paint("#FAFAFA"):picked?Paint("#2563EB"):Brushes.Transparent;
            System.Windows.Automation.AutomationProperties.SetName(cell,date.ToString("d MMMM yyyy",Thai));if(Holiday(date)!=null)cell.ToolTip=Holiday(date);
        }
        Group(month);
        int agenda=page.Children.Count;
        var dayEvents=EventsOn(calDay);string stamp=Stamp(calDay);
        var tasks=book.Entries.Where(x=>x.Kind=="Planner"&&x.Day==stamp).OrderBy(x=>x.Done).ToList();
        var notes=book.Entries.Where(x=>x.Kind=="Journal"&&x.Day==stamp).ToList();
        string now=DateTime.Now.ToString("HH:mm");
        var next=calDay==today?dayEvents.FirstOrDefault(e=>e[1]!=""&&String.CompareOrdinal(e[1],now)>=0):dayEvents.FirstOrDefault(e=>e[1]!="");
        if(next!=null){
            var hero=new DockPanel{Margin=new Thickness(2,2,2,0)};page.Children.Add(hero);
            var time=new TextBlock{Text=next[1],FontSize=20,FontFamily=new FontFamily("Cascadia Mono, Consolas"),Foreground=Brushes.White};DockPanel.SetDock(time,Dock.Right);hero.Children.Add(time);
            var what=new StackPanel();hero.Children.Add(what);
            var left=calDay==today?DateTime.Today.Add(TimeSpan.ParseExact(next[1],"hh\\:mm",System.Globalization.CultureInfo.InvariantCulture))-DateTime.Now:TimeSpan.Zero;
            what.Children.Add(new TextBlock{Text=calDay==today?"ถัดไป · อีก "+(left.TotalHours>=1?(int)left.TotalHours+" ชม. ":"")+left.Minutes+" นาที":"นัดแรก",FontSize=11,Foreground=Paint("#8B8B94")});
            what.Children.Add(new TextBlock{Text=next[2],FontSize=16,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap});
        }
        Timeline(dayEvents,calDay==today);
        if(Holiday(calDay)!=null)Agenda("วันหยุด",Holiday(calDay),"#F87171");
        foreach(var e in dayEvents)Agenda(e[1]==""?"ทั้งวัน":e[1],e[2],"#60A5FA");
        foreach(var t in tasks)Agenda(t.Done?"เสร็จ":"งาน",t.Text,t.Done?"#8B8B94":"#FBBF24");
        foreach(var n in notes)Agenda("บันทึก",n.Text.Length>80?n.Text.Substring(0,80)+"…":n.Text,n.Mood!=null&&Array.IndexOf(moods,n.Mood)>=0?moodColors[Array.IndexOf(moods,n.Mood)]:"#A1A1AA");
        if(dayEvents.Count+tasks.Count+notes.Count==0)Label(loadingEvents?"กำลังโหลดนัดหมาย…":"ไม่มีนัดหรืองานในวันนี้",13,"#8B8B94");
        if(String.IsNullOrEmpty(book.Refresh))Label("เชื่อม Google ที่หน้าแอปเพื่อเห็นนัดจาก Google Calendar",12,"#8B8B94");
        var actions=Row();actions.Margin=new Thickness(0,4,0,0);
        Action(actions,"+ งาน",()=>{pickDay=calDay;Show("Planner");return Done();});
        Action(actions,"+ บันทึก",()=>{pickDay=calDay;Show("Journal");return Done();});
        Action(actions,"วางแผนวันนี้ด้วย AI",()=>{
            var plan=dayEvents.Select(e=>(e[1]==""?"ทั้งวัน":e[1])+"  "+e[2]).Concat(tasks.Where(t=>!t.Done).Select(t=>"งาน  "+t.Text));
            AskWith("ตาราง "+stamp+".txt","วัน "+calDay.ToString("dddd d MMMM yyyy",Thai)+" · ตอนนี้ "+DateTime.Now.ToString("HH:mm")+"\n"+String.Join("\n",plan),"ช่วยวางแผนวันนี้จากตารางนี้ เรียงลำดับและเว้นเวลาพักให้ด้วย");return Done();}).Background=Paint("#2563EB");
        if(!String.IsNullOrEmpty(book.Refresh))Action(actions,"รีเฟรช",()=>{events.Remove(MonthKey(calMonth));Show(tab);return Done();});
        Group(agenda,"#111114",2);
    }
    void Agenda(string when,string what,string color){
        var row=new DockPanel{Margin=new Thickness(2,3,2,1)};page.Children.Add(row);
        var tag=new TextBlock{Text=when,Width=52,FontSize=11.5,FontFamily=new FontFamily("Cascadia Mono, Consolas"),Foreground=Paint(color),TextWrapping=TextWrapping.NoWrap};DockPanel.SetDock(tag,Dock.Left);row.Children.Add(tag);
        row.Children.Add(new TextBlock{Text=what,FontSize=12.5,Foreground=Paint("#E4E4E7"),TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap,ToolTip=what});
    }
    // 07:00-22:00 strip: one column per hour, a block per timed event, a white tick for now.
    void Timeline(List<string[]> dayEvents,bool isToday){
        const int first=7,hours=15;
        var strip=new Grid{Height=22,Margin=new Thickness(2,8,2,0)};var marks=new Grid{Margin=new Thickness(2,1,2,4)};
        for(int h=0;h<hours;h++){strip.ColumnDefinitions.Add(new ColumnDefinition());marks.ColumnDefinitions.Add(new ColumnDefinition());}
        var rail=new Border{Height=2,Background=Paint("#26262B"),VerticalAlignment=VerticalAlignment.Center};Grid.SetColumnSpan(rail,hours);strip.Children.Add(rail);
        foreach(var e in dayEvents.Where(x=>x[1]!="")){
            int column=Math.Max(0,Math.Min(hours-1,Int32.Parse(e[1].Substring(0,2))-first));
            var block=new Border{CornerRadius=new CornerRadius(5),Background=Paint("#2563EB"),Margin=new Thickness(1,3,1,3),ToolTip=e[1]+"  "+e[2]};Grid.SetColumn(block,column);strip.Children.Add(block);
        }
        if(isToday){
            var now=DateTime.Now;int column=now.Hour-first;
            // shortcut: the tick snaps to the start, middle or end of the hour; use a measured Canvas if minute precision matters.
            if(column>=0&&column<hours){var tick=new Border{Width=2,Background=Brushes.White,HorizontalAlignment=now.Minute<20?HorizontalAlignment.Left:now.Minute<40?HorizontalAlignment.Center:HorizontalAlignment.Right};
                Grid.SetColumn(tick,column);strip.Children.Add(tick);}
        }
        for(int h=0;h<hours;h+=3){var label=new TextBlock{Text=(first+h).ToString("00")+":00",FontSize=11,Foreground=Paint("#8B8B94"),FontFamily=new FontFamily("Cascadia Mono, Consolas")};Grid.SetColumn(label,h);Grid.SetColumnSpan(label,3);marks.Children.Add(label);}
        page.Children.Add(strip);page.Children.Add(marks);
    }
}

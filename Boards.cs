using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

// Planner and Journal sized to the panel so the whole page shows without scrolling down.
partial class Nocturne {
    bool focusAdd;
    Border Surface(UIElement child){return new Border{Child=child,Background=Paint("#111114"),BorderBrush=Paint("#1F1F24"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14),Padding=new Thickness(9,7,9,8)};}
    static double BodyHeight(double used){return Math.Max(110,PageHeight()-used);}
    static ScrollViewer Sideways(UIElement content){
        var view=new ScrollViewer{Content=content,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
        view.PreviewMouseWheel+=(s,e)=>{view.ScrollToHorizontalOffset(view.HorizontalOffset-e.Delta);e.Handled=true;}; // the wheel moves the strip sideways
        return view;
    }
    static TextBlock Wrapped(string text){return new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,MaxWidth=360};}
    DatePicker Picker(DateTime day){return new DatePicker{Width=116,Foreground=Brushes.White,BorderThickness=new Thickness(0),Language=System.Windows.Markup.XmlLanguage.GetLanguage("th-TH"),SelectedDate=day,Margin=new Thickness(2),VerticalAlignment=VerticalAlignment.Center};}
    // Delete stays out of the way until the row is hovered or focused.
    static void Quiet(FrameworkElement row,Button remove){
        remove.Opacity=0;row.MouseEnter+=(s,e)=>remove.Opacity=1;row.MouseLeave+=(s,e)=>{if(remove.Tag==null&&!remove.IsKeyboardFocused)remove.Opacity=0;};
        remove.GotKeyboardFocus+=(s,e)=>remove.Opacity=1;remove.LostKeyboardFocus+=(s,e)=>{if(remove.Tag==null&&!row.IsMouseOver)remove.Opacity=0;};
    }
    void PlannerPage(){
        var today=DateTime.Today;var all=book.Entries.Where(x=>x.Kind=="Planner").ToList();
        int done=all.Count(x=>x.Done),late=all.Count(x=>!x.Done&&Day(x.Day)<today);
        Title("Planner",all.Count==0?"พิมพ์งานแล้วกด Enter":"เสร็จ "+done+" จาก "+all.Count+(late>0?" · เลยกำหนด "+late:""));
        var bar=new DockPanel{Margin=new Thickness(2,0,2,6)};page.Children.Add(bar);
        var due=Picker(pickDay??today);pickDay=null;
        var text=new TextBox{VerticalContentAlignment=VerticalAlignment.Center};System.Windows.Automation.AutomationProperties.SetName(text,"งานใหม่");
        Func<Task> add=()=>{
            string t=text.Text.Trim();if(t==""||!due.SelectedDate.HasValue)throw new Exception("พิมพ์งานก่อน แล้วกด Enter");
            var entry=new Entry{Kind="Planner",Text=t,Day=Stamp(due.SelectedDate.Value)};book.Entries.Add(entry);
            try{Services.Save(book);}catch{book.Entries.Remove(entry);throw;}
            focusAdd=true;Show("Planner");Hint("เพิ่ม “"+t+"” แล้ว");return Done();};
        var go=Action(bar,"เพิ่ม",add);go.Background=Paint("#2563EB");DockPanel.SetDock(go,Dock.Right);
        DockPanel.SetDock(due,Dock.Right);bar.Children.Add(due);
        foreach(int shift in new[]{7,1,0}){int days=shift;var chip=Action(bar,days==0?"วันนี้":days==1?"พรุ่งนี้":"+7 วัน",()=>{due.SelectedDate=today.AddDays(days);return Done();});
            chip.MinHeight=26;chip.FontSize=11.5;chip.Padding=new Thickness(8,2,8,2);DockPanel.SetDock(chip,Dock.Right);}
        bar.Children.Add(text);
        text.KeyDown+=async(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;await Guard(add);}};
        if(focusAdd){focusAdd=false;text.Focus();}
        var groups=new[]{
            all.Where(x=>!x.Done&&Day(x.Day)<=today).OrderBy(x=>x.Day).ToList(),
            all.Where(x=>!x.Done&&Day(x.Day)>today).OrderBy(x=>x.Day).ToList(),
            all.Where(x=>x.Done).OrderByDescending(x=>x.Day).ToList()};
        string[] names={"ต้องทำ","ถัดไป","เสร็จแล้ว"},empty={"ไม่มีงานค้าง เยี่ยมมาก","ยังไม่มีงานข้างหน้า","ยังไม่มีงานที่เสร็จ"};
        var board=new Grid{Height=BodyHeight(70)};page.Children.Add(board);
        for(int c=0;c<3;c++){
            board.ColumnDefinitions.Add(new ColumnDefinition());var items=groups[c];
            var column=new DockPanel();var head=new DockPanel{Margin=new Thickness(2,0,0,4)};DockPanel.SetDock(head,Dock.Top);column.Children.Add(head);
            if(c==0&&items.Count>0){var ai=Mini(head,"","ให้ AI จัดลำดับงาน",()=>{
                AskWith("งานค้าง.txt","วันนี้ "+Stamp(today)+"\n"+String.Join("\n",all.Where(x=>!x.Done).OrderBy(x=>x.Day).Select(x=>x.Day+"  "+x.Text)),"ช่วยจัดลำดับงานเหล่านี้ว่าควรทำอะไรก่อน และแบ่งเวลาวันนี้ให้หน่อย");return Done();});DockPanel.SetDock(ai,Dock.Right);}
            head.Children.Add(new TextBlock{Text=names[c]+"  "+items.Count,FontSize=12,FontWeight=FontWeights.SemiBold,Foreground=Paint(c==0&&late>0?"#FCA5A5":"#E4E4E7"),VerticalAlignment=VerticalAlignment.Center});
            var list=new StackPanel();foreach(var item in items)TaskRow(list,item,today);
            if(items.Count==0)list.Children.Add(new TextBlock{Text=empty[c],FontSize=12,Foreground=Paint("#8B8B94"),Margin=new Thickness(2,4,2,0)});
            column.Children.Add(new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            var surface=Surface(column);surface.Margin=new Thickness(c==0?2:3,0,c==2?2:3,0);if(c==0&&late>0)surface.BorderBrush=Paint("#3B1A1D");
            Grid.SetColumn(surface,c);board.Children.Add(surface);
        }
    }
    void TaskRow(Panel parent,Entry item,DateTime today){
        var row=new DockPanel{Margin=new Thickness(0,1,0,1),Background=Brushes.Transparent};parent.Children.Add(row);
        var check=Styled(Action(row,"",()=>{item.Done=!item.Done;try{Services.Save(book);}catch{item.Done=!item.Done;throw;}Show("Planner");return Done();}),"Icon");
        check.Content=Glyph(item.Done?"":"",15);check.Foreground=Paint(item.Done?"#4ADE80":"#A1A1AA");check.MinHeight=26;check.MinWidth=26;check.Padding=new Thickness(3);check.Margin=new Thickness(-4,0,2,0);
        check.ToolTip=item.Done?"เปิดงานอีกครั้ง":"ทำเสร็จแล้ว";System.Windows.Automation.AutomationProperties.SetName(check,(string)check.ToolTip);DockPanel.SetDock(check,Dock.Left);
        Quiet(row,Remove(row,item,"Planner"));
        if(!item.Done){string color;string due=Due(item.Day,today,out color).Replace("เลยกำหนด","เลย");var chip=Chip(row,due,color);chip.Margin=new Thickness(4,2,2,2);DockPanel.SetDock(chip,Dock.Right);}
        var words=new TextBlock{Text=item.Text,ToolTip=Wrapped(item.Text),FontSize=12.5,Foreground=Paint(item.Done?"#8B8B94":"#F4F4F5"),TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap,VerticalAlignment=VerticalAlignment.Center};
        if(item.Done)words.TextDecorations=TextDecorations.Strikethrough;row.Children.Add(words);
    }
    void JournalPage(){
        var today=DateTime.Today;var entries=book.Entries.Where(x=>x.Kind=="Journal").OrderByDescending(x=>x.Day).ToList();
        Title("Journal",entries.Count==0?"เขียนบันทึกแรกของคุณ":"เขียนติดกัน "+Streak(entries.Select(x=>x.Day),today)+" วัน · "+entries.Count+" บันทึก");
        double height=BodyHeight(30);var body=new Grid{Height=height};page.Children.Add(body);
        body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(280)});body.ColumnDefinitions.Add(new ColumnDefinition());
        var compose=new DockPanel();
        var feelings=new WrapPanel{Margin=new Thickness(0,0,0,4)};DockPanel.SetDock(feelings,Dock.Top);compose.Children.Add(feelings);var choices=new List<Button>();
        for(int i=0;i<moods.Length;i++){
            string m=moods[i];var face=new StackPanel{Orientation=Orientation.Horizontal};
            face.Children.Add(new TextBlock{Text=mood==m?"✓":"●",Foreground=Paint(moodColors[i]),Margin=new Thickness(0,0,4,0)});face.Children.Add(new TextBlock{Text=m});
            var b=Action(feelings,"",()=>{mood=mood==m?null:m;
                for(int k=0;k<choices.Count;k++){bool on=moods[k]==mood;choices[k].Background=Paint(on?"#33333B":"#1C1C21");((TextBlock)((StackPanel)choices[k].Content).Children[0]).Text=on?"✓":"●";}return Done();});
            b.Content=face;b.MinHeight=24;b.FontSize=11.5;b.Padding=new Thickness(7,2,8,2);b.Margin=new Thickness(0,0,4,4);if(mood==m)b.Background=Paint("#33333B");choices.Add(b);
        }
        var actions=new DockPanel{Margin=new Thickness(0,5,0,0)};DockPanel.SetDock(actions,Dock.Bottom);compose.Children.Add(actions);
        var note=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalContentAlignment=VerticalAlignment.Top,MinHeight=0};
        System.Windows.Automation.AutomationProperties.SetName(note,"บันทึกวันนี้ · Ctrl+Enter เพื่อบันทึก");note.ToolTip="Ctrl+Enter เพื่อบันทึก";compose.Children.Add(note);
        var day=Picker(pickDay??today);pickDay=null;
        Func<Task> save=()=>{
            if(String.IsNullOrWhiteSpace(note.Text)||!day.SelectedDate.HasValue)throw new Exception("เขียนบันทึกก่อน แล้วกดบันทึก");
            var entry=new Entry{Kind="Journal",Text=note.Text.Trim(),Day=Stamp(day.SelectedDate.Value),Mood=mood};book.Entries.Add(entry);
            try{Services.Save(book);}catch{book.Entries.Remove(entry);throw;}
            mood=null;Show("Journal");Hint("บันทึกแล้ว");return Done();};
        note.KeyDown+=async(s,e)=>{if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;await Guard(save);}};
        var keep=Action(actions,"บันทึก",save);keep.Background=Paint("#2563EB");DockPanel.SetDock(keep,Dock.Right);
        if(entries.Count>0)DockPanel.SetDock(Mini(actions,"","สรุปสัปดาห์ด้วย AI",()=>{
            var week=entries.Where(x=>Day(x.Day)>=today.AddDays(-6)).OrderBy(x=>x.Day).Select(x=>x.Day+(x.Mood!=null?" ("+x.Mood+")":"")+"\n"+x.Text).ToList();
            if(week.Count==0)throw new Exception("ยังไม่มีบันทึกใน 7 วันที่ผ่านมา");
            AskWith("บันทึก 7 วัน.txt",String.Join("\n\n",week),"ช่วยสรุปบันทึก 7 วันที่ผ่านมา อารมณ์โดยรวม สิ่งที่ทำได้ดี และสิ่งที่ควรดูแลตัวเอง");return Done();}),Dock.Right);
        day.HorizontalAlignment=HorizontalAlignment.Left;actions.Children.Add(day);
        var left=Surface(compose);left.Margin=new Thickness(2,0,3,0);body.Children.Add(left);
        var strip=new StackPanel{Orientation=Orientation.Horizontal};
        foreach(var item in entries)strip.Children.Add(DiaryCard(item,height-14,today));
        if(entries.Count==0)strip.Children.Add(new TextBlock{Text="บันทึกจะเรียงเป็นแถวตรงนี้ ล่าสุดอยู่ซ้าย",FontSize=12,Foreground=Paint("#8B8B94"),Margin=new Thickness(6)});
        var right=Surface(Sideways(strip));right.Padding=new Thickness(6);right.Margin=new Thickness(3,0,2,0);Grid.SetColumn(right,1);body.Children.Add(right);
    }
    Border DiaryCard(Entry item,double height,DateTime today){
        var date=Day(item.Day);var content=new DockPanel();var card=new Border{Child=content};
        var head=new DockPanel();DockPanel.SetDock(head,Dock.Top);content.Children.Add(head);
        Quiet(card,Remove(head,item,"Journal"));
        head.Children.Add(new TextBlock{Text=date.Day.ToString("00"),FontSize=24,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,Margin=new Thickness(0,0,8,0)});
        var meta=new StackPanel{VerticalAlignment=VerticalAlignment.Center};head.Children.Add(meta);
        meta.Children.Add(new TextBlock{Text=date==today?"วันนี้":date.ToString("dddd",Thai),FontSize=12,Foreground=Paint("#E4E4E7")});
        meta.Children.Add(new TextBlock{Text=date.ToString("MMM yyyy",Thai),FontSize=11,Foreground=Paint("#A1A1AA")});
        int feel=Array.IndexOf(moods,item.Mood);if(feel>=0){var chip=Chip(content,item.Mood,moodColors[feel]);chip.Margin=new Thickness(0,4,0,0);DockPanel.SetDock(chip,Dock.Top);}
        content.Children.Add(new TextBlock{Text=item.Text,ToolTip=Wrapped(item.Text),FontSize=12.5,Foreground=Paint("#E4E4E7"),TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,5,0,0)});
        card.Width=176;card.Height=height;card.Background=Paint(date==today?"#17171C":"#0C0C0E");card.BorderBrush=Paint("#1F1F24");card.BorderThickness=new Thickness(1);
        card.CornerRadius=new CornerRadius(12);card.Padding=new Thickness(10,7,4,8);card.Margin=new Thickness(0,0,6,0);
        return card;
    }
}

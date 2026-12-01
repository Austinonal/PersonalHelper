using System;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

partial class Nocturne {
    Border quick; TextBlock quickText,quickWho; TextBox quickInput; DateTime quickUntil; DispatcherTimer typing;
    bool QuickOn(){return quick!=null&&quick.Visibility==Visibility.Visible;}
    void SetupQuick(){
        quick=Find<Border>("Quick");quickText=Find<TextBlock>("QuickText");quickWho=Find<TextBlock>("QuickWho");quickInput=Find<TextBox>("QuickInput");
        Find<Button>("QuickClose").Click+=(s,e)=>HideQuick();
        Find<Button>("QuickSend").Click+=async(s,e)=>await Guard(QuickSend);
        Find<Button>("QuickMic").Click+=async(s,e)=>await Guard(Voice);
        quickInput.KeyDown+=async(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;await Guard(QuickSend);}};
        System.Windows.Automation.AutomationProperties.SetName(quickInput,"พิมพ์ตอบผู้ช่วย");
    }
    Task QuickSend(){
        if(thinking||String.IsNullOrWhiteSpace(quickInput.Text))return Done();
        draft=quickInput.Text;quickInput.Text="";return Send();
    }
    // A small talk card under the pill: the reply types itself out while it is spoken, and you can type or speak back without opening the full panel.
    void ShowQuick(string who,string text,bool reveal){
        if(opened)return;
        if(typing!=null)typing.Stop();
        quickWho.Text=who;quickUntil=DateTime.UtcNow.AddSeconds(30);
        if(quick.Visibility!=Visibility.Visible){
            quick.Visibility=Visibility.Visible;Place();
            if(Motion()){var grow=new System.Windows.Media.ScaleTransform(.96,.96);quick.RenderTransformOrigin=new Point(.5,0);quick.RenderTransform=grow; // grows out of the pill above it
                quick.BeginAnimation(UIElement.OpacityProperty,Ease(0,1,180));grow.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty,Ease(.96,1,200));grow.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty,Ease(.96,1,200));}
        }
        var scroll=Find<ScrollViewer>("QuickScroll");
        if(!reveal||!Motion()){quickText.Text=text;scroll.ScrollToTop();return;}
        int shown=0;quickText.Text="";
        typing=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(30)};
        typing.Tick+=(s,e)=>{shown=Math.Min(text.Length,shown+3);quickText.Text=text.Substring(0,shown);scroll.ScrollToEnd();if(shown>=text.Length)typing.Stop();};
        typing.Start();
    }
    void HideQuick(){if(typing!=null)typing.Stop();if(quick.Visibility!=Visibility.Visible)return;quick.Visibility=Visibility.Collapsed;Place();}
    void OpenTalk(){
        if(opened)Expand(false);
        ShowQuick("NOCTURNE",turns.Count>0?turns.Last().Value:"พิมพ์หรือกดไมค์เพื่อคุย · พูดว่า “เปิด Spotify” หรือ “เพลงถัดไป” ได้",false);
        win.Activate();quickInput.Focus();
    }
    [DllImport("user32.dll")] static extern bool LockWorkStation();
    static void Press(byte key){keybd_event(key,0,0,UIntPtr.Zero);keybd_event(key,0,2,UIntPtr.Zero);}
    static readonly Dictionary<string,string> sites=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
        {"youtube","https://www.youtube.com/"},{"ยูทูบ","https://www.youtube.com/"},{"github","https://github.com/"},{"gmail","https://mail.google.com/"},
        {"google","https://www.google.com/"},{"facebook","https://www.facebook.com/"},{"เฟซบุ๊ก","https://www.facebook.com/"},{"instagram","https://www.instagram.com/"},
        {"ไอจี","https://www.instagram.com/"},{"tiktok","https://www.tiktok.com/"},{"chatgpt","https://chatgpt.com/"},{"perplexity","https://www.perplexity.ai/"},
        {"netflix","https://www.netflix.com/"},{"calendar","https://calendar.google.com/"},{"stack overflow","https://stackoverflow.com/"}};
    // Things you can say or type that run on this PC directly; anything else goes to the model. Only your own words trigger these, never model output.
    string Command(string said){
        string t=said.Trim().TrimEnd('.','!','?','？'),c=t.ToLowerInvariant();
        if(c=="เล่นเพลง"||c=="หยุดเพลง"||c=="พักเพลง"||c=="play"||c=="pause"){Press(0xB3);return "สลับเล่น/พักเพลงแล้ว";}
        if(c=="เพลงถัดไป"||c=="next song"){Press(0xB0);return "ข้ามไปเพลงถัดไปแล้ว";}
        if(c=="เพลงก่อนหน้า"||c=="previous song"){Press(0xB1);return "กลับไปเพลงก่อนหน้าแล้ว";}
        if(c=="ปิดเสียง"||c=="เปิดเสียง"||c=="mute"){Press(0xAD);return "สลับปิด/เปิดเสียงแล้ว";}
        if(c=="เพิ่มเสียง"||c=="volume up"){for(int i=0;i<5;i++)Press(0xAF);return "เพิ่มเสียงแล้ว";}
        if(c=="ลดเสียง"||c=="volume down"){for(int i=0;i<5;i++)Press(0xAE);return "ลดเสียงแล้ว";}
        if(c=="ล็อกจอ"||c=="ล็อคจอ"||c=="lock"){LockWorkStation();return "ล็อกจอแล้ว";}
        if(c=="แคปจอ"||c=="ตัดภาพหน้าจอ"||c=="screenshot"){Services.Open("ms-screenclip:");return "เปิดเครื่องมือตัดภาพหน้าจอแล้ว";}
        if(c=="เริ่มโฟกัส"){if(book.FocusEnd==0)ToggleFocus(false);return "เริ่มโฟกัส "+FocusLength()/60+" นาที";}
        foreach(var word in new[]{"ค้นหา","search "})if(c.StartsWith(word,StringComparison.Ordinal)){
            string term=t.Substring(word.Length).Trim();if(term=="")return null;
            Services.Open("https://www.google.com/search?q="+Uri.EscapeDataString(term));return "ค้นหา “"+term+"” ใน Google แล้ว";
        }
        foreach(var word in new[]{"เปิด","open ","launch "})if(c.StartsWith(word,StringComparison.Ordinal)){
            string name=t.Substring(word.Length).Trim();if(name=="")return null;
            string url;if(sites.TryGetValue(name,out url)){Services.Open(url);return "เปิด "+name+" แล้ว";}
            var app=FindApp(name);if(app!=null){LaunchApp(app);return "เปิด "+app+" แล้ว";}
            return null;
        }
        return null;
    }
    static Dictionary<string,string> apps;
    // Every app in the Start menu, Store apps included: display name -> AppsFolder id.
    // shortcut: read once on the UI thread (Shell COM needs STA) and cached until restart; refresh on a timer if new installs must show up live.
    static Dictionary<string,string> AppIndex(){
        if(apps!=null)return apps;
        var found=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        try{
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            foreach(dynamic item in shell.NameSpace("shell:AppsFolder").Items()){string name=item.Name,id=item.Path;if(!String.IsNullOrEmpty(name)&&!found.ContainsKey(name))found[name]=id;}
        }catch(Exception){} // no Shell COM: launching by name just finds nothing
        return apps=found;
    }
    static string FindApp(string name){
        var all=AppIndex().Keys.ToList();
        return all.FirstOrDefault(x=>String.Equals(x,name,StringComparison.OrdinalIgnoreCase))
            ??all.Where(x=>x.StartsWith(name,StringComparison.OrdinalIgnoreCase)).OrderBy(x=>x.Length).FirstOrDefault()
            ??all.Where(x=>x.IndexOf(name,StringComparison.OrdinalIgnoreCase)>=0).OrderBy(x=>x.Length).FirstOrDefault();
    }
    static void LaunchApp(string name){System.Diagnostics.Process.Start("explorer.exe","shell:AppsFolder\\"+AppIndex()[name]);}
}

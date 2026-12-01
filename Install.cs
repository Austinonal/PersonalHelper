using System;
using System.IO;
using System.Reflection;
using System.Windows;

partial class Nocturne {
    static string InstallDir(){return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Nocturne");}
    static string InstalledExe(){return Path.Combine(InstallDir(),"Nocturne.exe");}
    static bool IsInstalled(){return String.Equals(Path.GetFullPath(Assembly.GetExecutingAssembly().Location),Path.GetFullPath(InstalledExe()),StringComparison.OrdinalIgnoreCase);}
    // Copies this exe to %LOCALAPPDATA%\Programs\Nocturne (no admin) and adds Desktop and Start menu shortcuts that carry the app icon.
    // Returns true when a new copy was placed, so the caller restarts from there.
    static bool Install(){
        string exe=InstalledExe();bool copied=false;
        if(!IsInstalled()){Directory.CreateDirectory(InstallDir());File.Copy(Assembly.GetExecutingAssembly().Location,exe,true);copied=true;}
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        foreach(var folder in new[]{Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.Programs)}){
            dynamic link=shell.CreateShortcut(Path.Combine(folder,"Nocturne.lnk"));
            link.TargetPath=exe;link.WorkingDirectory=InstallDir();link.IconLocation=exe+",0";link.Description="Nocturne · ผู้ช่วยส่วนตัว";link.Save();
        }
        if(StartsWithWindows())StartWithWindows(true);
        return copied;
    }
    void RunInstall(){
        try{
            if(Install()){System.Diagnostics.Process.Start(InstalledExe(),"--installed");win.Close();}
            else Hint("สร้างไอคอนบนเดสก์ท็อปและเมนู Start แล้ว");
        }catch(Exception ex){MessageBox.Show(win,"ติดตั้งไม่สำเร็จ: "+ex.GetBaseException().Message,"Nocturne");}
    }
    void OfferInstall(){
        if(IsInstalled()||book.InstallAsked)return;
        book.InstallAsked=true;try{Services.Save(book);}catch(IOException){}
        if(MessageBox.Show(win,"ติดตั้ง Nocturne ลงเครื่อง และสร้างไอคอนบนเดสก์ท็อปกับเมนู Start ไหม?\n\nไม่ต้องใช้สิทธิ์แอดมิน · สมุดและการตั้งค่าเดิมยังอยู่ครบ","Nocturne",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes)RunInstall();
    }
}

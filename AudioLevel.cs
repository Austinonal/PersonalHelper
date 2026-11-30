using System;
using System.Runtime.InteropServices;

// Only the Core Audio methods through GetMute are needed. Order is the native vtable order.
static class AudioLevel {
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator {}
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices { void EnumAudioEndpoints(); void GetDefaultAudioEndpoint(int flow,int role,out IDevice device); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { void Activate(ref Guid id,int context,IntPtr param,[MarshalAs(UnmanagedType.IUnknown)]out object obj); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume {
        void Register(); void Unregister(); void GetChannelCount(); void SetMasterDb(); void SetMasterScalar(); void GetMasterDb();
        void GetMasterVolumeLevelScalar(out float value);void SetChannelDb();void SetChannelScalar();void GetChannelDb();void GetChannelScalar();
        void SetMute();void GetMute([MarshalAs(UnmanagedType.Bool)]out bool muted);
    }
    public static int? Read(){
        IDevices devices=null; IDevice device=null;object volume=null;
        try{
            devices=(IDevices)new Enumerator(); devices.GetDefaultAudioEndpoint(0,1,out device);
            var id=typeof(IVolume).GUID;device.Activate(ref id,23,IntPtr.Zero,out volume);
            var control=(IVolume)volume; bool muted;float level;control.GetMute(out muted);control.GetMasterVolumeLevelScalar(out level);
            return muted?0:(int)Math.Round(level*100);
        }catch(COMException){return null;}
        finally{if(volume!=null)Marshal.ReleaseComObject(volume);if(device!=null)Marshal.ReleaseComObject(device);if(devices!=null)Marshal.ReleaseComObject(devices);}
    }
}

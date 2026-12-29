using DockWM.Core;
using System.Drawing;
using System.Runtime.InteropServices;

namespace DockWM.App;

internal static partial class Native
{
    internal static readonly Guid LidSwitch=new("BA3E0F4D-B817-4094-A2D1-D56379E6A0F3");
    [DllImport(User)] internal static extern nint RegisterPowerSettingNotification(nint window,in Guid setting,uint flags);
    [DllImport(User)] internal static extern bool UnregisterPowerSettingNotification(nint registration);

    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct MonitorDetails
    {
        public MonitorInfo Info;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Name;
    }

    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Device
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Description;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Path;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Key;
    }

    [DllImport(User)] internal static extern uint GetDpiForWindow(nint window);
    delegate bool MonitorCallback(nint monitor,nint dc,nint rect,nint data);
    delegate bool WindowCallback(nint window,nint data);
    [DllImport(User)] static extern bool EnumDisplayMonitors(nint dc,nint clip,MonitorCallback callback,nint data);
    [DllImport(User,EntryPoint="GetMonitorInfoW")] static extern bool GetMonitorInfo(nint monitor,ref MonitorDetails info);
    [DllImport(User,CharSet=CharSet.Unicode)] static extern bool EnumDisplayDevices(string name,uint index,ref Device device,uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(nint monitor,int type,out uint x,out uint y);
    [DllImport(User)] static extern bool EnumWindows(WindowCallback callback,nint data);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]
    static extern int GetCloaked(nint window,int attribute,out int cloaked,int size);

    internal static Display[] Displays()
    {
        var screens=new List<Display>();
        bool ok=EnumDisplayMonitors(0,0,(monitor,_,_,_)=>{
            var details=new MonitorDetails{Info=new MonitorInfo{Size=Marshal.SizeOf<MonitorDetails>()}};
            if(!GetMonitorInfo(monitor,ref details))return false;
            var work=details.Info.Work.Bounds;
            if(work.Width<=0 || work.Height<=0)return false;
            if(screens.Any(s=>s.Work==work))return true;
            var device=new Device{Size=Marshal.SizeOf<Device>()};
            string id=details.Name;
            // EDD_GET_DEVICE_INTERFACE_NAME survives changes in desktop coordinates.
            for(uint i=0;EnumDisplayDevices(details.Name,i,ref device,1);i++)
                if((device.Flags&1)!=0 && !string.IsNullOrEmpty(device.Path)){id=device.Path;break;}
            if(GetDpiForMonitor(monitor,0,out uint dpi,out _)!=0)dpi=96;
            screens.Add(new(id,details.Name.Replace(@"\\.\DISPLAY","Display "),work,dpi));
            return true;
        },0);
        return ok && screens.DistinctBy(s=>s.Id).Count()==screens.Count ?
            screens.OrderBy(s=>s.Name).ToArray() : [];
    }

    internal static bool IsCandidate(nint h,HashSet<nint>? samples,bool includeMaximized=false)
    {
        GetWindowThreadProcessId(h,out var pid);
        if(samples!=null ? !samples.Contains(h) : pid==Environment.ProcessId)return false;
        return IsWindowVisible(h) && (includeMaximized || !IsZoomed(h)) && !IsIconic(h) && GetWindow(h,4)==0 &&
            (Style(h,-20)&0x08000088)==0 && (Style(h,-16)&0x40000)!=0 &&
            GetCloaked(h,14,out var hidden,4)==0 && hidden==0;
    }

    internal static List<(nint Handle,Rectangle Frame)> Candidates(HashSet<nint>? samples)
    {
        var windows=new List<(nint,Rectangle)>();
        EnumWindows((h,_)=>{
            if(IsCandidate(h,samples,includeMaximized:true))windows.Add((h,Frame(h)));
            return true;
        },0);
        return windows;
    }
}

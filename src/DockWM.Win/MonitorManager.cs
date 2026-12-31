using DockWM.Core;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using static DockWM.Win.Native;

namespace DockWM.Win;

internal partial class Program
{
    readonly DispatcherTimer displayDelay=new(){Interval=TimeSpan.FromMilliseconds(600)};
    readonly DispatcherTimer openingDelay=new(){Interval=TimeSpan.FromMilliseconds(400)};
    const string Settings=@"HKEY_CURRENT_USER\Software\DockWM";
    bool detectAtStartup=true;
    int checksRemaining;
    bool lidClosed;

    void ConfigureScreens()
    {
        desktop.Displays(Displays(),null);
        HwndSource.FromHwnd(surface)!.AddHook(DisplayMessage);
        var registration=RegisterPowerSettingNotification(surface,LidSwitch,0);
        if(registration!=0)app.Exit+=(_,_)=>UnregisterPowerSettingNotification(registration);
        displayDelay.Tick+=(_,_)=>CheckDisplays();
        openingDelay.Tick+=(_,_)=>CheckOpeningWindows();
        if(docks.Screens.Length==0)ScheduleChecks();
        if(demo!=null){detectAtStartup=false;return;}
        // Honor an earlier opt-out even though the tray no longer exposes this setting.
        try { detectAtStartup=Registry.GetValue(Settings,"DetectAtStartup",1) is not 0; }
        catch(Exception ex) when(ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        { Console.Error.WriteLine(ex.Message); }
        if(detectAtStartup)Detect(docks.Screens);
    }

    internal void CheckOpeningWindows()
    {
        if(desktop.Settling || moving!=0 || bars.Values.Any(b=>b.MovingPane) || displayDelay.IsEnabled)return;
        if(desktop.CheckOpenings(Environment.TickCount64,h=>IsCandidate(h,demo),
            GetForegroundWindow(),presenter?.PanelId))RefreshBars();
        if(!desktop.CheckingOpenings)openingDelay.Stop();
    }

    void ScheduleChecks()
    {
        if(detectAtStartup)desktop.BeforeDisplayChange(Scan,moving);
        displayDelay.Stop();
        checksRemaining=3;
        displayDelay.Interval=TimeSpan.FromMilliseconds(600);
        displayDelay.Start();
    }

    void CheckDisplays()
    {
        displayDelay.Stop();
        var screens=Displays();
        if(screens.Length==0 || moving!=0 || bars.Values.Any(b=>b.MovingPane)){displayDelay.Start();return;}
        bool retry=--checksRemaining>0;
        ReconcileDisplays(screens,retry);
        if(retry)
        {
            displayDelay.Interval=TimeSpan.FromMilliseconds(checksRemaining==2 ? 1200 : 2400);
            displayDelay.Start();
        }
    }

    internal void ReconcileDisplays(Display[] screens,bool retry)
    {
        StopIfDisplayMissing(screens);
        bool changed=desktop.Displays(screens,detectAtStartup ? Scan : null,retry,repair:true);
        if(!retry)changed|=desktop.AfterDisplayChange(Scan,GetForegroundWindow(),presenter?.PanelId);
        if(changed)RefreshBars();
    }

    internal void StopIfDisplayMissing(Display[] screens)
    {
        if(presenter is not {Idle:false} output)return;
        if(!screens.Any(s=>docks[s]?.Leaves.Any(p=>p.Id==output.PanelId)==true))
            output.Stop();
    }

    nint DisplayMessage(nint hwnd,int message,nint param,nint data,ref bool handled)
    {
        if(message==0x007e && presenter is {Idle:false})StopIfDisplayMissing(Displays());
        // PBT_POWERSETTINGCHANGE: GUID, DWORD length, DWORD lid state.
        if(message==0x0218 && param==0x8013 && data!=0 &&
           Marshal.PtrToStructure<Guid>(data)==LidSwitch && Marshal.ReadInt32(data,16)==4)
        {
            bool closed=Marshal.ReadInt32(data,20)==0;
            if(lidClosed && !closed)ScheduleChecks();
            lidClosed=closed;
        }
        if(message is 0x007e or 0x02e0 || (message==0x001a && param==0x2f) ||
           (message==0x0218 && param is 7 or 18))ScheduleChecks();
        return 0;
    }

    IEnumerable<(nint Handle,System.Drawing.Rectangle Frame)> Scan() =>
        Candidates(demo);

    internal void Detect(IEnumerable<Display> screens)
    {
        desktop.Detect(screens,Scan());
        RefreshBars();
    }
}

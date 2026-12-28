using DockWM.Core;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
using static DockWM.App.Native;

namespace DockWM.App;

internal sealed partial class Program
{
    readonly DispatcherTimer displayDelay=new(){Interval=TimeSpan.FromMilliseconds(600)};
    const string Settings=@"HKEY_CURRENT_USER\Software\DockWM";
    bool detectAtStartup=true;
    int checksRemaining;
    bool lidClosed;

    void ConfigureScreens(Forms.ContextMenuStrip menu,bool test)
    {
        docks.Reconcile(Displays(),Restore);
        if(test)return;
        HwndSource.FromHwnd(surface)!.AddHook(DisplayMessage);
        var registration=RegisterPowerSettingNotification(surface,LidSwitch,0);
        if(registration!=0)app.Exit+=(_,_)=>UnregisterPowerSettingNotification(registration);
        displayDelay.Tick+=(_,_)=>CheckDisplays();
        if(docks.Screens.Length==0)ScheduleChecks();
        if(demo!=null){detectAtStartup=false;return;}
        try { detectAtStartup=Registry.GetValue(Settings,"DetectAtStartup",1) is not 0; }
        catch(Exception ex) when(ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        { Console.Error.WriteLine(ex.Message); }
        var toggle=new Forms.ToolStripMenuItem("Detect existing layout at startup"){
            CheckOnClick=true,Checked=detectAtStartup
        };
        toggle.Click+=(_,_)=>{
            try
            {
                Registry.SetValue(Settings,"DetectAtStartup",toggle.Checked ? 1 : 0);
                detectAtStartup=toggle.Checked;
            }
            catch(Exception ex) when(ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
            {
                toggle.Checked=detectAtStartup;
                System.Windows.MessageBox.Show(ex.Message,"DockWM");
            }
        };
        menu.Items.Add(toggle);
        menu.Items.Add("Detect existing layout now",null,(_,_)=>Detect(docks.Screens));
        menu.Items.Add(new Forms.ToolStripSeparator());
        if(detectAtStartup)Detect(docks.Screens);
    }

    void ScheduleChecks()
    {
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

    void ReconcileDisplays(Display[] screens,bool retry)
    {
        // Windows sometimes restores app frames after the final display event.
        // Always compare against the live tree, including any intervening drags.
        static bool NeedsRepair(PanelNode tree)=>tree.Leaves.Any(p=>p.Tabs.Any(h=>
            !IsIconic(h) && !IsZoomed(h) && IsWindowVisible(h) && Frame(h)!=p.Content));

        PauseMissingDisplay(screens);
        var added=screens.Where(s=>!docks.Screens.Any(old=>old.Id==s.Id) && docks[s]==null).ToArray();
        var changed=!docks.Screens.SequenceEqual(screens);
        docks.Reconcile(screens,tree=>{
            changed=true;
            return Restore(tree);
        },NeedsRepair,retry);
        if(detectAtStartup && added.Length>0)Detect(added);
        else if(changed)RefreshBars();
    }

    void PauseMissingDisplay(Display[] screens)
    {
        if(presenter is not {Paused:false} output)return;
        if(!screens.Any(s=>docks[s]?.Leaves.Any(p=>p.Id==output.PanelId)==true))
            output.TogglePause();
    }

    nint DisplayMessage(nint hwnd,int message,nint param,nint data,ref bool handled)
    {
        if(message==0x007e && presenter is {Paused:false})PauseMissingDisplay(Displays());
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

    void Detect(IEnumerable<Display> screens)
    {
        var windows=Candidates(demo).Where(w=>!docks.Contains(w.Handle)).ToArray();
        foreach(var screen in screens)
            if(docks[screen]==null && LayoutDetection.Detect(screen.Work,windows,12*(int)screen.Dpi/96) is {} tree)
                docks.Set(screen,tree);
        RefreshBars();
    }

    static PanelNode? Restore(PanelNode tree)
    {
        PanelNode? valid=tree;
        foreach(var h in tree.Leaves.SelectMany(p=>p.Tabs))
            if(!IsWindow(h) || !IsWindowVisible(h) || IsZoomed(h))valid=valid?.Remove(h);
        if(valid==null || !valid.Leaves.Any(p=>p.Active!=0))return null;
        var before=valid.Leaves.SelectMany(p=>p.Tabs).Where(h=>!IsIconic(h)).ToDictionary(h=>h,Frame);
        var placed=FitAndPlace(valid,null);
        if(placed==null)
            foreach(var (h,rect) in before)Place(h,rect);
        return placed;
    }
}

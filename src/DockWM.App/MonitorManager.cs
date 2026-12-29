using DockWM.Core;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using static DockWM.App.Native;

namespace DockWM.App;

internal sealed partial class Program
{
    readonly DispatcherTimer displayDelay=new(){Interval=TimeSpan.FromMilliseconds(600)};
    readonly DispatcherTimer openingDelay=new(){Interval=TimeSpan.FromMilliseconds(400)};
    readonly Dictionary<nint,long> opening=[];
    readonly HashSet<string> awaitingLayout=[];
    Dictionary<nint,System.Drawing.Rectangle>? beforeDisplayChange;
    readonly HashSet<nint> movedByUser=[];
    const string Settings=@"HKEY_CURRENT_USER\Software\DockWM";
    bool detectAtStartup=true;
    int checksRemaining;
    bool lidClosed;

    void ConfigureScreens(bool test)
    {
        docks.Reconcile(Displays(),Restore);
        if(test)return;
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

    void CheckOpeningWindows()
    {
        if(moving!=0 || bars.Values.Any(b=>b.MovingPane) || displayDelay.IsEnabled)return;
        var now=Environment.TickCount64;
        bool changed=false;
        foreach(var (h,shown) in opening.ToArray())
        {
            if(now-shown<350)continue;
            // Some apps restore their saved bounds after their first paint.
            if(now-shown>=2000)opening.Remove(h);
            changed|=TryAttach(h);
        }
        if(changed)RefreshBars();
        if(opening.Count==0)openingDelay.Stop();
    }

    bool TryAttach(nint h)
    {
        if(docks.Contains(h) || movedByUser.Contains(h) || !IsCandidate(h,demo))return false;
        var frame=Frame(h);
        var middle=new System.Drawing.Point(frame.Left+frame.Width/2,frame.Top+frame.Height/2);
        if(docks.At(middle) is not {} screen || docks[screen] is not {} tree)return false;
        var next=LayoutDetection.Attach(tree,h,frame,h==GetForegroundWindow(),presenter?.PanelId);
        if(next==null)return false;
        opening.Remove(h);
        // Only the incoming window may move, even if it enforces a minimum size.
        var target=next.Find(h)!.Content;
        if(frame!=target && FitAndPlace(new Pane(target,[h],h),null)==null)
        {
            Place(h,frame);
            return false;
        }
        docks.Set(screen,next);
        return true;
    }

    void ScheduleChecks()
    {
        if(detectAtStartup && beforeDisplayChange==null)
        {
            beforeDisplayChange=Candidates(demo).ToDictionary(w=>w.Handle,w=>w.Frame);
            if(moving!=0)movedByUser.Add(moving);
        }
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
        if(detectAtStartup)
            foreach(var screen in screens)
                if(docks[screen]==null && !docks.Screens.Any(old=>old.Id==screen.Id))
                    awaitingLayout.Add(screen.Id);
        var changed=!docks.Screens.SequenceEqual(screens);
        docks.Reconcile(screens,tree=>{
            changed=true;
            return Restore(tree);
        },NeedsRepair,retry);
        var pending=screens.Where(s=>awaitingLayout.Contains(s.Id) && docks[s]==null).ToArray();
        if(pending.Length>0)Detect(pending);
        else if(changed)RefreshBars();
        if(retry)awaitingLayout.IntersectWith(pending.Where(s=>docks[s]==null).Select(s=>s.Id));
        else
        {
            awaitingLayout.Clear();
            if(beforeDisplayChange!=null)
            {
                // Recheck floating windows only after the last display repair.
                bool attached=false;
                foreach(var (h,frame) in Candidates(demo))
                    if(!beforeDisplayChange.TryGetValue(h,out var old) || frame!=old)
                        attached|=TryAttach(h);
                beforeDisplayChange=null;
                movedByUser.Clear();
                if(attached)RefreshBars();
            }
        }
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
        var windows=Candidates(demo).Where(w=>!docks.Contains(w.Handle) && !movedByUser.Contains(w.Handle)).ToArray();
        foreach(var screen in screens)
        {
            if(docks[screen]!=null)continue;
            var candidates=windows.Where(w=>!IsZoomed(w.Handle) || WindowFit.Close(w.Frame,screen.Work));
            if(LayoutDetection.Detect(screen.Work,candidates,12*(int)screen.Dpi/96) is {} tree)
                docks.Set(screen,Restore(tree));
        }
        RefreshBars();
    }

    static PanelNode? Restore(PanelNode tree)
    {
        PanelNode? valid=tree;
        foreach(var h in tree.Leaves.SelectMany(p=>p.Tabs))
            if(!IsWindow(h) || !IsWindowVisible(h) ||
               (IsZoomed(h) && (tree is not Pane || !WindowFit.Close(Frame(h),tree.Area))))
                valid=valid?.Remove(h);
        if(valid==null || !valid.Leaves.Any(p=>p.Active!=0))return null;
        var before=valid.Leaves.SelectMany(p=>p.Tabs).Where(h=>!IsIconic(h) && !IsZoomed(h)).ToDictionary(h=>h,Frame);
        var placed=FitAndPlace(valid,null);
        if(placed==null)
            foreach(var (h,rect) in before)Place(h,rect);
        return placed;
    }
}

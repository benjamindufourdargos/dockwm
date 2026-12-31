using DockWM.Core;
using System.Drawing;
using static DockWM.Win.Native;

namespace DockWM.Win;

internal partial class Program
{
    internal readonly Desktop desktop=new(new WindowOperations());
    internal MonitorDocks docks=>desktop.Docks;
    internal readonly Dictionary<nint,TabStrip> bars=[];
    internal readonly TabNames tabNames=new();

    internal PanelNode? Group(nint h)=>docks.Group(h);
    internal void OnWindowLifecycle(nint hook,uint type,nint h,int obj,int child,uint tid,uint time)
    {
        if(h==0 || obj!=0 || child!=0)return;
        if(type==0x8002)
        {
            if(demo==null && detectAtStartup && h!=moving && GetAncestor(h,2)==h &&
               (Style(h,-16)&0x40000)!=0 && !docks.Contains(h))
            {
                GetWindowThreadProcessId(h,out var pid);
                if(pid!=Environment.ProcessId)desktop.WindowOpened(h,Environment.TickCount64);
            }
            if(desktop.CheckingOpenings)openingDelay.Start();
            return;
        }
        tabNames.Forget(h);
        if(h==moving)Stop();
        Detach(h);
    }

    internal void OnFocus(nint hook,uint type,nint h,int obj,int child,uint tid,uint time)
    {
        if(h==0 || h!=GetForegroundWindow())return;
        if(presenter is {Idle:true} output && h==output.Handle)output.RequestChoices();
        foreach(var strip in bars.Values)strip.SyncForeground(h);
        if(desktop.Settling || (displayDelay.IsEnabled && checksRemaining==3) || bars.Values.Any(b=>b.MovingPane))return;
        if(Group(h)?.Find(h) is not {} pane)return;
        if(pane.HasTabs)SelectTab(h,false);
        else if(!IsIconic(h) && !IsZoomed(h) && h!=moving && !WindowFit.Close(Frame(h),pane.Content))
            Place(h,pane.Content);
    }

    internal void SelectTab(nint h,bool clicked)
    {
        if(Group(h)?.Find(h) is not {} pane || !IsWindow(h))return;
        if(IsIconic(h))ShowWindow(h,9);
        if(!IsZoomed(h))Place(h,pane.Content);
        desktop.SelectTab(h,clicked);
        RefreshBars();
    }

    void MovePane(nint h,Point? cursor,Point? anchor)
    {
        if(anchor is {} offset && cursor is {} hover)
        {
            if(!desktop.DraggingStack && desktop.BeginStack(h) && desktop.Stack?.Remaining is {} rest)
            {
                foreach(var pane in rest.Leaves.Where(p=>p.HasTabs))
                {
                    var key=pane.Tabs.FirstOrDefault(bars.ContainsKey);
                    if(bars.TryGetValue(key,out var strip))strip.ShowPane(pane);
                }
            }
            Render(desktop.FloatStack(hover,offset) ?? default);
            return;
        }

        Render(default);
        if(!desktop.DraggingStack)return;
        desktop.EndStack(cursor,(from,into)=>presenter?.Merging(from,into));
        RefreshBars();
    }

    bool refreshing, refreshRequested;
    internal void RefreshBars()
    {
        if(refreshing){refreshRequested=true;return;}
        refreshing=true;
        try { RefreshBarsOnce(); }
        finally
        {
            refreshing=false;
            if(refreshRequested)
            {
                refreshRequested=false;
                app.Dispatcher.InvokeAsync(RefreshBars);
            }
        }
    }

    void RefreshBarsOnce()
    {
        if(highlightedPane is {} id)HighlightPane(id);
        var keep=new HashSet<nint>();
        foreach(var pane in docks.Active.SelectMany(t=>t.Leaves).Where(p=>p.HasTabs).ToArray())
        {
            var key=pane.Tabs.FirstOrDefault(bars.ContainsKey,pane.Tabs[0]);
            keep.Add(key);
            if(!bars.TryGetValue(key,out var strip))
                bars[key]=strip=new TabStrip(tabNames,h=>SelectTab(h,true),desktop.MoveTab,MovePane);
            if(!TabStrip.CanShow(pane)){strip.Suspend(pane);continue;}
            // Inactive tabs stay behind the active window. No process is hidden or suspended.
            foreach(var h in pane.Tabs)
                if(h!=pane.Active && !IsIconic(h))SetWindowPos(h,pane.Active,0,0,0,0,0x213);
            strip.ShowPane(pane);
        }
        foreach(var key in bars.Keys.Except(keep).ToArray())
        {
            bars.Remove(key,out var old);
            old!.Close();
        }
    }

    internal void Detach(nint id)
    {
        if(desktop.Forget(id))RefreshBars();
    }

    internal void VerifyDrop(bool interrupted)
    {
        desktop.VerifyDrop(Environment.TickCount64,interrupted);
        if(desktop.Settling)return;
        timer.Stop();
        RefreshBars();
    }

    void Update()
    {
        if(desktop.Settling){VerifyDrop(Down(1));return;}
        if(!Down(1)){timer.Stop();Render(default);return;}
        TrackMove(false);
    }

    void Finish() => TrackMove(true);

    void TrackMove(bool released)
    {
        var id=moving;
        var frame=Frame(id);
        if(frame.IsEmpty){Stop();return;}
        var before=Group(id);
        bool hasCursor=GetCursorPos(out var cursor);
        var preview=desktop.Track(frame,cursor,hasCursor && Down(16),released);
        if(!ReferenceEquals(before,Group(id)))RefreshBars();
        if(!released){Render(preview ?? default);return;}
        Stop();
        if(desktop.Settling)timer.Start();
    }
}

using System.Drawing;

namespace DockWM.Core;

// The original tree stays available for cancellation and presentation.
// During a drag, only the remaining panes participate in hit testing.
public sealed record PaneMove(Display Source,PanelNode Original,Pane Stack,PanelNode? Remaining)
{
    public static PaneMove? Begin(MonitorDocks docks,nint handle)
    {
        if(docks.Group(handle) is not {} root || root.Find(handle) is not {HasTabs:true} pane)return null;
        var source=docks.Screens.Single(s=>ReferenceEquals(docks[s],root));
        var remaining=root.Edit(handle,_=>null);
        if(remaining!=null && !remaining.Leaves.Any(p=>p.Active!=0))remaining=null;
        return new(source,root,pane,remaining);
    }

    public sealed record Drop(Display Target,PanelNode? Previous,PanelNode Destination,Rectangle Preview);

    public Drop? Plan(MonitorDocks docks,Point cursor)
    {
        if(!ReferenceEquals(docks[Source],Original) || docks.At(cursor) is not {} target)return null;
        var previous=target==Source ? Remaining : docks[target];
        // Use the ordinary window planner for splits, vacancies and merges.
        var next=ScreenDock.Plan(previous,target.Work,Stack.Active,cursor);
        if(next?.Find(Stack.Active) is not {} slot)return null;
        var destination=next.Edit(Stack.Active,p=>p.HasTabs
            ? p with {Tabs=[..p.Tabs[..^1],..Stack.Tabs]}
            : Stack.Arrange(p.Area))!;
        return new(target,previous,destination,slot.Area);
    }
}

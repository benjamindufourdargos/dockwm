using System.Drawing;

namespace DockWM.Core;

// One screen, one tree. Unmanaged windows never participate in hit testing.
public static class ScreenDock
{
    public static PanelNode? Plan(PanelNode? root, Rectangle work, nint window, Point cursor)
    {
        if(window==0 || !work.Contains(cursor) || root?.Find(window)!=null)return null;
        PanelNode next;
        if(root==null)
        {
            var preview=DockPreview.Compute(work,cursor,true)!.Value;
            var occupied=new Pane(work,[window],window);
            if(preview.Zone==DockZone.Tabs)next=occupied;
            else
            {
                var vacant=new Pane(work,[],0);
                bool first=preview.Zone is DockZone.Left or DockZone.Top;
                bool across=preview.Zone is DockZone.Left or DockZone.Right;
                next=new Branch(work,across,first ? occupied : vacant,first ? vacant : occupied)
                    .Divide(work,(across ? work.Width : work.Height)/2);
            }
        }
        else
        {
            if(root.Area!=work)return null;
            var target=root.Leaves.FirstOrDefault(p=>p.Area.Contains(cursor));
            if(target==null)return null;
            next=target.Tabs.Length==0
                ? root.Edit(0,p=>p.Id==target.Id ? p with { Tabs=[window], Active=window } : p)!
                : root.Insert(window,target.Active,DockPreview.Compute(target.Area,cursor,true)!.Value.Zone);
        }
        return next.Fits ? next : null;
    }

    public static PanelNode? Remove(PanelNode tree,nint window)
    {
        var next=tree.Remove(window);
        return next!=null && next.Leaves.Any(p=>p.Tabs.Length>0) ? next : null;
    }

    public static PanelNode Resize(PanelNode tree,nint window,Rectangle proposed)
    {
        var pane=tree.Find(window)!;
        var area=tree.Area;
        var fixedEdges=Rectangle.FromLTRB(
            pane.Area.Left==area.Left ? area.Left : proposed.Left,
            pane.Area.Top==area.Top ? area.Top : proposed.Top,
            pane.Area.Right==area.Right ? area.Right : proposed.Right,
            pane.Area.Bottom==area.Bottom ? area.Bottom : proposed.Bottom);
        var next=tree.Resize(window,fixedEdges);
        return next.Area==area ? next : tree;
    }
}

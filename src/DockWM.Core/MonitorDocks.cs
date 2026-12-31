using System.Drawing;

namespace DockWM.Core;

public sealed record Display(string Id,string Name,Rectangle Work,uint Dpi);

public sealed class MonitorDocks
{
    readonly Dictionary<string,PanelNode> trees=[];
    public Display[] Screens { get; private set; }=[];
    public PanelNode? this[Display screen] => trees.GetValueOrDefault(screen.Id);
    public IEnumerable<PanelNode> Active => Screens.Select(s=>this[s]).OfType<PanelNode>();
    public bool HasOccupiedPanes => Active.Any(tree => tree.Leaves.Any(p => p.Active != 0));
    public Display? At(Point point)=>Screens.FirstOrDefault(s=>s.Work.Contains(point));
    public Pane? OccupiedPaneAt(Point point)=>At(point) is {} screen
        ? this[screen]?.Leaves.FirstOrDefault(p=>p.Active!=0 && p.Area.Contains(point)) : null;
    public PanelNode? Group(nint h)=>Active.FirstOrDefault(t=>t.Find(h)!=null);
    public bool Contains(nint h)=>trees.Values.Any(t=>t.Find(h)!=null);

    public void Set(Display screen,PanelNode? tree)
    {
        if(tree==null)trees.Remove(screen.Id);
        else trees[screen.Id]=tree;
    }

    public void Replace(PanelNode old,PanelNode? next) =>
        Set(Screens.Single(s=>ReferenceEquals(this[s],old)),next);

    // A user gesture or closure also invalidates membership in a sleeping dock.
    public PanelNode? Remove(nint h)
    {
        foreach(var (id,tree) in trees)
        {
            if(tree.Find(h)==null)continue;
            var next=ScreenDock.Remove(tree,h);
            if(next==null)trees.Remove(id);
            else trees[id]=next;
            return Screens.Any(s=>s.Id==id) ? next : null;
        }
        return null;
    }

    public void Reconcile(Display[] screens,Func<PanelNode,PanelNode?> restore,
        Func<PanelNode,bool>? needsRepair=null,bool retryPending=false)
    {
        var previous=Screens;
        Screens=screens;
        foreach(var screen in screens)
        {
            if(this[screen] is not {} tree)continue;
            var old=previous.FirstOrDefault(s=>s.Id==screen.Id);
            if(old?.Work==screen.Work && old.Dpi==screen.Dpi && needsRepair?.Invoke(tree)!=true)continue;
            var arranged=tree.Arrange(screen.Work);
            var placed=arranged.Fits ? restore(arranged) : null;
            // Windows can temporarily reject placements during resume.
            Set(screen,placed ?? (retryPending && arranged.Fits ? arranged : null));
        }
    }
}

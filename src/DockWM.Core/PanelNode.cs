using System.Drawing;

namespace DockWM.Core;

// Each node owns a rectangle in physical desktop pixels. Changes build a new tree
// so a refused placement can be rolled back without touching the old layout.
public abstract record PanelNode(Rectangle Area)
{
    public abstract IEnumerable<Pane> Leaves { get; }
    public Pane? Find(nint h) => Leaves.FirstOrDefault(p => p.Tabs.Contains(h));
    public bool Fits => Leaves.All(p => p.Content.Width > 0 && p.Content.Height > 0);
    public abstract PanelNode Arrange(Rectangle area);
    internal abstract PanelNode? Edit(nint h, Func<Pane,PanelNode?> change);

    public PanelNode Insert(nint h, nint target, DockZone side)
    {
        if (h == 0 || Find(h) != null || Find(target) == null)
            throw new ArgumentException("Invalid window or target");
        return Edit(target, p => {
            if (side == DockZone.Tabs) return p with { Tabs=[..p.Tabs,h], Active=h };
            bool across = side is DockZone.Left or DockZone.Right;
            var fresh = new Pane(p.Area,[h],h);
            var first = side is DockZone.Left or DockZone.Top;
            return new Branch(p.Area,across,first ? fresh : p,first ? p : fresh).Divide(p.Area,
                (across ? p.Area.Width : p.Area.Height)/2);
        })!;
    }

    public PanelNode MoveTab(nint h,int destination)
    {
        var pane=Find(h);
        if(pane==null || destination<0 || destination>=pane.Tabs.Length)return this;
        int source=Array.IndexOf(pane.Tabs,h);
        if(source==destination)return this;
        var order=pane.Tabs.ToList();
        order.RemoveAt(source);
        order.Insert(destination,h);
        return Edit(h,p=>p with { Tabs=order.ToArray() })!;
    }

    public PanelNode Select(nint h) => Edit(h,p => p with { Active=h })!;
    public PanelNode? Remove(nint h) => Edit(h,p => {
        var rest = p.Tabs.Where(t => t != h).ToArray();
        return rest.Length == 0 ? null : p with { Tabs=rest, Active=h==p.Active ? rest[^1] : p.Active };
    });

    public PanelNode Resize(nint h, Rectangle content)
    {
        var p = Find(h) ?? throw new ArgumentException(nameof(h));
        var proposed = Rectangle.FromLTRB(content.Left,content.Top-p.Header,content.Right,content.Bottom);
        var next = Propagate(h,proposed);
        return next.Fits ? next : this;
    }
    internal abstract PanelNode Propagate(nint h, Rectangle proposed);
}

public sealed record Pane : PanelNode
{
    public Guid Id { get; } = Guid.NewGuid();
    public nint[] Tabs { get; init; }
    public nint Active { get; init; }
    public int Header => Tabs.Length > 1 ? 34 : 0;
    public Rectangle Content => Rectangle.FromLTRB(Area.Left,Area.Top+Header,Area.Right,Area.Bottom);
    public Pane(Rectangle area,nint[] tabs,nint active) : base(area) => (Tabs,Active)=(tabs,active);
    public override IEnumerable<Pane> Leaves { get { yield return this; } }
    public override PanelNode Arrange(Rectangle area) => this with { Area=area };
    internal override PanelNode? Edit(nint h,Func<Pane,PanelNode?> change) => (h==0 ? Tabs.Length==0 : Tabs.Contains(h)) ? change(this) : this;
    internal override PanelNode Propagate(nint h,Rectangle proposed) => Arrange(proposed);
}

public sealed record Branch : PanelNode
{
    public bool Across { get; }
    public PanelNode A { get; }
    public PanelNode B { get; }
    internal Branch(Rectangle area,bool across,PanelNode a,PanelNode b) : base(area) => (Across,A,B)=(across,a,b);
    public override IEnumerable<Pane> Leaves => A.Leaves.Concat(B.Leaves);
    int Length(Rectangle r) => Across ? r.Width : r.Height;
    internal Branch Divide(Rectangle area,int cut)
    {
        var left = Across ? area with { Width=cut } : area with { Height=cut };
        var right = Across ? area with { X=left.Right, Width=area.Width-cut }
                           : area with { Y=left.Bottom, Height=area.Height-cut };
        return new(area,Across,A.Arrange(left),B.Arrange(right));
    }
    public override PanelNode Arrange(Rectangle area) => area==Area ? this :
        Divide(area,(int)Math.Round((double)Length(A.Area)*Length(area)/Math.Max(1,Length(Area))));

    internal override PanelNode? Edit(nint h,Func<Pane,PanelNode?> change)
    {
        var a=A.Edit(h,change);
        var b=B.Edit(h,change);
        if(a==null)return b!.Arrange(Area);
        if(b==null)return a.Arrange(Area);
        return new Branch(Area,Across,a,b);
    }

    internal override PanelNode Propagate(nint h,Rectangle proposed)
    {
        // Only the changed subtree can move this divider. Its sibling reflows
        // proportionally, then the combined outer bounds propagate up one level.
        bool first=A.Find(h)!=null;
        var child=(first ? A : B).Propagate(h,proposed);
        var pair=new DockPair(A.Area,B.Area,Across ? DockZone.Left : DockZone.Top);
        if(!first) pair=pair.Reverse();
        var resized=pair.Resize(child.Area,new Size(1,1));
        var active=child.Arrange(resized.Active);
        var other=(first ? B : A).Arrange(resized.Other);
        return new Branch(resized.Area,Across,first ? active : other,first ? other : active);
    }
}


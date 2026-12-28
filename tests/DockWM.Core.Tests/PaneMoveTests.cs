using DockWM.Core;
using System.Drawing;
using Xunit;

namespace DockWM.Core.Tests;

public class PaneMoveTests
{
    readonly Display left=new("a","Left",new(-1200,0,1200,800),144);
    readonly Display right=new("b","Right",new(0,0,1600,900),96);
    readonly MonitorDocks docks=new();

    public PaneMoveTests()
    {
        docks.Reconcile([left,right],t=>t);
        docks.Set(left,new Pane(left.Work,[1,2],1).Insert(3,1,DockZone.Right).Insert(4,3,DockZone.Tabs));
    }

    [Fact]
    public void ExpandedNeighborAcceptsMergeInsideFormerSourceArea()
    {
        var before=docks[left]!;
        var drag=PaneMove.Begin(docks,1)!;
        Assert.Equal(left.Work,drag.Remaining!.Find(3)!.Area);
        Assert.Null(drag.Remaining.Find(2));
        var plan=drag.Plan(docks,new(-700,400))!;
        var merged=Assert.IsType<Pane>(plan.Destination);
        Assert.Equal(left.Work,plan.Preview);
        Assert.Equal(left.Work,merged.Area);
        Assert.Equal(new nint[]{3,4,1,2},merged.Tabs);
        Assert.Equal((nint)1,merged.Active);
        Assert.Same(before,docks[left]);
        Assert.Equal(new nint[]{1,2},before.Find(1)!.Tabs);
    }

    [Fact]
    public void PreviewAndDropUseExpandedAreaLikeOrdinaryDocking()
    {
        var drag=PaneMove.Begin(docks,1)!;
        foreach(var point in new Point[]{new(-1199,400),new(-2,400),new(-600,1),new(-600,799),new(-600,400)})
        {
            var plan=drag.Plan(docks,point)!;
            var expected=ScreenDock.Plan(drag.Remaining,left.Work,1,point)!.Find(1)!;
            Assert.Equal(expected.Area,plan.Preview);
            Assert.Equal(plan.Preview,plan.Destination.Find(1)!.Area);
            if(!expected.HasTabs)Assert.Equal(drag.Stack.Id,plan.Destination.Find(1)!.Id);
        }
    }

    [Fact]
    public void NestedStackOnlyExpandsItsSibling()
    {
        var before=docks[left]!.Insert(5,3,DockZone.Bottom);
        docks.Set(left,before);
        var drag=PaneMove.Begin(docks,4)!;
        Assert.Equal(before.Find(1),drag.Remaining!.Find(1));
        Assert.Equal(new Rectangle(-600,0,600,800),drag.Remaining.Find(5)!.Area);
        Assert.Equal(new nint[]{5,3,4},drag.Plan(docks,new(-300,350))!.Destination.Find(4)!.Tabs);
    }

    [Fact]
    public void MoveAcrossDisplaysAndFillVacancy()
    {
        var drag=PaneMove.Begin(docks,1)!;
        var plan=drag.Plan(docks,new(1,450))!;
        Assert.Equal(left.Work,drag.Remaining!.Find(3)!.Area);
        Assert.Equal(new Rectangle(0,0,800,900),plan.Preview);
        docks.Set(right,plan.Destination);
        docks.Set(left,drag.Remaining);
        var other=PaneMove.Begin(docks,4)!;
        Assert.Null(other.Remaining);
        var fill=other.Plan(docks,new(1599,20))!;
        Assert.Equal(new nint[]{3,4},fill.Destination.Find(3)!.Tabs);
        Assert.Equal(new Rectangle(800,0,800,900),fill.Preview);
    }

    [Fact]
    public void LastStackCanRedockAnywhereOnEmptyDisplay()
    {
        docks.Set(right,new Pane(right.Work,[5,6],6));
        var drag=PaneMove.Begin(docks,5)!;
        Assert.Null(drag.Remaining);
        Assert.Equal(new Rectangle(800,0,800,900),drag.Plan(docks,new(1599,450))!.Preview);
        Assert.Equal(right.Work,drag.Plan(docks,new(800,450))!.Preview);
    }

    [Fact]
    public void RejectOutsideSingleWindowAndStaleDrag()
    {
        var drag=PaneMove.Begin(docks,1)!;
        Assert.Null(drag.Plan(docks,new(1600,500)));
        docks.Remove(2);
        Assert.Null(PaneMove.Begin(docks,1));
        Assert.Null(drag.Plan(docks,new(-600,400)));
    }
}

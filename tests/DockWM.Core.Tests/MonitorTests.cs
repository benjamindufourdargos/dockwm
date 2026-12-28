using System;
using System.Linq;
using DockWM.Core;
using System.Drawing;
using Xunit;

namespace DockWM.Core.Tests;

public class MonitorTests
{
    static readonly Display Left=new("a","Display 2",new(-1200,0,1200,800),120);
    static readonly Display Main=new("b","Display 1",new(0,0,1600,900),96);
    readonly MonitorDocks docks=new();

    public MonitorTests()
    {
        docks.Reconcile([Main,Left],t=>t);
        docks.Set(Main,new Pane(Main.Work,[1],1));
        docks.Set(Left,new Pane(Left.Work,[2,3],3).Insert(4,2,DockZone.Right));
    }

    [Fact]
    public void SameDisplaysRetryTransientFailureWithoutLosingTabIdentity()
    {
        var left=docks[Left]!;
        var main=docks[Main];
        docks.Reconcile([Main],_=>throw new Exception());
        docks.Reconcile([Main,Left],_=>null,retryPending:true);
        Assert.Same(left,docks.Group(2));
        int repairs=0;
        docks.Reconcile([Main,Left],t=>{repairs++;return t;},t=>t.Find(2)!=null);
        Assert.Equal(1,repairs);
        Assert.Same(main,docks[Main]);
        Assert.Equal(left.Find(2)!.Id,docks.Group(2)!.Find(2)!.Id);
        Assert.Equal((nint)3,docks.Group(2)!.Find(2)!.Active);
    }

    [Fact]
    public void RecognizeOuterInsetsWithoutRelaxingSharedEdges()
    {
        var tree=LayoutDetection.Detect(Left.Work,[
            (1,new(-1190,8,690,784)),(2,new(-500,8,490,784))],12)!;
        Assert.Equal(new Rectangle(-1200,0,700,800),tree.Find(1)!.Area);
        Assert.Equal(new Rectangle(-500,0,500,800),tree.Find(2)!.Area);
        Assert.Null(LayoutDetection.Detect(Left.Work,[
            (1,new(-1190,8,680,784)),(2,new(-500,8,490,784))],12));
        Assert.Null(LayoutDetection.Detect(Left.Work,[(1,new(-1180,8,580,784))],12));
        Assert.Null(LayoutDetection.Detect(Left.Work,[(1,new(-1190,8,1180,784))],12));
    }

    [Fact]
    public void CursorChoosesIndependentRoots()
    {
        Assert.Same(Left,docks.At(new(-1,200)));
        Assert.Same(Main,docks.At(new(0,200)));
        Assert.Null(docks.At(new(-2,900)));
        var other=docks[Main];
        docks.Replace(docks[Left]!,ScreenDock.Resize(docks[Left]!,2,new(-1200,0,700,800)));
        Assert.Same(other,docks[Main]);
        Assert.Equal(500,docks.Group(4)!.Find(4)!.Area.Width);
    }

    [Fact]
    public void SleepMoveCloseAndWakePreserveOnlyRemainingWindows()
    {
        var id=docks[Left]!.Find(2)!.Id;
        docks.Reconcile([Main],_=>throw new Exception());
        Assert.Null(docks.Group(2));
        Assert.True(docks.Contains(2));
        Assert.Null(docks.Remove(3));
        docks.Set(Main,ScreenDock.Plan(docks[Main],Main.Work,3,new(600,400)));
        docks.Remove(4);
        var main=docks[Main];
        docks.Reconcile([Left,Main],t=>t);
        Assert.Same(main,docks.Group(3));
        Assert.False(docks.Contains(4));
        Assert.Equal(id,docks.Group(2)!.Find(2)!.Id);
        Assert.Equal(Left.Work,docks.Group(2)!.Find(2)!.Area);
        Assert.Null(docks[Left]!.Find(3));
    }

    [Fact]
    public void ReconfigureByIdentityKeepsProportionsAndSelection()
    {
        var changed=Left with {Work=new(1600,-200,800,1200),Name="Display 3",Dpi=144};
        docks.Reconcile([Main,changed],t=>t);
        var pane=docks[changed]!.Find(2)!;
        Assert.Equal(new Rectangle(1600,-200,400,1200),pane.Area);
        Assert.Equal((nint)3,pane.Active);
        docks.Reconcile([Main,changed with {Dpi=96}],_=>null);
        Assert.Null(docks.Group(3));
        Assert.NotNull(docks.Group(1));
    }

    [Fact]
    public void DetectNestedWithGapTabsAndFloatingWindow()
    {
        var tree=LayoutDetection.Detect(Left.Work,[
            (5,new(-800,100,300,200)),(1,new(-1200,0,700,800)),
            (2,new(-499,0,499,300)),(4,new(-500,300,500,500)),(3,new(-500,300,500,500))])!;
        Assert.Equal(3,tree.Leaves.Count());
        Assert.Null(tree.Find(5));
        Assert.Equal(-500,tree.Find(2)!.Area.Left);
        Assert.Equal(new nint[]{4,3},tree.Find(3)!.Tabs);
        Assert.Equal((nint)4,tree.Find(3)!.Active);
    }

    [Fact]
    public void SingleHalfLeavesVacancyAndOtherShapesStayFloating()
    {
        var tree=LayoutDetection.Detect(Main.Work,[(1,new(0,450,1600,450))])!;
        Assert.Equal(0,tree.Leaves.First().Active);
        Assert.Null(LayoutDetection.Detect(Main.Work,[(1,new(0,0,720,900))]));
        Assert.Null(LayoutDetection.Detect(Main.Work,[(1,Main.Work)]));
        Assert.Null(LayoutDetection.Detect(Main.Work,[(1,new(0,0,800,900)),(2,new(700,0,900,900))]));
    }

    [Fact]
    public void RejectCompetingTilingsButAcceptGrid()
    {
        Assert.Null(LayoutDetection.Detect(Main.Work,[(1,new(0,0,800,900)),(2,new(800,0,800,900)),
            (3,new(0,0,1600,450)),(4,new(0,450,1600,450))]));
        var grid=LayoutDetection.Detect(Main.Work,[(1,new(0,0,800,450)),(2,new(800,0,800,450)),
            (3,new(0,450,800,450)),(4,new(800,450,800,450))]);
        Assert.Equal(4,grid!.Leaves.Count());
    }
}

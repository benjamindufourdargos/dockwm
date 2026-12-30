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
    public void PresentationTargetsOnlyOccupiedPanesOnConnectedDisplays()
    {
        docks.Set(Left,docks[Left]!.Insert(5,4,DockZone.Bottom));
        Assert.Equal((nint)3,docks.OccupiedPaneAt(new(-601,400))!.Active);
        Assert.Equal((nint)4,docks.OccupiedPaneAt(new(-600,399))!.Active);
        Assert.Equal((nint)5,docks.OccupiedPaneAt(new(-600,400))!.Active);
        Assert.Equal((nint)1,docks.OccupiedPaneAt(new(0,400))!.Active);
        Assert.Null(docks.OccupiedPaneAt(new(-600,800)));
        docks.Set(Main,new Pane(Main.Work,[],0));
        Assert.Null(docks.OccupiedPaneAt(new(0,400)));
        docks.Reconcile([Main],t=>t);
        Assert.Null(docks.OccupiedPaneAt(new(-600,400)));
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
        var gap=LayoutDetection.Detect(Left.Work,[
            (1,new(-1190,8,680,784)),(2,new(-500,8,490,784))],12)!;
        Assert.Equal(new Rectangle(-510,0,10,800),gap.Leaves.Single(p=>p.Active==0).Area);
        var band=LayoutDetection.Detect(Left.Work,[(1,new(-1180,8,580,784))],12)!;
        Assert.Equal(new Rectangle(-1180,0,580,800),band.Find(1)!.Area);
        Assert.Equal(Left.Work,LayoutDetection.Detect(Left.Work,[(1,new(-1190,8,1180,784))],12)!.Area);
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
    public void ReopenedWindowRejoinsRemainingTabWithoutResizing()
    {
        var before=docks[Left]!;
        var survivor=ScreenDock.Remove(before,3)!;
        var pane=survivor.Find(2)!;
        var next=LayoutDetection.Attach(survivor,5,pane.Area,true,null)!;
        Assert.Equal(pane.Id,next.Find(5)!.Id);
        Assert.Equal(new nint[]{2,5},next.Find(5)!.Tabs);
        Assert.Equal((nint)5,next.Find(5)!.Active);
        Assert.Same(survivor.Find(4),next.Find(4));
        Assert.Equal(pane.Area,next.Find(5)!.Area);
        Assert.Null(LayoutDetection.Attach(next,5,pane.Area,true,null));
    }

    [Fact]
    public void AutoAttachRequiresMatchingBoundsAndProtectsPresentation()
    {
        var tree=docks[Left]!;
        var pane=tree.Find(2)!;
        Assert.Null(LayoutDetection.Attach(tree,5,pane.Area,true,pane.Id));
        var next=LayoutDetection.Attach(tree,5,pane.Area with {Width=pane.Area.Width-20},false,null)!;
        Assert.Equal(pane.Active,next.Find(5)!.Active);
    }

    [Theory]
    [InlineData(0,0,560,500,true)]
    [InlineData(0,0,559,500,false)]
    [InlineData(0,0,1142,500,true)]
    [InlineData(0,0,1143,500,false)]
    [InlineData(240,0,800,500,true)]
    [InlineData(241,0,800,500,false)]
    [InlineData(160,70,800,500,false)]
    [InlineData(0,0,0,500,false)]
    public void AutoAttachRequiresSeventyPercentOfBothAreas(int x,int y,int width,int height,bool matches)
    {
        var pane=new Pane(new(-800,0,800,500),[1],1);
        var next=LayoutDetection.Attach(pane,2,new(-800+x,y,width,height),true,null);
        Assert.Equal(matches,next!=null);
    }

    [Fact]
    public void DetectionKeepsStricterThresholdThanOpening()
    {
        var frame=new Rectangle(50,45,1500,360);
        Assert.Null(LayoutDetection.Detect(Main.Work,[(1,frame)]));
        var tree=LayoutDetection.Detect(Main.Work,[(1,frame),(2,new(0,0,1600,450))])!;
        Assert.Null(tree.Find(1));
        Assert.NotNull(LayoutDetection.Attach(tree,1,frame,true,null));
    }

    [Fact]
    public void AutoAttachFillsVacancyButLeavesStraddlingWindowFloating()
    {
        var tree=docks[Left]!;
        Assert.Null(LayoutDetection.Attach(tree,5,new(-900,0,600,800),true,null));
        var empty=new Pane(Left.Work,[],0);
        var next=LayoutDetection.Attach(empty,5,new(-1190,0,1190,800),false,null)!;
        Assert.Equal(empty.Id,next.Find(5)!.Id);
        Assert.Equal((nint)5,next.Find(5)!.Active);
    }

    [Fact]
    public void FloatingWindowsAcrossDividerDoNotHideLaptopTopHalf()
    {
        var work=new Rectangle(72,0,1848,1200);
        var top=new Rectangle(72,0,1848,600);
        var tree=LayoutDetection.Detect(work,[
            (1,new(108,38,1734,927)),(2,top),(3,new(492,260,1116,871))],18)!;
        Assert.Equal(top,tree.Find(2)!.Area);
        Assert.Null(tree.Find(1));
        Assert.Null(tree.Find(3));
        Assert.Equal(new Rectangle(72,600,1848,600),tree.Leaves.Single(p=>p.Active==0).Area);
    }

    [Fact]
    public void FloatingWindowAcrossVerticalDividerDoesNotBlockLeftHalf()
    {
        var tree=LayoutDetection.Detect(Left.Work,[(1,new(-1200,0,600,800)),(2,new(-850,0,500,450))])!;
        Assert.NotNull(tree.Find(1));
        Assert.Null(tree.Find(2));
    }

    [Fact]
    public void ThreeEdgesPreserveWidthAndCompetingStripsAreAmbiguous()
    {
        var tree=LayoutDetection.Detect(Main.Work,[(1,new(0,450,1600,450))])!;
        Assert.Equal(0,tree.Leaves.First().Active);
        Assert.Equal(720,LayoutDetection.Detect(Main.Work,[(1,new(0,0,720,900))])!.Find(1)!.Area.Width);
        Assert.Null(LayoutDetection.Detect(Main.Work,[(1,new(0,0,800,900)),(2,new(700,0,900,900))]));
    }

    [Theory]
    [InlineData(0,160,440,300,3)]
    [InlineData(640,0,400,300,3)]
    [InlineData(1200,600,400,300,2)]
    [InlineData(0,200,1600,350,2)]
    [InlineData(400,0,500,900,2)]
    public void EdgeWindowsLeaveIndividuallyAddressableVacancies(int x,int y,int w,int h,int count)
    {
        var frame=new Rectangle(x,y,w,h);
        var tree=LayoutDetection.Detect(Main.Work,[(1,frame)])!;
        Assert.Equal(frame,tree.Find(1)!.Area);
        Assert.Equal(count+1,tree.Leaves.Count());
        Assert.Equal(1600*900,tree.Leaves.Sum(p=>p.Area.Width*p.Area.Height));
        foreach(var empty in tree.Leaves.Where(p=>p.Active==0))
        {
            var drop=ScreenDock.Plan(tree,Main.Work,2,empty.Area.Location)!;
            var attach=LayoutDetection.Attach(tree,2,empty.Area,true,null)!;
            foreach(var next in new[]{drop,attach})
            {
                Assert.Equal(empty.Id,next.Leaves.Single(p=>p.Active==2).Id);
                Assert.Equal(count-1,next.Leaves.Count(p=>p.Active==0));
            }
        }
    }

    [Fact]
    public void GlobalDockOnlyWhenNoMoreSpecificLayoutExists()
    {
        var global=Assert.IsType<Pane>(LayoutDetection.Detect(Main.Work,[(1,Main.Work),(2,Main.Work)]));
        Assert.Equal(new nint[]{1,2},global.Tabs);
        var tree=LayoutDetection.Detect(Main.Work,[(1,Main.Work),(2,new(0,0,1600,380)),
            (3,new(0,380,800,520)),(4,new(0,220,500,320))])!;
        Assert.Null(tree.Find(1));
        Assert.NotNull(tree.Find(2));
        Assert.NotNull(tree.Find(3));
        Assert.Null(tree.Find(4));
    }

    [Fact]
    public void UnanchoredFramesMustMatchHalfOrRecognizedPaneInBothDirections()
    {
        var nearTop=new Rectangle(40,20,1520,400);
        var tree=LayoutDetection.Detect(Main.Work,[(1,nearTop)])!;
        Assert.Equal(new Rectangle(0,0,1600,450),tree.Find(1)!.Area);
        Assert.Null(LayoutDetection.Detect(Main.Work,[(1,new(40,20,1520,300))]));
        var stack=LayoutDetection.Detect(Main.Work,[(1,new(0,0,1600,410)),(2,nearTop)])!;
        Assert.Equal(new nint[]{1,2},stack.Find(1)!.Tabs);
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

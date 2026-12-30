using System.Collections.Generic;
using System.Drawing;
using DockWM.Core;
using DockWM.Mac;
using Xunit;

public class MacDesktopTests : IWindows
{
    static readonly Rectangle Work = new(-1200, 25, 1200, 800);
    readonly Dictionary<nint, Rectangle> frames = new();
    readonly Desktop desktop;
    nint raised;
    static readonly Display Left = new("A","Left",Work,96);
    static readonly Display Right = new("B","Right",new(0,0,1200,800),192);
    public MacDesktopTests()
    {
        desktop = new(this);
        desktop.Displays([Left],() => []);
    }

    Rectangle? IWindows.Frame(nint id) => frames[id];
    bool IWindows.Place(nint id, Rectangle frame)
    {
        frames[id] = frame;
        return frame.Width >= 320;
    }
    void IWindows.Raise(nint id) => raised = id;

    void Drop(nint id, int x, int y = 400)
    {
        desktop.Begin(id, new(10,10,500,500));
        frames[id] = new(x,y,500,500);
        desktop.Track(frames[id], new(x,y), true, true);
    }

    [Fact]
    public void ShiftReleaseCancelsWithoutMovingOtherWindows()
    {
        Drop(1,-1190);
        desktop.Begin(2,new(10,10,500,500));
        var cursor = new Point(-300,400);
        var moved = new Rectangle(-350,300,500,500);
        Assert.Equal(new Rectangle(-600,25,600,800),desktop.Track(moved,cursor,true,false));
        Assert.Null(desktop.Track(moved,cursor,false,false));
        desktop.Track(moved,cursor,false,true);
        Assert.Null(desktop.Docks[Left]!.Find(2));
        Assert.Equal(600,frames[1].Width);
    }

    [Fact]
    public void ResizeUpdatesNestedNeighborsBeforeReleaseAndNormalMoveDetaches()
    {
        Drop(1,-1190);
        Drop(2,-300);
        Drop(3,-300,820);
        desktop.Begin(1,frames[1]);
        frames[1] = frames[1] with { Width = 700 };
        desktop.Track(frames[1],default,false,false);
        Assert.Equal(new Rectangle(-500,25,500,400),frames[2]);
        Assert.Equal(new Rectangle(-500,425,500,400),frames[3]);
        desktop.Track(frames[1],default,false,true);
        desktop.Begin(1,frames[1]);
        desktop.Track(frames[1] with { X = 100 },default,false,true);
        Assert.Null(desktop.Docks[Left]!.Find(1));
        Assert.Equal(1200,frames[3].Width);
    }

    [Fact]
    public void FailedSplitRestoresBothFrames()
    {
        Drop(1,-1190);
        var before = frames[1];
        Drop(2,-1190);
        Assert.Equal(before,frames[1]);
        Assert.Equal(500,frames[2].Width);
        Assert.Null(desktop.Docks[Left]!.Find(2));
    }

    [Fact]
    public void TabReorderPreservesSelectionAndClickRaisesWindow()
    {
        Drop(1,-600);
        Drop(2,-600);
        desktop.Tab(2,0);
        Assert.Equal(new nint[]{2,1},desktop.Docks[Left]!.Find(1)!.Tabs);
        Assert.Equal(2,desktop.Docks[Left].Find(1)!.Active);
        desktop.Tab(1,-1);
        Assert.Equal(1,raised);
        Assert.Equal(1,desktop.Docks[Left].Find(2)!.Active);
        desktop.Forget(1);
        Assert.False(desktop.Docks[Left].Find(2)!.HasTabs);
    }

    [Fact]
    public void StackMoveCancelsRestoresThenMergesAcrossDisplays()
    {
        desktop.Displays([Left,Right],() => []);
        Drop(1,-1190);
        Drop(2,-900);
        Drop(3,-300);
        Drop(4,600);
        var original = desktop.Docks[Left];
        Assert.True(desktop.BeginStack(1));
        Assert.Equal(Work,frames[3]);
        Assert.Equal(Right.Work,desktop.MoveStack(new(600,400),false,false,(_,_) => Assert.Fail()));
        desktop.MoveStack(default,true,false,(_,_) => Assert.Fail());
        Assert.Same(original,desktop.Docks[Left]);
        Assert.Equal(original!.Find(1)!.Area,frames[1]);
        Assert.True(desktop.BeginStack(2));
        bool merged = false;
        desktop.MoveStack(new(600,400),false,true,(_,_) => merged = true);
        Assert.True(merged);
        Assert.Equal(new nint[]{4,1,2},desktop.Docks[Right]!.Find(1)!.Tabs);
        Assert.Equal(2,desktop.Docks[Right]!.Find(1)!.Active);
        Assert.Equal(Work,frames[3]);
    }

    [Fact]
    public void DetectsExistingLayoutsOnNewScreensAndRestoresAfterReconnect()
    {
        frames[1] = Right.Work;
        frames[2] = Right.Work;
        desktop.Displays([Left,Right],() => [(1,frames[1]),(2,frames[2])]);
        Assert.Equal(1,desktop.Docks[Right]!.Find(2)!.Active);
        desktop.Displays([Left],() => []);
        Assert.True(desktop.Docks.Contains(1));
        Assert.Null(desktop.Docks.Group(1));
        frames[1] = Work;
        desktop.Displays([Left,Right],() => []);
        Assert.Equal(Right.Work,frames[1]);
        Assert.Null(desktop.Docks[Left]);
    }

    [Fact]
    public void AClickAndADropOutsideKnownDisplaysLeaveTheDockAlone()
    {
        Drop(1,-600);
        desktop.Begin(1,Work);
        desktop.Track(Work,new(-1190,400),true,true);
        desktop.Begin(2,new(0,0,500,500));
        Assert.Null(desktop.Track(new(150,0,500,500),new(300,400),true,false));
        Assert.Equal(Work,desktop.Docks[Left]!.Find(1)!.Area);
    }
}

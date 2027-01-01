using System.Collections.Generic;
using System.Drawing;
using DockWM.Core;
using Xunit;

public class DesktopTests : IWindowSystem
{
    static readonly Rectangle Work = new(-1200, 25, 1200, 800);
    readonly Dictionary<nint, Rectangle> frames = new();
    readonly Desktop desktop;
    nint raised;
    int delayWrites, writes;
    static readonly Display Left = new("A","Left",Work,96);
    static readonly Display Right = new("B","Right",new(0,0,1200,800),192);
    public DesktopTests()
    {
        desktop = new(this);
        desktop.Displays([Left]);
    }

    Rectangle? IWindowSystem.Frame(nint id) => frames[id];
    nint hidden, minimized, maximized;
    (nint, Rectangle)[] candidates = [];
    int scans;
    IEnumerable<(nint Handle, Rectangle Frame)> IWindowSystem.Scan()
    {
        scans++;
        return candidates;
    }
    void IWindowSystem.Restore(nint id) { Assert.Equal(minimized,id); minimized = 0; }
    bool IWindowSystem.Maximized(nint id) => id == maximized;
    bool IWindowSystem.Available(nint id) => id != hidden;
    bool IWindowSystem.Minimized(nint id) => id == minimized;
    bool IWindowSystem.Place(nint id, Rectangle frame)
    {
        writes++;
        if (writes <= delayWrites || frame.Width < 320) return false;
        frames[id] = frame;
        return true;
    }
    void IWindowSystem.Raise(nint id) => raised = id;

    void Drop(nint id, int x, int y = 400)
    {
        desktop.Begin(id, new(10,10,500,500));
        frames[id] = new(x,y,500,500);
        desktop.Track(frames[id], new(x,y), true, true, 0);
        desktop.VerifyDrop(40);
        desktop.VerifyDrop(350);
    }

    [Fact]
    public void SampledDragUsesShiftAndCursorAtNativeRelease()
    {
        Rectangle preview = default;
        var center = new Point(-600,425);
        frames[1] = new(0,0,500,500);
        desktop.PollPointer(true,false,new(-800,100),0,_=>1,r=>preview=r);
        frames[1] = new(-900,200,500,500);
        desktop.PollPointer(true,true,center,10,_=>1,r=>preview=r);
        Assert.Equal(Work,preview);
        desktop.MouseUp(true,center);
        desktop.PollPointer(false,false,new(300,400),15,_=>1,r=>preview=r);
        desktop.VerifyDrop(55);
        Assert.Equal(Work,desktop.Docks[Left]!.Find(1)!.Area);
        Assert.False(desktop.PointerDown);
    }
    [Fact]
    public void RestoredFloatingWindowCanStillFillTheDesktopDuringTheSameDrag()
    {
        desktop.Begin(1,Work);
        var center = new Point(-600,425);
        var restored = new Rectangle(-900,300,600,400);
        desktop.Track(restored,center,true,false);
        frames[1] = restored with { X = -850 };
        Assert.Equal(Work,desktop.Track(frames[1],center,true,false));
        desktop.Track(frames[1],center,true,true,0);
        desktop.VerifyDrop(40);
        Assert.Equal(Work,desktop.Docks[Left]!.Find(1)!.Area);
    }

    [Fact]
    public void DraggingAMaximizedDockRestoresTheWholeDesktopTarget()
    {
        desktop.Docks.Set(Left,new Pane(Work,[1],1));
        desktop.Begin(1,Work,maximized:true);
        frames[1] = new(-900,300,600,400);
        var center = new Point(-600,425);
        Assert.Equal(Work,desktop.Track(frames[1],center,true,false));
        Assert.Null(desktop.Docks[Left]);
        desktop.Track(frames[1],center,true,true,0);
        desktop.VerifyDrop(40);
        Assert.Equal(Work,frames[1]);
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
        desktop.MoveTab(2,0);
        Assert.Equal(new nint[]{2,1},desktop.Docks[Left]!.Find(1)!.Tabs);
        Assert.Equal(2,desktop.Docks[Left].Find(1)!.Active);
        desktop.SelectTab(1,true);
        Assert.Equal(1,raised);
        Assert.Equal(1,desktop.Docks[Left].Find(2)!.Active);
        desktop.Forget(1);
        Assert.False(desktop.Docks[Left].Find(2)!.HasTabs);
    }

    [Fact]
    public void TabClickRestoresAndPlacesBeforeRaisingWhileFocusNeverRaises()
    {
        Drop(1,-600);
        Drop(2,-600);
        minimized = 1;
        frames[1] = Rectangle.Inflate(Work,-50,-50);
        Assert.True(desktop.SelectTab(1,true));
        Assert.Equal(0,minimized);
        Assert.Equal(Work,frames[1]);
        Assert.Equal(1,raised);
        Assert.True(desktop.FocusChanged(2,0));
        Assert.Equal(2,desktop.Docks[Left]!.Find(1)!.Active);
        Assert.Equal(1,raised);
        hidden = 1;
        Assert.False(desktop.SelectTab(1,true));
        Assert.Equal(2,desktop.Docks[Left]!.Find(1)!.Active);
    }

    [Fact]
    public void FocusRepairsOnlyAnIdleNormalWindow()
    {
        Drop(1,-600);
        var smaller = frames[1] = Rectangle.Inflate(Work,-50,-50);
        desktop.FocusChanged(1,1);
        Assert.Equal(smaller,frames[1]);
        maximized = 1;
        desktop.FocusChanged(1,0);
        Assert.Equal(smaller,frames[1]);
        maximized = 0;
        desktop.FocusChanged(1,0);
        Assert.Equal(Work,frames[1]);
    }

    [Fact]
    public void StartingAStackFinishesThePendingTabWithoutRaisingIt()
    {
        Drop(1,-600);
        desktop.Begin(2,new(10,10,500,500));
        frames[2] = new(-600,400,500,500);
        desktop.Track(frames[2],new(-600,400),true,true,0);
        Assert.True(desktop.Settling);
        Assert.True(desktop.BeginStack(1));
        Assert.False(desktop.Settling);
        Assert.Equal(1,raised);
        Assert.False(desktop.FocusChanged(1,0));
    }

    [Fact]
    public void StackMoveCancelsRestoresThenMergesAcrossDisplays()
    {
        desktop.Displays([Left,Right]);
        Drop(1,-1190);
        Drop(2,-900);
        Drop(3,-300);
        Drop(4,600);
        var original = desktop.Docks[Left];
        Assert.True(desktop.BeginStack(1));
        Assert.Equal(Work,frames[3]);
        desktop.FloatStack(new(600,400),new(50,20));
        Assert.Equal(new Point(550,380),frames[1].Location);
        Assert.Equal(frames[1],frames[2]);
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
        candidates = [(1,frames[1]),(2,frames[2])];
        desktop.Displays([Left,Right]);
        candidates = [];
        Assert.Equal(1,desktop.Docks[Right]!.Find(2)!.Active);
        desktop.Displays([Left]);
        Assert.True(desktop.Docks.Contains(1));
        Assert.Null(desktop.Docks.Group(1));
        frames[1] = Work;
        desktop.Displays([Left,Right]);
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

    [Fact]
    public void NativeReleaseCanDisplaceAnAlreadyAlignedWindow()
    {
        desktop.Begin(1,new(0,0,500,500));
        frames[1] = Work;
        desktop.Track(Work,new(-600,400),true,true,0);
        Assert.Equal(0,writes);
        frames[1] = Work with { X = -1100 };
        desktop.VerifyDrop(120);
        Assert.True(desktop.Settling);
        Assert.Equal(Work,frames[1]);
        desktop.VerifyDrop(160);
        Assert.True(desktop.Docks.Contains(1));
    }

    [Fact]
    public void ReleasingOnAnotherZoneDoesNotApplyAnUnseenPlan()
    {
        desktop.Begin(1,new(0,0,500,500));
        frames[1] = new(-900,200,500,500);
        Assert.NotNull(desktop.Track(frames[1],new(-1190,400),true,false));
        desktop.Track(frames[1],new(-600,400),true,true,0);
        Assert.False(desktop.Settling);
        Assert.Equal(0,writes);
    }

    [Fact]
    public void ChangingDpiWhileDraggingDoesNotResizeTheOldDock()
    {
        desktop.Displays([Left,Right]);
        Drop(1,-1190);
        Drop(2,-300);
        desktop.Begin(1,frames[1]);
        frames[1] = new(100,50,900,700);
        Assert.Equal(Right.Work,desktop.Track(frames[1],new(600,400),true,false));
        Assert.Equal(Work,frames[2]);
        desktop.Track(frames[1],new(600,400),true,true,0);
        desktop.VerifyDrop(40);
        Assert.Equal(1,desktop.Docks[Right]!.Find(1)!.Active);
    }

    [Fact]
    public void NewerLayoutWinsWhileNativePlacementSettles()
    {
        StartDelayedDrop();
        var replacement = new Pane(Work,[2],2);
        desktop.Docks.Set(Left,replacement);
        desktop.VerifyDrop(40);
        Assert.False(desktop.Settling);
        Assert.Same(replacement,desktop.Docks[Left]);
        Assert.Equal(0,raised);
    }

    [Fact]
    public void DropWaitsForConfirmationBeforeRaisingTheSource()
    {
        StartDelayedDrop();
        desktop.VerifyDrop(39);
        Assert.True(desktop.Settling);
        Assert.Equal(0,raised);
        desktop.VerifyDrop(40);
        Assert.False(desktop.Settling);
        Assert.Equal(1,raised);
        Assert.Equal(1,writes);
    }

    [Fact]
    public void ClosingToTrayLeavesNoGhostTabWhenTheOtherWindowsClose()
    {
        Drop(1,-1190);
        Drop(2,-300);
        Drop(3,-900);
        Drop(4,-900);
        Assert.Equal(3,desktop.Docks[Left]!.Find(1)!.Tabs.Length);
        hidden = 3;
        desktop.WindowHidden(3,0);
        desktop.Forget(4);
        Assert.False(desktop.CheckWindows(349,_ => true,0,null));
        Assert.True(desktop.CheckWindows(350,_ => true,0,null));
        Assert.False(desktop.Docks.Contains(3));
        Assert.NotEqual(Work,frames[2]);
        desktop.Forget(1);
        Assert.Equal(Work,frames[2]);
        Assert.False(desktop.CheckingWindows);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HideAloneWithoutMinimizeStartKeepsTransientTabs(bool minimize)
    {
        Drop(1,-600);
        hidden = 1;
        desktop.WindowHidden(1,0);
        if (minimize) minimized = 1;
        else hidden = 0;
        Assert.False(desktop.CheckWindows(400,_ => true,0,null));
        Assert.True(desktop.Docks.Contains(1));
        Assert.False(desktop.CheckingWindows);
    }

    [Fact]
    public void RestoredHalfDoesNotRecreateSplitButRestoredTabMatches()
    {
        Drop(1,-1190);
        Drop(2,-300);
        minimized = 1;
        desktop.Forget(1);
        Assert.Equal(Work,frames[2]);
        minimized = 0;
        desktop.WindowOpened(1,0);
        Assert.False(desktop.CheckWindows(2100,_ => true,1,null));
        Assert.False(desktop.Docks.Contains(1));
        Drop(1,-600);
        minimized = 1;
        desktop.Forget(1);
        Assert.Equal(2,desktop.Docks[Left]!.Find(2)!.Active);
        minimized = 0;
        desktop.WindowOpened(1,2200);
        Assert.True(desktop.CheckWindows(2600,_ => true,1,null));
        Assert.Equal(1,desktop.Docks[Left]!.Find(2)!.Active);
    }

    [Fact]
    public void ReopenedWindowWaitsForItsFrameAndOnlyMovesItself()
    {
        Drop(1,-600);
        frames[2] = Rectangle.Inflate(Work,-10,-10);
        desktop.WindowOpened(2,0);
        int before = writes;
        Assert.False(desktop.CheckWindows(349,_ => true,2,null));
        Assert.True(desktop.CheckWindows(350,_ => true,2,null));
        Assert.False(desktop.CheckingWindows);
        Assert.Equal(before+1,writes);
        Assert.Equal(Work,frames[2]);
        Assert.Equal(2,desktop.Docks[Left]!.Find(1)!.Active);
    }

    [Fact]
    public void OpeningCannotReplaceTheSharedTab()
    {
        Drop(1,-600);
        frames[2] = Work;
        desktop.WindowOpened(2,0);
        var shared = desktop.Docks[Left]!.Find(1)!.Id;
        Assert.False(desktop.CheckWindows(2000,_ => true,2,shared));
        Assert.False(desktop.CheckingWindows);
        Assert.False(desktop.Docks.Contains(2));
    }

    [Fact]
    public void DisplayRecoveryExcludesManualMovesAndUsesTheFirstSnapshot()
    {
        Drop(1,-600);
        int before = scans;
        desktop.BeforeDisplayChange(0);
        desktop.BeforeDisplayChange(0);
        Assert.Equal(before+1,scans);
        frames[2] = frames[3] = Work;
        desktop.Begin(2,Work);
        candidates = [(2,Work),(3,Work)];
        Assert.True(desktop.AfterDisplayChange(3,null));
        Assert.False(desktop.Docks.Contains(2));
        Assert.True(desktop.Docks.Contains(3));
    }

    [Fact]
    public void NativeTabDropUsesTheDraggedEdgeAndPreservesSelection()
    {
        desktop.Docks.Set(Left,new Pane(Work,[1,2,3],2));
        desktop.DropTab(1,151,100);
        Assert.Equal(new nint[]{2,1,3},desktop.Docks[Left]!.Find(1)!.Tabs);
        desktop.DropTab(1,155,100);
        Assert.Equal(new nint[]{2,3,1},desktop.Docks[Left]!.Find(1)!.Tabs);
        Assert.Equal(2,desktop.Docks[Left]!.Find(1)!.Active);
        Assert.Equal(0,raised);
    }

    [Fact]
    public void RetryDetectsOnlyNewScreensAndCanRepairExistingOnes()
    {
        Drop(1,-600);
        desktop.Displays([Left,Right],retry:true);
        frames[1] = Rectangle.Inflate(Work,-10,-10);
        frames[2] = Right.Work;
        candidates = [(2,Right.Work)];
        Assert.True(desktop.Displays([Left,Right],repair:true));
        Assert.Equal(Work,frames[1]);
        Assert.Equal(2,desktop.Docks[Right]!.Find(2)!.Active);
    }

    private void StartDelayedDrop()
    {
        desktop.Begin(1,new(10,10,500,500));
        frames[1] = new(-900,200,500,500);
        desktop.Track(frames[1],new(-600,400),true,true,0);
        Assert.True(desktop.Settling);
        Assert.Null(desktop.Docks[Left]);
    }

    [Fact]
    public void LateFrameCommitsWithoutRewritingOrRaisingEarly()
    {
        delayWrites = 1;
        StartDelayedDrop();
        desktop.VerifyDrop(40);
        Assert.Equal(0,raised);
        frames[1] = Work with { X = Work.X + 1 };
        desktop.VerifyDrop(80);
        Assert.Equal(1,writes);
        Assert.Equal(1,raised);
        Assert.True(desktop.Docks.Contains(1));
    }

    [Fact]
    public void NativeMoveOverridingInitialPlacementGetsOneRetry()
    {
        StartDelayedDrop();
        frames[1] = new(-900,200,500,500);
        desktop.VerifyDrop(120);
        Assert.Equal(2,writes);
        Assert.True(desktop.Settling);
        desktop.VerifyDrop(160);
        Assert.Equal(Work,frames[1]);
        Assert.Equal(1,raised);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RefusedDropStopsOnTimeoutOrNextGesture(bool interrupted)
    {
        delayWrites = 10;
        StartDelayedDrop();
        desktop.VerifyDrop(120);
        desktop.VerifyDrop(210);
        Assert.Equal(2,writes);
        desktop.VerifyDrop(interrupted ? 240 : 350,interrupted);
        Assert.False(desktop.Settling);
        Assert.Equal(3,writes);
        Assert.False(desktop.Docks.Contains(1));
        Assert.Equal(0,raised);
    }

    [Fact]
    public void DiagnosticExplainsRetryAndRollbackOfBothWindows()
    {
        var trace = new List<string>();
        var app = new Desktop(this,trace.Add);
        app.Displays([Left]);
        Drop(1,-1190);
        app.Docks.Set(Left,desktop.Docks[Left]);
        var original = frames[1];
        frames[2] = new(-1180,200,500,500);
        app.Begin(2,new(10,10,500,500));
        app.Track(frames[2],new(-1190,400),true,true,0);
        app.VerifyDrop(120);
        app.VerifyDrop(350);
        Assert.Equal(original,frames[1]);
        Assert.False(app.Docks.Contains(2));
        Assert.Contains(trace,s => s.Contains("retry=True"));
        Assert.Contains(trace,s => s.Contains("rollback"));
    }
}

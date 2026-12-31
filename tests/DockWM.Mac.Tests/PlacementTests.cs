using System.Collections.Generic;
using System.Drawing;
using DockWM.Core;
using DockWM.Mac;
using Xunit;

// Drive the same adapter policy and desktop engine with a deterministic AX clock.
public class PlacementTests : IWindowSystem
{
    static readonly Rectangle Work = new(-1200,25,1200,800);
    static readonly Rectangle Original = new(-950,80,900,620);
    static readonly Display Screen = new("A","Left",Work,200);
    readonly Desktop desktop;
    Rectangle frame = Original;
    int writes, raises;
    bool unavailable;

    public PlacementTests()
    {
        desktop = new(this);
        desktop.Displays([Screen],detect:false);
    }

    public int DropStabilityMs { get; } = new WindowOperations().DropStabilityMs;
    IEnumerable<(nint, Rectangle)> IWindowSystem.Scan() => [];
    Rectangle? IWindowSystem.Frame(nint id) => unavailable ? null : frame;
    bool IWindowSystem.Available(nint id) => true;
    bool IWindowSystem.Minimized(nint id) => false;
    void IWindowSystem.Restore(nint id) => Assert.Fail();
    void IWindowSystem.Raise(nint id) => raises++;
    bool IWindowSystem.Place(nint id, Rectangle target)
    {
        writes++;
        frame = target;
        return true;
    }

    void Drop()
    {
        desktop.Begin(1,Original with { X = Original.X-10 });
        desktop.Track(Original,new(-600,400),true,true,0);
        desktop.VerifyDrop(40);
        Assert.True(desktop.Settling);
        Assert.Equal(0,raises);
    }

    [Fact]
    public void StableDropCommitsOnceWithoutRewriting()
    {
        Drop();
        desktop.VerifyDrop(80);
        Assert.True(desktop.Settling);
        desktop.VerifyDrop(120);
        Assert.Equal(Work,desktop.Docks[Screen]!.Find(1)!.Area);
        Assert.Equal(1,writes);
        Assert.Equal(1,raises);
    }

    [Fact]
    public void NativeReleaseOverwritesFirstSuccessAndRetryMustSettleAgain()
    {
        Drop();
        frame = Original;
        desktop.VerifyDrop(120);
        Assert.Equal(2,writes);
        Assert.Equal(Work,frame);
        desktop.VerifyDrop(160);
        Assert.Equal(0,raises);
        desktop.VerifyDrop(240);
        Assert.True(desktop.Docks.Contains(1));
        Assert.Equal(1,raises);
    }

    [Fact]
    public void TemporaryReadFailureDoesNotRewriteAnAlreadyCorrectFrame()
    {
        Drop();
        unavailable = true;
        desktop.VerifyDrop(70);
        unavailable = false;
        desktop.VerifyDrop(100);
        desktop.VerifyDrop(180);
        Assert.Equal(1,writes);
        Assert.Equal(1,raises);
    }

    [Fact]
    public void PersistentMismatchRollsBackAtDeadlineWithoutRaising()
    {
        Drop();
        frame = Original;
        desktop.VerifyDrop(120);
        frame = Work with { X = -1100 };
        desktop.VerifyDrop(340);
        desktop.VerifyDrop(350);
        Assert.False(desktop.Settling);
        Assert.Equal(Original,frame);
        Assert.Equal(0,raises);
        Assert.False(desktop.Docks.Contains(1));
    }

    [Fact]
    public void PartialOrStaleFramesCannotImposeMinimumSizes()
    {
        var target = Work with { Width = 600 };
        Assert.Null(WindowOperations.ConfirmMeasurement(Original,target,null));
        Assert.Null(WindowOperations.ConfirmMeasurement(Original,target,Original));
        Assert.Null(WindowOperations.ConfirmMeasurement(Original,target,target with { Width = Original.Width }));
        Assert.Null(WindowOperations.ConfirmMeasurement(Original,target,target with { Height = 620 }));
        var clamped = target with { Width = 740 };
        Assert.Equal(clamped,WindowOperations.ConfirmMeasurement(Original,target,clamped));
        var rounded = target with { X = target.X+1 };
        Assert.Equal(rounded,WindowOperations.ConfirmMeasurement(Original,target,rounded));
    }
}

using System.Drawing;
using DockWM.Core;
using Xunit;

public class PanePickerTests
{
    readonly PanePicker picker = new();
    readonly MonitorDocks docks = new();
    readonly Display left = new("A","Left",new(-1200,25,1200,800),192);
    readonly Display right = new("B","Right",new(0,0,1200,800),96);
    readonly Point cursor = new(-700,300);
    readonly Pane stack;

    public PanePickerTests()
    {
        stack = new Pane(left.Work,[1,2],2);
        docks.Reconcile([left,right],tree => tree);
        docks.Set(left,stack);
        docks.Set(right,new Pane(right.Work,[3],3));
    }

    [Fact]
    public void HoverDoesNotShareAndClickSelectsOnlyTheActiveTab()
    {
        Assert.True(picker.Begin(docks));
        var highlight = picker.Hover(docks,cursor)?.Area;
        Assert.Equal(left.Work,highlight);
        Assert.NotNull(picker.Press(docks,cursor));
        Assert.Equal(2,picker.Release(docks,cursor)!.Active);
        Assert.False(picker.Active);
        Assert.Null(picker.Release(docks,cursor));
    }

    [Fact]
    public void NoPaneWaitsForExplicitReactivation()
    {
        docks.Set(left,null);
        docks.Set(right,null);
        Assert.False(picker.Begin(docks));
        docks.Set(left,stack);
        picker.Press(docks,cursor);
        Assert.Null(picker.Release(docks,cursor));
        Assert.True(picker.Begin(docks));
    }

    [Fact]
    public void CrossingDisplaysOrPressingOutsideCancels()
    {
        picker.Begin(docks);
        picker.Press(docks,cursor);
        Assert.Null(picker.Release(docks,new(10,30)));
        picker.Begin(docks);
        Assert.Null(picker.Press(docks,new(-2000,10)));
        Assert.Null(picker.Release(docks,cursor));
    }

    [Fact]
    public void CancellationClearsPendingClick()
    {
        picker.Begin(docks);
        picker.Press(docks,cursor);
        picker.Cancel();
        Assert.False(picker.Active);
        picker.Begin(docks);
        Assert.Null(picker.Release(docks,cursor));
    }

    [Fact]
    public void PressOutsideIsDistinctFromTheReleaseThatActivatedThePicker()
    {
        picker.Begin(docks);
        Assert.False(picker.HasPress);
        Assert.Null(picker.Press(docks,new(-2000,10)));
        Assert.True(picker.HasPress);
        Assert.Null(picker.Release(docks,cursor));
        Assert.False(picker.HasPress);
    }

    [Fact]
    public void ChangedTabOrReplacementPaneCannotBeSharedByAnEarlierClick()
    {
        picker.Begin(docks);
        picker.Press(docks,cursor);
        docks.Set(left,stack.Select(1));
        Assert.Null(picker.Release(docks,cursor));
        picker.Begin(docks);
        picker.Press(docks,cursor);
        docks.Set(left,new Pane(left.Work,[1],1));
        Assert.Null(picker.Release(docks,cursor));
    }
}

using System.Drawing;
using DockWM.Core;
using DockWM.Mac;
using Xunit;

public class MacPanePickerTests
{
    readonly PanePicker picker = new();
    readonly MonitorDocks docks = new();
    readonly Display left = new("A","Left",new(-1200,25,1200,800),192);
    readonly Display right = new("B","Right",new(0,0,1200,800),96);
    readonly Point cursor = new(-700,300);
    readonly Pane stack;

    public MacPanePickerTests()
    {
        stack = new Pane(left.Work,[1,2],2);
        docks.Reconcile([left,right],tree => tree);
        docks.Set(left,stack);
        docks.Set(right,new Pane(right.Work,[3],3));
    }

    nint At(PickPhase phase) => picker.Handle(docks,phase,cursor,out _);

    [Fact]
    public void HoverDoesNotShareAndClickSelectsOnlyTheActiveTab()
    {
        Assert.Equal(1,At(PickPhase.Begin));
        Assert.Equal(0,picker.Handle(docks,PickPhase.Hover,cursor,out var highlight));
        Assert.Equal(left.Work,highlight);
        Assert.Equal(0,At(PickPhase.Press));
        Assert.Equal(2,At(PickPhase.Release));
        Assert.False(picker.Active);
        Assert.Equal(0,At(PickPhase.Release));
    }

    [Fact]
    public void NoPaneWaitsForExplicitReactivation()
    {
        docks.Set(left,null);
        docks.Set(right,null);
        Assert.Equal(0,At(PickPhase.Begin));
        docks.Set(left,stack);
        At(PickPhase.Press);
        Assert.Equal(0,At(PickPhase.Release));
        Assert.Equal(1,At(PickPhase.Begin));
    }

    [Fact]
    public void CrossingDisplaysOrPressingOutsideCancels()
    {
        At(PickPhase.Begin);
        At(PickPhase.Press);
        Assert.Equal(0,picker.Handle(docks,PickPhase.Release,new(10,30),out _));
        At(PickPhase.Begin);
        picker.Handle(docks,PickPhase.Press,new(-2000,10),out var highlight);
        Assert.True(highlight.IsEmpty);
        Assert.Equal(0,At(PickPhase.Release));
    }

    [Fact]
    public void CancellationClearsPendingClick()
    {
        At(PickPhase.Begin);
        At(PickPhase.Press);
        At(PickPhase.Cancel);
        Assert.False(picker.Active);
        At(PickPhase.Begin);
        Assert.Equal(0,At(PickPhase.Release));
    }

    [Fact]
    public void ChangedTabOrReplacementPaneCannotBeSharedByAnEarlierClick()
    {
        At(PickPhase.Begin);
        At(PickPhase.Press);
        docks.Set(left,stack.Select(1));
        Assert.Equal(0,At(PickPhase.Release));
        At(PickPhase.Begin);
        At(PickPhase.Press);
        docks.Set(left,new Pane(left.Work,[1],1));
        Assert.Equal(0,At(PickPhase.Release));
    }
}

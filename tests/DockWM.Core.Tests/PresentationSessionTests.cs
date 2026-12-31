using System;
using System.Drawing;
using DockWM.Core;
using Xunit;

public class PresentationSessionTests
{
    static readonly Rectangle Area = new(0,0,1200,800);
    readonly PresentationSession presentation = new();
    readonly Pane stack = new(Area,[1,2],1);

    [Theory]
    [InlineData(PresentationEnd.CancelSelection)]
    [InlineData(PresentationEnd.CloseWindow)]
    public void RetiredOutputCannotBeReactivatedByLateCallbacks(PresentationEnd reason)
    {
        if (reason == PresentationEnd.CloseWindow) presentation.Start(stack.Id);
        presentation.Stop(reason);
        Assert.True(presentation.Retired);
        Assert.False(presentation.CanPick);
        presentation.Stop();
        presentation.Choose(stack,1);
        presentation.Start(stack.Id);
        Assert.Null(presentation.PanelId);
        Assert.Equal(default,presentation.Follow(stack));
        Assert.False(presentation.CanPick);
        Assert.True(new PresentationSession().CanPick);
    }

    [Fact]
    public void MenuStopReusesTheSameOutputWithoutResumingCapture()
    {
        presentation.Start(stack.Id);
        Assert.False(presentation.CanPick);
        presentation.Stop();
        Assert.True(presentation.CanPick);
        Assert.False(presentation.Retired);
        Assert.Equal(default,presentation.Follow(stack));
        presentation.Choose(stack,1);
        Assert.Equal(1,presentation.Follow(stack).Window);
    }

    [Fact]
    public void LookingUpPreviewSizeDoesNotEndSelectionButLosingThePaneDoes()
    {
        presentation.Start(stack.Id);
        Assert.Equal(default,presentation.Resolve([]));
        Assert.Equal(1,presentation.FollowAll([stack]).Window);
        Assert.Equal(default,presentation.FollowAll([]));
        Assert.Null(presentation.PanelId);
        Assert.Equal(default,presentation.FollowAll([stack]));
    }

    [Fact]
    public void DisconnectStopsOnlyTheSourceAndReconnectionDoesNotResume()
    {
        Display source = new("A","A",Area,96);
        Display other = new("B","B",Area with { X = 1200 },96);
        var docks = new MonitorDocks();
        docks.Set(source,stack);
        presentation.Start(stack.Id);
        Assert.False(presentation.StopIfDisplayMissing(docks,[source with { Dpi = 144 }]));
        Assert.True(presentation.StopIfDisplayMissing(docks,[other]));
        Assert.False(presentation.StopIfDisplayMissing(docks,[source,other]));
        Assert.Null(presentation.PanelId);
    }

    [Fact]
    public void UnrelatedMergeKeepsSelectionUntilExplicitStop()
    {
        presentation.Start(stack.Id);
        presentation.Merging(Guid.NewGuid(),Guid.NewGuid());
        Assert.Equal(stack.Id,presentation.PanelId);
        presentation.Stop();
        Assert.Equal(default,presentation.Resolve([stack]));
    }

    [Fact]
    public void FollowsOnlySelectedPaneAcrossSplitReorderSelectionAndResize()
    {
        presentation.Choose(stack,1);
        var root = stack.Insert(3,1,DockZone.Right).Insert(4,3,DockZone.Tabs);
        Assert.Equal(new PaneSource(1,new(0,0,600,800)),presentation.Follow(root));
        root = root.MoveTab(2,0).Select(4);
        Assert.Equal(1,presentation.Follow(root).Window);
        root = ScreenDock.Resize(root.Select(2),2,new(0,0,700,800));
        Assert.Equal(new PaneSource(2,new(0,0,700,800)),presentation.Follow(root));
        presentation.Choose(root,4);
        Assert.Equal(4,presentation.Follow(root).Window);
    }

    [Fact]
    public void SelectionTravelsAcrossDisplaysAndEndsWhenEitherStackMerges()
    {
        var other = new Pane(new(-1200,0,1200,800),[3,4],3);
        presentation.Choose(stack,2);
        var moved = stack.Arrange(other.Area);
        Assert.Equal(new PaneSource(1,other.Area),presentation.FollowAll([other.Arrange(Area),moved]));
        presentation.Merging(other.Id,stack.Id);
        Assert.Equal(default,presentation.FollowAll([moved]));
        presentation.Choose(other,3);
        presentation.Merging(other.Id,stack.Id);
        Assert.Equal(default,presentation.FollowAll([other]));
    }

    [Fact]
    public void LosingPaneOrStoppingDoesNotResumeWithReusedWindowOrArea()
    {
        presentation.Choose(stack,1);
        Assert.Equal(2,presentation.Follow(stack.Remove(1)).Window);
        Assert.Equal(default,presentation.Follow(new Pane(Area,[1],1)));
        Assert.Equal(default,presentation.Follow(stack));
        presentation.Choose(stack,1);
        presentation.Choose(stack,0);
        Assert.Equal(default,presentation.Follow(stack));
    }
}

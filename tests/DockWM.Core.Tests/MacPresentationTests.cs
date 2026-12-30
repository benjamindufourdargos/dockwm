using System.Drawing;
using DockWM.Core;
using DockWM.Mac;
using Xunit;

public class MacPresentationTests
{
    static readonly Rectangle Area = new(0,0,1200,800);
    readonly Presentation presentation = new();
    readonly Pane stack = new(Area,[1,2],1);

    [Fact]
    public void FollowsOnlySelectedPaneAcrossSplitReorderSelectionAndResize()
    {
        presentation.Choose(stack,1);
        var root = stack.Insert(3,1,DockZone.Right).Insert(4,3,DockZone.Tabs);
        Assert.Equal(new Source(1,new(0,0,600,800)),presentation.Follow(root));
        root = root.MoveTab(2,0).Select(4);
        Assert.Equal(1,presentation.Follow(root).Window);
        root = ScreenDock.Resize(root.Select(2),2,new(0,0,700,800));
        Assert.Equal(new Source(2,new(0,0,700,800)),presentation.Follow(root));
        presentation.Choose(root,4);
        Assert.Equal(4,presentation.Follow(root).Window);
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

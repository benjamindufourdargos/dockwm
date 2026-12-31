using System.Drawing;
using DockWM.Core;
using Xunit;

namespace DockWM.Core.Tests;

public class TabInteractionTests
{
    [Fact]
    public void HoverDelaysRevealAndHideWhileShiftRevealsImmediately()
    {
        var hover = new TabHover();
        Assert.False(hover.Show(0,false,true,false,false));
        Assert.False(hover.Show(149,false,true,false,false));
        Assert.True(hover.Show(150,false,true,false,false));
        Assert.True(hover.Show(449,true,false,false,false));
        Assert.False(hover.Show(450,true,false,false,false));
        Assert.True(hover.Show(451,false,true,false,true));
    }

    [Fact]
    public void HoldingMouseCannotExposeAHiddenBarOrHideACapturedBar()
    {
        var hover = new TabHover();
        Assert.False(hover.Show(100,false,true,true,true));
        Assert.True(hover.Show(100,true,false,true,false,captured:true));
        hover.KeepOpen(200);
        Assert.True(hover.Show(1399,true,false,false,false));
        Assert.False(hover.Show(1400,true,false,false,false));
    }

    [Fact]
    public void ShortcutStaysWithinPaneBounds()
    {
        var pane = new Rectangle(-900,20,800,400);
        Assert.False(TabHover.Hit(pane,new(-300,139),5,false));
        Assert.True(TabHover.Hit(pane,new(-300,139),5,true));
        Assert.False(TabHover.Hit(pane,new(-300,140),5,true));
        Assert.False(TabHover.Hit(pane,new(-100,30),5,true));
    }

    [Fact]
    public void VariableWidthsKeepStableThresholdsAndClampMotion()
    {
        var drag = new TabDrag([100,80,40],1,10);
        Assert.Equal(120,drag.Track(130));
        Assert.Equal(1,drag.Target);
        Assert.Equal(140,drag.Track(500));
        Assert.Equal(2,drag.Target);
        drag.Track(129);
        Assert.Equal(2,drag.Target);
        Assert.Equal(0,drag.Track(-1));
        Assert.Equal(0,drag.Target);
        Assert.Equal(1,drag.Original);
    }
}

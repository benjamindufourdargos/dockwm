using DockWM.Core;
using System.Drawing;
using Xunit;

namespace DockWM.Core.Tests;

public class ScreenDockTests
{
    static readonly Rectangle Work=new(-1601,0,1601,901);
    static PanelNode First()=>ScreenDock.Plan(null,Work,1,new(-1590,400))!;

    [Fact]
    public void FirstEdgeReservesSpaceAndNextWindowFillsIt()
    {
        var root=First();
        Assert.Equal(new Rectangle(-1601,0,800,901),root.Find(1)!.Area);
        var both=ScreenDock.Plan(root,Work,2,new(-5,5))!;
        Assert.Equal(new Rectangle(-801,0,801,901),both.Find(2)!.Area);
        Assert.Equal(root.Find(1),both.Find(1));
        Assert.Null(ScreenDock.Remove(root,1));
        Assert.Equal(Work,ScreenDock.Remove(both,2)!.Find(1)!.Area);
    }

    [Fact]
    public void CenterFillsScreenThenStacks()
    {
        var full=ScreenDock.Plan(null,Work,1,new(-800,450))!;
        var stack=ScreenDock.Plan(full,Work,2,new(-800,450))!;
        Assert.Equal(Work,stack.Find(1)!.Area);
        Assert.Equal(new nint[]{1,2},stack.Find(2)!.Tabs);
    }

    [Fact]
    public void CannotCreateSecondRootOrDuplicate()
    {
        Assert.Null(ScreenDock.Plan(First(),new(0,0,1920,1080),2,new(100,300)));
        Assert.Null(ScreenDock.Plan(First(),Work,2,new(100,300)));
        Assert.Null(ScreenDock.Plan(First(),Work,1,new(-500,300)));
    }

    [Fact]
    public void OuterFrameStaysFixedAndInnerEdgeMoves()
    {
        var root=ScreenDock.Resize(First(),1,new(-1500,100,900,400));
        Assert.Equal(Work,root.Area);
        Assert.Equal(new Rectangle(-1601,0,1001,901),root.Find(1)!.Area);
        var both=ScreenDock.Plan(root,Work,2,new(-50,800))!;
        Assert.Equal(-600,both.Find(2)!.Area.Left);
        var split=ScreenDock.Plan(both,Work,3,new(-300,895))!;
        Assert.Equal(450,split.Find(3)!.Area.Top);
        Assert.Equal(Work,split.Area);
    }
}

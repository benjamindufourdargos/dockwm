using DockWM.Core;
using System.Drawing;
using Xunit;

namespace DockWM.Core.Tests;

public class DividerTests
{
    [Fact]
    public void TabMinimumStopsOnlyTheDraggedDivider()
    {
        var tree=new Pane(new(0,0,1200,900),[1],1)
            .Insert(3,1,DockZone.Right).Insert(2,1,DockZone.Right).Insert(4,2,DockZone.Tabs);
        var next=ScreenDock.Resize(tree,3,new(500,0,700,900));
        var limits=new System.Collections.Generic.Dictionary<nint,Size> { [2]=new(250,0) };
        var fitted=WindowFit.ResolveResize(tree,next,limits)!;
        Assert.Equal(tree.Find(1)!.Area,fitted.Find(1)!.Area);
        Assert.Equal(250,fitted.Find(4)!.Content.Width);
        Assert.Equal(550,fitted.Find(3)!.Area.Left);
    }
    [Theory]
    [InlineData(DockZone.Right)]
    [InlineData(DockZone.Left)]
    [InlineData(DockZone.Bottom)]
    [InlineData(DockZone.Top)]
    public void DragFromEitherSideKeepsTheFarPaneFixed(DockZone side)
    {
        var tree=new Pane(new(-1200,40,1200,900),[1],1)
            .Insert(3,1,side).Insert(2,1,side);
        var middle=tree.Find(2)!.Content;
        var outer=tree.Find(3)!.Content;
        switch(side)
        {
            case DockZone.Right: middle.Width-=100; outer.X-=100; outer.Width+=100; break;
            case DockZone.Left: middle.X+=100; middle.Width-=100; outer.Width+=100; break;
            case DockZone.Bottom: middle.Height-=100; outer.Y-=100; outer.Height+=100; break;
            case DockZone.Top: middle.Y+=100; middle.Height-=100; outer.Height+=100; break;
        }
        foreach(var result in new[]{ScreenDock.Resize(tree,3,outer),ScreenDock.Resize(tree,2,middle)})
        {
            Assert.Equal(tree.Find(1)!.Area,result.Find(1)!.Area);
            Assert.Equal(middle,result.Find(2)!.Content);
            Assert.Equal(outer,result.Find(3)!.Content);
        }
    }
}

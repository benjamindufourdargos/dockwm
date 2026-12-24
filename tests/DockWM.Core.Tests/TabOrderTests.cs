using DockWM.Core;
using Xunit;

namespace DockWM.Core.Tests;

public class TabOrderTests
{
    static PanelNode Layout()=>new Pane(new(0,0,1200,600),[1,2,3],2).Insert(4,1,DockZone.Right);

    [Theory]
    [InlineData(1,2,2,3,1)]
    [InlineData(3,0,3,1,2)]
    [InlineData(2,0,2,1,3)]
    public void MovePreservesFocusAndLayout(int id,int target,int first,int second,int last)
    {
        var before=Layout();
        var after=before.MoveTab(id,target);
        Assert.Equal(new nint[]{first,second,last},after.Find(id)!.Tabs);
        Assert.Equal(new nint[]{1,2,3},before.Find(id)!.Tabs);
        Assert.Equal(2,after.Find(id)!.Active);
        Assert.Equal(before.Find(1)!.Content,after.Find(1)!.Content);
        Assert.Same(before.Find(4),after.Find(4));
    }

    [Fact]
    public void IgnoreInvalidAndSamePosition()
    {
        var t=Layout();
        Assert.Same(t,t.MoveTab(2,-1));
        Assert.Same(t,t.MoveTab(2,3));
        Assert.Same(t,t.MoveTab(2,1));
        Assert.Same(t,t.MoveTab(99,0));
    }
}

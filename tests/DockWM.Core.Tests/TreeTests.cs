using DockWM.Core;
using System.Drawing;
using Xunit;

namespace DockWM.Core.Tests;

public class TreeTests
{
    static readonly Rectangle Area=new(-1000,20,1001,801);
    static PanelNode Layout()=>new Pane(Area,[1],1)
        .Insert(2,1,DockZone.Left).Insert(3,1,DockZone.Bottom).Insert(4,3,DockZone.Tabs);

    [Fact]
    public void PresentationFollowsOnlyTheSelectedPane()
    {
        var t=Layout();
        var id=t.Find(4)!.Id;
        t=t.Select(3).MoveTab(3,1).Insert(5,3,DockZone.Tabs).Insert(6,5,DockZone.Top);
        Assert.Equal(id,t.Find(5)!.Id);
        Assert.NotEqual(id,t.Find(6)!.Id);
        t=t.Remove(5)!.Remove(4)!;
        Assert.Equal(id,t.Find(3)!.Id);
        t=t.Remove(3)!;
        Assert.DoesNotContain(t.Leaves,p=>p.Id==id);
    }

    [Fact]
    public void TabsUseTheFullPaneEvenAtMinimumHeight()
    {
        var area=new Rectangle(-250,-300,250,1);
        var stack=new Pane(area,[1],1).Insert(2,1,DockZone.Tabs);
        Assert.True(stack.Fits);
        Assert.Equal(area,stack.Find(2)!.Content);
        Assert.Equal(area,stack.Select(1).Find(1)!.Content);
    }

    [Fact]
    public void ResizeNestedStack()
    {
        var tree=Layout();
        var changed=tree.Resize(4,Rectangle.FromLTRB(-600,370,1,821));
        Assert.Equal(Area,changed.Area);
        Assert.Equal(new Rectangle(-1000,20,400,801),changed.Find(2)!.Area);
        Assert.Equal(new Rectangle(-600,20,601,350),changed.Find(1)!.Area);
        Assert.Equal(changed.Find(3),changed.Find(4));
        Assert.Equal(4,changed.Find(3)!.Active);
    }

    [Fact]
    public void RestoreRemainingTabAndCollapseBranch()
    {
        var t=Layout().Select(3);
        Assert.Equal(3,t.Find(4)!.Active);
        t=t.Remove(3)!;
        Assert.False(t.Find(4)!.HasTabs);
        t=t.Remove(4)!;
        Assert.Equal(Area.Height,t.Find(1)!.Area.Height);
        Assert.Equal(Area,t.Remove(2)!.Find(1)!.Content);
    }

    [Fact]
    public void MultipleTabsAndGroups()
    {
        var t=Layout().Insert(5,3,DockZone.Tabs).Insert(6,2,DockZone.Tabs);
        Assert.Equal(3,t.Find(3)!.Tabs.Length);
        Assert.Equal(2,t.Find(2)!.Tabs.Length);
        Assert.Equal(6,t.Select(4).Find(2)!.Active);
        Assert.Throws<System.ArgumentException>(()=>t.Insert(3,1,DockZone.Top));
    }

    [Fact]
    public void SmallPanesAllowedButContentMustStayPositive()
    {
        PanelNode t=new Pane(new(0,0,300,200),[1],1);
        Assert.True(t.Insert(2,1,DockZone.Left).Fits);
        Assert.True(t.Insert(2,1,DockZone.Top).Insert(3,2,DockZone.Tabs).Fits);
        t=t.Arrange(new Rectangle(0,0,1,1));
        Assert.False(t.Insert(2,1,DockZone.Left).Fits);
        Assert.False(t.Insert(2,1,DockZone.Top).Insert(3,2,DockZone.Tabs).Fits);
    }
}

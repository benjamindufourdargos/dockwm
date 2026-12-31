using System.Collections.Generic;
using System.Drawing;
using DockWM.Core;
using Xunit;

namespace DockWM.Core.Tests;

public class WindowFitTests
{
    [Fact]
    public void PlacementRechecksNeighborsAfterMeasuringAnEnforcedMinimum()
    {
        var tree = new Pane(new(0,0,1200,800),[1],1).Insert(2,1,DockZone.Right);
        var actual = new Dictionary<nint,Rectangle>();
        var placed = WindowFit.Place(tree,null,0,null,(id,target,wait) =>
        {
            if (id == 1 && target.Width < 700) target.Width = 700;
            actual[id] = target;
            return target;
        });
        Assert.Equal(new Rectangle(0,0,700,800),actual[1]);
        Assert.Equal(new Rectangle(700,0,500,800),actual[2]);
        Assert.Equal(actual[2],placed!.Find(2)!.Area);
    }

    [Fact]
    public void AWindowThatAlwaysMovesItselfCannotCauseAnInfiniteLoop()
    {
        var pane = new Pane(new(0,0,800,400),[1],1);
        int writes = 0;
        var placed = WindowFit.Place(pane,null,0,null,(id,target,wait) =>
        {
            writes++;
            return target with { X = 100 };
        });
        Assert.Null(placed);
        Assert.Equal(4,writes);
    }

    static PanelNode Tree()=>new Pane(new(-800,0,800,400),[1],1)
        .Insert(2,1,DockZone.Right).Insert(3,2,DockZone.Bottom).Insert(4,3,DockZone.Tabs);

    [Fact]
    public void LargerTabShiftsBothDividers()
    {
        var result=WindowFit.Resolve(Tree(),new Dictionary<nint,Size>{{4,new(430,224)}});
        Assert.Equal(new Rectangle(-430,176,430,224),result!.Find(4)!.Content);
        Assert.Equal(370,result.Find(1)!.Area.Width);
        Assert.Equal(176,result.Find(2)!.Area.Height);
        Assert.Equal(Tree().Area,result.Area);
    }

    [Fact]
    public void RejectImpossibleSum()
        =>Assert.Null(WindowFit.Resolve(Tree(),new Dictionary<nint,Size>{{1,new(400,1)},{3,new(401,1)}}));

    [Fact]
    public void SmallFrameRoundingIsNotARefusal()
    {
        Assert.True(WindowFit.Close(new(1,-1,150,79),new(0,0,150,80)));
        Assert.False(WindowFit.Close(new(0,0,175,80),new(0,0,150,80)));
    }
}

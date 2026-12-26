using System.Collections.Generic;
using System.Drawing;
using DockWM.Core;
using Xunit;

namespace DockWM.Core.Tests;

public class WindowFitTests
{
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

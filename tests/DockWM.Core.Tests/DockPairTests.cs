using System.Drawing;
using DockWM.Core;
using Xunit;

namespace DockWM.Core.Tests;

public class DockPairTests
{
    [Theory]
    [InlineData(-400,200,40,0)]
    [InlineData(400,200,-40,0)]
    [InlineData(0,0,0,40)]
    [InlineData(0,600,0,-40)]
    public void BothSidesKeepAreaAndSharedEdge(int x,int y,int dx,int dy)
    {
        Rectangle area = new(-400,0,801,601);
        var pair = DockPair.Split(area,DockPreview.Compute(area,new(x,y),true)!.Value);
        Assert.Equal(area,pair.Area);
        Assert.Equal(pair,pair.Reverse().Reverse());
        var a = pair.Active;
        var changed = Rectangle.FromLTRB(a.Left+System.Math.Min(0,dx),a.Top+System.Math.Min(0,dy),
            a.Right+System.Math.Max(0,dx),a.Bottom+System.Math.Max(0,dy));
        var resized = pair.Resize(changed,new(120,80));
        Assert.Equal(changed,resized.Active);
        Assert.Equal(area,resized.Area);
        Assert.False(resized.Active.IntersectsWith(resized.Other));
        Assert.Equal(resized,pair.Reverse().Resize(resized.Other,new(120,80)).Reverse());
    }

    [Fact]
    public void OuterResizeAndMinimum()
    {
        var pair = new DockPair(new(0,0,400,300),new(400,0,400,300),DockZone.Left);
        var result = pair.Resize(new(-20,10,810,350),new(160,90));
        Assert.Equal(new Rectangle(640,10,160,350),result.Other);
        Assert.Equal(new Rectangle(-20,10,660,350),result.Active);
    }
}

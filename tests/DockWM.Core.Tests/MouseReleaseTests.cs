using System.Drawing;
using DockWM.Core;
using Xunit;

public class MouseReleaseTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EventWinsOverLaterModifierAndPointerSamples(bool shift)
    {
        var release = new MouseRelease();
        Assert.Null(release.Read(false,!shift,Point.Empty,100));
        release.Capture(shift,new(-950,50));
        Assert.Equal(new Release(shift,new(-950,50),true),release.Read(false,!shift,Point.Empty,116));
        Assert.Null(release.Read(true,true,Point.Empty,130));
    }

    [Fact]
    public void MissingEventUsesFirstButtonUpSampleOnly()
    {
        var release = new MouseRelease();
        Assert.Null(release.Read(false,false,new(-800,100),0));
        Assert.Null(release.Read(false,true,Point.Empty,16));
        Assert.Equal(new Release(false,new(-800,100),false),release.Read(false,true,Point.Empty,32));
    }
}

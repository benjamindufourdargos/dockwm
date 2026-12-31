using System.Drawing;
using DockWM.Core;
using Xunit;

public class PresentationLayoutTests
{
    readonly PresentationLayout layout = new();
    readonly Rectangle work = new(-1200,25,1200,800);
    readonly Size size = new(800,450);

    [Fact]
    public void PreviewClampsUserPositionAndRecentersAfterRestore()
    {
        Assert.Equal(new Point(-1000,375),layout.Position(work,default,size,30,false,false));
        Assert.Equal(new Point(-800,795),layout.Position(work,new(0,900),size,30,false,false));
        Assert.Equal(new Point(-1000,824),layout.Position(work,default,size,30,true,false));
        layout.Restore(100);
        Assert.Equal(new Point(-1000,200),layout.Position(work,default,size,30,false,true));
    }

    [Fact]
    public void CaptionRemainsVisibleAfterRestoreAndPointerExit()
    {
        layout.Restore(100);
        Assert.True(layout.CaptionVisible(false,1599));
        Assert.False(layout.CaptionVisible(false,1600));
        Assert.True(layout.CaptionVisible(true,2000));
        Assert.True(layout.CaptionVisible(false,2499));
        Assert.False(layout.CaptionVisible(false,2500));
    }
}

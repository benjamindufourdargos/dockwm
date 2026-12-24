using System.Drawing;
using DockWM.Core;
using Xunit;

namespace DockWM.Core.Tests;

public class DockPreviewTests
{
    private static readonly Rectangle Target = new(-101, 10, 101, 81);

    [Theory]
    [InlineData(-50, 50, DockZone.Tabs, -101, 10, 101, 81)]
    [InlineData(-101, 50, DockZone.Left, -101, 10, 50, 81)]
    [InlineData(-1, 50, DockZone.Right, -51, 10, 51, 81)]
    [InlineData(-50, 10, DockZone.Top, -101, 10, 101, 40)]
    [InlineData(-50, 90, DockZone.Bottom, -101, 50, 101, 41)]
    public void PreviewMatchesZone(int x, int y, DockZone zone, int left, int top, int width, int height)
        => Assert.Equal(new DockPreview(zone, new Rectangle(left, top, width, height)),
            DockPreview.Compute(Target, new Point(x, y), true));

    [Theory]
    [InlineData(-50, 50, false)]
    [InlineData(0, 50, true)]
    [InlineData(-50, 91, true)]
    public void NoPreview(int x, int y, bool shift)
        => Assert.Null(DockPreview.Compute(Target, new Point(x, y), shift));
}

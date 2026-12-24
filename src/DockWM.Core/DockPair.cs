using System.Drawing;

namespace DockWM.Core;

// From the perspective of the window being manipulated.
public readonly record struct DockPair(Rectangle Active, Rectangle Other, DockZone Side)
{
    public Rectangle Area => Rectangle.Union(Active, Other);

    public DockPair Reverse() => new(Other, Active, Side switch
    {
        DockZone.Left => DockZone.Right, DockZone.Right => DockZone.Left,
        DockZone.Top => DockZone.Bottom, DockZone.Bottom => DockZone.Top,
        _ => throw new InvalidOperationException()
    });

    public static DockPair Split(Rectangle area, DockPreview preview)
    {
        var a = preview.Bounds;
        var b = preview.Zone switch
        {
            DockZone.Left => Rectangle.FromLTRB(a.Right, area.Top, area.Right, area.Bottom),
            DockZone.Right => Rectangle.FromLTRB(area.Left, area.Top, a.Left, area.Bottom),
            DockZone.Top => Rectangle.FromLTRB(area.Left, a.Bottom, area.Right, area.Bottom),
            DockZone.Bottom => Rectangle.FromLTRB(area.Left, area.Top, area.Right, a.Top),
            _ => throw new ArgumentException("Expected an edge", nameof(preview))
        };
        return new(a, b, preview.Zone);
    }

    // Keep the opposite outer edge fixed. A perpendicular change affects both windows.
    public DockPair Resize(Rectangle a, Size minimum)
    {
        var b = Other;
        switch (Side)
        {
            case DockZone.Left:
                a.Width = Math.Min(a.Width, b.Right - minimum.Width - a.Left);
                b = Rectangle.FromLTRB(a.Right, a.Top, b.Right, a.Bottom);
                break;
            case DockZone.Right:
                a = Rectangle.FromLTRB(Math.Max(a.Left,b.Left+minimum.Width),a.Top,a.Right,a.Bottom);
                b = Rectangle.FromLTRB(b.Left,a.Top,a.Left,a.Bottom);
                break;
            case DockZone.Top:
                a.Height = Math.Min(a.Height, b.Bottom - minimum.Height - a.Top);
                b = Rectangle.FromLTRB(a.Left,a.Bottom,a.Right,b.Bottom);
                break;
            case DockZone.Bottom:
                a = Rectangle.FromLTRB(a.Left,Math.Max(a.Top,b.Top+minimum.Height),a.Right,a.Bottom);
                b = Rectangle.FromLTRB(a.Left,b.Top,a.Right,a.Top);
                break;
        }
        return a.Width < minimum.Width || a.Height < minimum.Height ? this : new(a,b,Side);
    }
}

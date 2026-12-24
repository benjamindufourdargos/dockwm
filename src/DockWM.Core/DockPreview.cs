using System.Drawing;

namespace DockWM.Core;

public enum DockZone { Tabs, Left, Right, Top, Bottom }

public readonly record struct DockPreview(DockZone Zone, Rectangle Bounds)
{
    public static DockPreview? Compute(Rectangle target, Point cursor, bool shiftPressed)
    {
        if (!shiftPressed || !target.Contains(cursor)) return null;

        // Distances relatives aux bords, pour conserver les diagonales sur écran large.
        double x = (cursor.X - target.Left + 0.5) / target.Width;
        double y = (cursor.Y - target.Top + 0.5) / target.Height;
        double dx = Math.Min(x, 1 - x);
        double dy = Math.Min(y, 1 - y);
        if (Math.Min(dx, dy) >= 0.25) return new(DockZone.Tabs, target);

        int w = target.Width / 2, h = target.Height / 2;
        if (dx <= dy)
            return x < 0.5
                ? new(DockZone.Left, target with { Width = w })
                : new(DockZone.Right, target with { X = target.X + w, Width = target.Width - w });
        return y < 0.5
            ? new(DockZone.Top, target with { Height = h })
            : new(DockZone.Bottom, target with { Y = target.Y + h, Height = target.Height - h });
    }
}

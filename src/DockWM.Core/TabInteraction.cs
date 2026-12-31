using System.Drawing;

namespace DockWM.Core;

// Times use a monotonic millisecond clock supplied by the UI.
public sealed class TabHover
{
    long? revealAt;
    long hideAt;
    Guid? candidate;

    public Pane? At(MonitorDocks docks, Point cursor, long now, Guid? shown, bool shift, int openHeight)
    {
        var pane = docks.OccupiedPaneAt(cursor);
        if (pane is not { HasTabs: true }) pane = null;
        if (candidate != pane?.Id) Reset();
        candidate = pane?.Id;
        bool visible = shown != null && shown == candidate;
        bool over = pane != null && Hit(pane.Area,cursor,visible ? openHeight : 5,shift);
        return Show(now,visible,over,false,shift) ? pane : null;
    }

    public static bool Hit(Rectangle pane, Point cursor, int height, bool shortcut) =>
        pane.Contains(cursor) && cursor.Y - pane.Top < (shortcut ? Math.Max(120,height) : height);

    public void Reset() { revealAt = null; hideAt = 0; }

    public void KeepOpen(long now)
    {
        revealAt = null;
        hideAt = now + 1200;
    }

    public bool Show(long now, bool visible, bool over, bool buttonDown, bool shortcut, bool captured = false)
    {
        if (captured || (visible && over))
        {
            hideAt = now + 300;
            return visible;
        }
        if (!over || buttonDown)
        {
            revealAt = null;
            return visible && now < hideAt;
        }
        revealAt ??= now + 150;
        if (!shortcut && now < revealAt) return false;
        revealAt = null;
        hideAt = now + 300;
        return true;
    }
}

// Measure once, excluding the moving tab. Reordering cannot move the thresholds
// under a stationary cursor, even when individual tab widths differ.
public sealed class TabDrag
{
    readonly double[] slots;
    readonly double grabOffset;

    public TabDrag(IEnumerable<double> widths, int original, double grabOffset)
    {
        this.grabOffset = grabOffset;
        Original = Target = original;
        var positions = new List<double> { 0 };
        int index = 0;
        foreach (var width in widths)
            if (index++ != original) positions.Add(positions[^1] + width);
        if (original < 0 || original >= index) throw new ArgumentOutOfRangeException(nameof(original));
        slots = positions.ToArray();
    }

    public int Original { get; }
    public int Target { get; private set; }

    public double Track(double pointer)
    {
        double left = Math.Clamp(pointer - grabOffset,0,slots[^1]);
        // Keep a two-unit dead zone on either side of each midpoint.
        while (Target + 1 < slots.Length && left > (slots[Target] + slots[Target+1])/2 + 2) Target++;
        while (Target > 0 && left < (slots[Target-1] + slots[Target])/2 - 2) Target--;
        return left;
    }
}

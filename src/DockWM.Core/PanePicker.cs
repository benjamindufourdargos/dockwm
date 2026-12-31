using System.Drawing;

namespace DockWM.Core;

public sealed class PanePicker
{
    (Guid Pane, nint Window)? pressed;
    Pane? hovered;
    long releaseDeadline;
    public bool WaitingForRelease { get; private set; }
    public bool Active { get; private set; }
    public bool HasPress { get; private set; }

    public bool Begin(MonitorDocks docks)
    {
        Cancel();
        Active = docks.HasOccupiedPanes;
        return Active;
    }

    public Pane? Hover(MonitorDocks docks, Point cursor) =>
        hovered = Active ? docks.OccupiedPaneAt(cursor) : null;

    public Pane? Press(MonitorDocks docks, Point cursor)
    {
        var pane = Hover(docks, cursor);
        HasPress = Active;
        pressed = pane == null ? null : (pane.Id, pane.Active);
        return pane;
    }

    public bool Matches(Pane? pane) =>
        pane != null && pressed is {} down && down.Pane == pane.Id && down.Window == pane.Active;

    public Pane? Release(MonitorDocks docks, Point cursor)
    {
        var pane = Hover(docks, cursor);
        var selected = Matches(pane) ? pane : null;
        Cancel();
        return selected;
    }

    // Focus can leave before the native mouse-down event arrives. Accept only
    // the same highlighted pane and tab, with the physical button still held.
    public bool HoldClick(MonitorDocks docks, Point cursor, bool held, long now)
    {
        if (!Active || !held || hovered == null) return false;
        var current = docks.OccupiedPaneAt(cursor);
        if (current?.Id != hovered.Id || current.Active != hovered.Active ||
            (HasPress && !Matches(current))) return false;
        if (!HasPress) Press(docks,cursor);
        WaitingForRelease = true;
        releaseDeadline = now + 2000;
        return true;
    }

    public bool CheckRelease(MonitorDocks docks, Point cursor, bool held, bool cancel, long now, out Pane? result)
    {
        result = null;
        if (!WaitingForRelease) return false;
        if (cancel || now >= releaseDeadline || !Matches(Hover(docks,cursor)))
        {
            Cancel();
            return true;
        }
        if (held) return false;
        result = Release(docks,cursor);
        return true;
    }

    public void Cancel()
    {
        Active = HasPress = WaitingForRelease = false;
        hovered = null;
        pressed = null;
    }
}

using System.Drawing;

namespace DockWM.Core;

public sealed class PanePicker
{
    (Guid Pane, nint Window)? pressed;
    public bool Active { get; private set; }
    public bool HasPress { get; private set; }

    public bool Begin(MonitorDocks docks)
    {
        Cancel();
        Active = docks.HasOccupiedPanes;
        return Active;
    }

    public Pane? Hover(MonitorDocks docks, Point cursor) =>
        Active ? docks.OccupiedPaneAt(cursor) : null;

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

    public void Cancel()
    {
        Active = HasPress = false;
        pressed = null;
    }
}

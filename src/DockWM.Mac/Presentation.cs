using System.Drawing;
using DockWM.Core;

namespace DockWM.Mac;

internal readonly record struct Source(nint Window, Rectangle Area);

internal sealed class Presentation
{
    private Guid? selected;
    internal void Choose(PanelNode? root, nint id) =>
        selected = id == 0 ? null : root?.Find(id)?.Id;

    internal void Merging(Guid from, Guid into)
    {
        if (selected == from || selected == into) selected = null;
    }

    internal Source FollowAll(IEnumerable<PanelNode> trees) =>
        Follow(trees.FirstOrDefault(t => t.Leaves.Any(p => p.Id == selected)));

    internal Source Follow(PanelNode? root)
    {
        if (selected == null) return default;
        var pane = root?.Leaves.FirstOrDefault(p => p.Id == selected);
        if (pane == null || pane.Active == 0 || !pane.Tabs.Contains(pane.Active))
        {
            selected = null;
            return default;
        }
        return new(pane.Active, pane.Area);
    }
}


internal enum PickPhase { Begin, Hover, Press, Release, Cancel }

internal sealed class PanePicker
{
    private (Guid Pane, nint Window)? pressed;
    internal bool Active { get; private set; }

    internal nint Handle(MonitorDocks docks, PickPhase phase, Point cursor, out Rectangle highlight)
    {
        highlight = Rectangle.Empty;
        if (phase == PickPhase.Begin)
        {
            pressed = null;
            Active = docks.Active.Any(tree => tree.Leaves.Any(p => p.Active != 0));
            return Active ? 1 : 0;
        }
        if (!Active) return 0;
        var pane = docks.OccupiedPaneAt(cursor);
        if (phase is PickPhase.Hover or PickPhase.Press)
        {
            if (phase == PickPhase.Press)
                pressed = pane == null ? null : (pane.Id,pane.Active);
            if (pane != null) highlight = pane.Area;
            return 0;
        }
        Active = false;
        bool confirmed = phase == PickPhase.Release && pane != null &&
            pressed is {} down && down.Pane == pane.Id && down.Window == pane.Active;
        pressed = null;
        return confirmed ? pane!.Active : 0;
    }
}

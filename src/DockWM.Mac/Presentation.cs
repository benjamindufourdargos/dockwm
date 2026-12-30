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

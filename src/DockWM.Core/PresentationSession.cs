using System.Drawing;

namespace DockWM.Core;

public readonly record struct PaneSource(nint Window, Rectangle Area);

public sealed class PresentationSession
{
    public Guid? PanelId { get; private set; }

    public void Start(Guid pane) => PanelId = pane;
    public void Stop() => PanelId = null;

    public void Choose(PanelNode? root, nint window) =>
        PanelId = window == 0 ? null : root?.Find(window)?.Id;

    public void Merging(Guid from, Guid into)
    {
        if (PanelId == from || PanelId == into) Stop();
    }

    public PaneSource Resolve(IEnumerable<PanelNode> trees)
    {
        if (PanelId == null) return default;
        var pane = trees.SelectMany(tree => tree.Leaves).FirstOrDefault(p => p.Id == PanelId);
        return pane != null && pane.Active != 0 && pane.Tabs.Contains(pane.Active)
            ? new(pane.Active, pane.Area) : default;
    }

    // Only a committed layout change can end a session. Preview sizing is read-only.
    public PaneSource FollowAll(IEnumerable<PanelNode> trees)
    {
        var source = Resolve(trees);
        if (source.Window == 0) Stop();
        return source;
    }

    public PaneSource Follow(PanelNode? root) => FollowAll(root == null ? [] : [root]);
}

using System.Drawing;

namespace DockWM.Core;

public readonly record struct PaneSource(nint Window, Rectangle Area);

// Values are also passed by the AppKit bridge (Bridge.h).
public enum PresentationEnd { Stop = 0, CancelSelection = 1, CloseWindow = 2 }

public sealed class PresentationSession
{
    public Guid? PanelId { get; private set; }
    public bool Retired { get; private set; }
    public bool CanPick => !Retired && PanelId == null;

    public void Start(Guid pane)
    {
        if (!Retired) PanelId = pane;
    }

    // One session per native output. A late focus event or capture callback
    // must never reactivate a target that a meeting may still be sharing.
    public void Stop(PresentationEnd reason = PresentationEnd.Stop)
    {
        PanelId = null;
        if (reason is PresentationEnd.CancelSelection or PresentationEnd.CloseWindow) Retired = true;
    }

    // Check the new display list before the OS can move the source to another screen.
    public bool StopIfDisplayMissing(MonitorDocks docks, IEnumerable<Display> screens)
    {
        if (PanelId == null || screens.Any(s => docks[s]?.Leaves.Any(p => p.Id == PanelId) == true))
            return false;
        Stop();
        return true;
    }

    public void Choose(PanelNode? root, nint window)
    {
        if (!Retired) PanelId = window == 0 ? null : root?.Find(window)?.Id;
    }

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

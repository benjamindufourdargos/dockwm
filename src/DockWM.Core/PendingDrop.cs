using System.Drawing;

namespace DockWM.Core;

// Native move completion can overwrite a successful placement. Both platforms
// verify the final frames before publishing a new layout or raising a tab.
internal sealed class PendingDrop(IWindowSystem windows, Display screen, PanelNode? previous,
    nint source, long start, Action<string>? log)
{
    readonly Dictionary<nint, Rectangle> before = [];
    readonly Dictionary<nint, Rectangle> targets = [];
    PanelNode? plan;
    long next = start + 40;
    bool retried;
    long? matchingSince;

    internal bool Start(PanelNode tree)
    {
        foreach (var pane in tree.Leaves)
        foreach (var id in pane.Tabs)
        {
            if (windows.Minimized(id)) continue;
            if (windows.Frame(id) is not {} frame) return false;
            before[id] = frame;
        }
        plan = WindowFit.Place(tree,previous,0,null,(id,target,wait) =>
        {
            if (!before.TryGetValue(id,out var frame)) return target;
            if (!targets.ContainsKey(id) && frame == target)
            {
                // A native release can still displace the dragged window.
                if (id == source) targets[id] = target;
                return target;
            }
            targets[id] = target;
            log?.Invoke($"place window={id} before={frame} target={target}");
            bool restore = previous is Pane global && global.Find(id) != null && tree is Branch;
            // Delayed placements are checked on the next tick.
            return windows.Measure(id,target,restore,wait) ?? target;
        });
        if (plan != null) return true;
        Rollback();
        return false;
    }

    internal bool Finish(MonitorDocks docks, long now, bool interrupted)
    {
        if (!interrupted && now < next) return false;
        if (!ReferenceEquals(docks[screen],previous) || !docks.Screens.Contains(screen))
        {
            // A newer layout or a disconnected screen takes precedence.
            return true;
        }
        bool ready = true;
        bool retry = !interrupted && !retried && now-start >= 120 && now-start < 350;
        foreach (var (id,target) in targets)
        {
            var actual = windows.Frame(id);
            if (actual is {} frame && WindowFit.Close(frame,target)) continue;
            ready = false;
            log?.Invoke($"verify +{now-start}ms window={id} actual={actual} target={target} retry={retry}");
            if (retry) windows.Place(id,target);
        }
        if (ready && windows.Frame(source) != null)
        {
            matchingSince ??= now;
            if (!interrupted && now-start < 350 && now-matchingSince.Value < windows.DropStabilityMs)
            {
                next = Math.Min(start+350,now+30);
                return false;
            }
            docks.Set(screen,plan);
            if (!interrupted)
            {
                if (windows.Minimized(source)) windows.Restore(source);
                windows.Raise(source);
            }
            log?.Invoke($"drop committed +{now-start}ms window={source}");
            return true;
        }
        matchingSince = null;
        if (!interrupted && now-start < 350)
        {
            retried |= retry;
            next = Math.Min(start+350,now+30);
            return false;
        }
        log?.Invoke($"rollback +{now-start}ms interrupted={interrupted}");
        Rollback();
        return true;
    }

    void Rollback()
    {
        foreach (var id in targets.Keys.Reverse())
            if (!windows.Place(id,before[id])) log?.Invoke($"restore unconfirmed window={id}");
    }
}

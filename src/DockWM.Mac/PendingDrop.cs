using System.Drawing;
using DockWM.Core;

namespace DockWM.Mac;

internal readonly record struct Release(bool Shift, Point Cursor, bool Native);

internal sealed class MouseRelease
{
    private Release? captured;
    private long? firstUp;

    internal void Capture(bool shift, Point cursor) => captured ??= new(shift,cursor,true);

    // Allow a late AppKit event two timer ticks before falling back to polling.
    internal Release? Read(bool down, bool shift, Point cursor, long now)
    {
        if (captured is { } result)
        {
            Reset();
            return result;
        }
        if (down && firstUp == null) return null;
        if (firstUp == null)
        {
            firstUp = now;
            fallback = new(shift,cursor,false);
        }
        if (!down && now - firstUp < 32) return null;
        Reset();
        return fallback;
    }

    private Release fallback;
    internal void Reset() { captured = null; firstUp = null; }
}

internal sealed class PendingDrop(IWindows windows, Display screen, PanelNode plan,
    nint source, long start, Action<string>? log)
{
    private readonly List<(nint Id, Rectangle Before, Rectangle Target)> changes = [];
    private long next = start + 40;
    private bool retried;

    internal bool Start()
    {
        // Snapshot the whole transaction before changing any neighbor.
        foreach (var pane in plan.Leaves)
        foreach (var id in pane.Tabs)
        {
            if (windows.Frame(id) is not {} before)
            {
                log?.Invoke($"drop aborted window={id} frame unavailable");
                return false;
            }
            if (before != pane.Area) changes.Add((id,before,pane.Area));
        }
        foreach (var change in changes)
        {
            log?.Invoke($"place window={change.Id} before={change.Before} target={change.Target}");
            windows.Place(change.Id,change.Target);
        }
        return true;
    }

    private static bool Matches(Rectangle? actual, Rectangle target) =>
        actual is {} r && Math.Abs(r.X-target.X)<=1 && Math.Abs(r.Y-target.Y)<=1 &&
        Math.Abs(r.Width-target.Width)<=1 && Math.Abs(r.Height-target.Height)<=1;

    internal bool Finish(MonitorDocks docks, long now, bool interrupted)
    {
        if (!interrupted && now < next) return false;
        bool ready = true;
        bool retry = !interrupted && !retried && now-start >= 120 && now-start < 350;
        foreach (var change in changes)
        {
            var actual = windows.Frame(change.Id);
            if (Matches(actual,change.Target)) continue;
            ready = false;
            log?.Invoke($"verify +{now-start}ms window={change.Id} actual={actual} target={change.Target} retry={retry}");
            if (retry) windows.Place(change.Id,change.Target);
        }
        if (ready)
        {
            docks.Set(screen,plan);
            if (!interrupted) windows.Raise(source);
            log?.Invoke($"drop committed +{now-start}ms window={source}");
            return true;
        }
        if (!interrupted && now-start < 350)
        {
            retried |= retry;
            next = now + 30;
            return false;
        }
        log?.Invoke($"rollback +{now-start}ms interrupted={interrupted}");
        for (int i=changes.Count-1; i>=0; i--)
        {
            var change = changes[i];
            if (!windows.Place(change.Id,change.Before))
                log?.Invoke($"restore unconfirmed window={change.Id}");
        }
        return true;
    }
}

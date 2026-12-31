using System.Drawing;

namespace DockWM.Core;

public sealed partial class Desktop
{
    readonly HashSet<string> awaitingLayout = [];

    readonly Dictionary<nint,long> opening = [];
    readonly Dictionary<nint,long> hidden = [];
    readonly HashSet<nint> movedByUser = [];
    Dictionary<nint,Rectangle>? beforeDisplayChange;

    public bool CheckingWindows => opening.Count > 0 || hidden.Count > 0;

    public void WindowHidden(nint id, long now)
    {
        if (Docks.Contains(id)) hidden.TryAdd(id,now);
    }

    public void WindowOpened(nint id, long now)
    {
        if (id != source && !movedByUser.Contains(id) && !Docks.Contains(id)) opening[id] = now;
    }

    public bool CheckWindows(long now, Func<nint,bool> eligible, nint foreground, Guid? presenting)
    {
        if (Settling || DraggingStack) return false;
        bool changed = false;
        // A transient hide during a native window transition must keep the tab.
        foreach (var (id,since) in hidden.ToArray())
        {
            if (now - since < 350) continue;
            hidden.Remove(id);
            if (!windows.Available(id) && !windows.Minimized(id)) changed |= Forget(id);
        }
        foreach (var (id,shown) in opening.ToArray())
        {
            // Some applications restore saved bounds after their first paint.
            if (now - shown < 350) continue;
            bool attached = eligible(id) && TryAttach(id,id == foreground,presenting);
            if (attached || now - shown >= 2000) opening.Remove(id);
            changed |= attached;
        }
        return changed;
    }

    public void BeforeDisplayChange(nint moving)
    {
        if (beforeDisplayChange != null) return;
        beforeDisplayChange = windows.Scan().ToDictionary(w => w.Handle,w => w.Frame);
        if (moving != 0) movedByUser.Add(moving);
    }

    public bool AfterDisplayChange(nint foreground, Guid? presenting)
    {
        if (beforeDisplayChange == null) return false;
        bool changed = false;
        foreach (var (id,frame) in windows.Scan())
            if (!beforeDisplayChange.TryGetValue(id,out var old) || frame != old)
                changed |= TryAttach(id,id == foreground,presenting);
        beforeDisplayChange = null;
        movedByUser.Clear();
        return changed;
    }

    public bool Displays(Display[] screens, bool detect = true,
        bool retry = false, bool repair = false)
    {
        if (detect)
            foreach (var screen in screens)
                if (Docks[screen] == null && !Docks.Screens.Any(old => old.Id == screen.Id))
                    awaitingLayout.Add(screen.Id);

        bool changed = !Docks.Screens.SequenceEqual(screens);
        Docks.Reconcile(screens, tree =>
        {
            changed = true;
            return RestoreLayout(tree);
        }, repair ? NeedsRepair : null, retry);

        var pending = screens.Where(s => awaitingLayout.Contains(s.Id) && Docks[s] == null).ToArray();
        if (pending.Length > 0 && detect)
        {
            Detect(pending);
            changed = true;
        }
        if (retry) awaitingLayout.IntersectWith(pending.Where(s => Docks[s] == null).Select(s => s.Id));
        else awaitingLayout.Clear();
        return changed;
    }

    bool NeedsRepair(PanelNode tree) => tree.Leaves.Any(p => p.Tabs.Any(id =>
        !windows.Minimized(id) && !windows.Maximized(id) && windows.Available(id) &&
        windows.Frame(id) != p.Content));

    public void Detect(IEnumerable<Display> screens)
    {
        var snapshot = windows.Scan().ToArray();
        foreach (var screen in screens)
        {
            if (Docks[screen] != null) continue;
            var eligible = snapshot.Where(w => !movedByUser.Contains(w.Handle) && !Docks.Contains(w.Handle) &&
                (!windows.Maximized(w.Handle) || WindowFit.Close(w.Frame,screen.Work)));
            if (LayoutDetection.Detect(screen.Work,eligible,windows.ScreenUnits(screen,12)) is {} tree)
                Docks.Set(screen,RestoreLayout(tree));
        }
    }

    public PanelNode? RestoreLayout(PanelNode tree)
    {
        PanelNode? valid = tree;
        var before = new Dictionary<nint,Rectangle>();
        foreach (var id in tree.Leaves.SelectMany(p => p.Tabs))
        {
            if (!windows.Available(id) || windows.Frame(id) is not {} frame ||
                (windows.Maximized(id) && (tree is not Pane || !WindowFit.Close(frame,tree.Area))))
                valid = valid?.Remove(id);
            else if (!windows.Minimized(id) && !windows.Maximized(id))
                before[id] = frame;
        }
        if (valid == null || !valid.Leaves.Any(p => p.Active != 0)) return null;
        var placed = FitAndPlace(valid,null);
        if (placed == null)
            foreach (var (id,frame) in before) windows.Place(id,frame);
        return placed;
    }

    // Reopening an app may move only the incoming window.
    public bool TryAttach(nint id, bool foreground, Guid? presenting)
    {
        if (movedByUser.Contains(id) || Docks.Contains(id) || windows.Frame(id) is not {} frame) return false;
        var center = new Point(frame.Left + frame.Width/2,frame.Top + frame.Height/2);
        if (Docks.At(center) is not {} screen || Docks[screen] is not {} tree) return false;
        var next = LayoutDetection.Attach(tree,id,frame,foreground,presenting);
        if (next == null) return false;
        var target = next.Find(id)!.Content;
        if (frame != target && FitAndPlace(new Pane(target,[id],id),null) == null)
        {
            windows.Place(id,frame);
            return false;
        }
        opening.Remove(id);
        Docks.Set(screen,next);
        return true;
    }
}

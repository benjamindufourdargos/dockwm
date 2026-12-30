using System.Drawing;
using DockWM.Core;

namespace DockWM.Mac;

internal interface IWindows
{
    Rectangle? Frame(nint id);
    bool Place(nint id, Rectangle frame);
    void Raise(nint id);
}

internal sealed class Desktop(IWindows windows, Action<string>? log = null)
{
    internal MonitorDocks Docks { get; } = new();
    private PaneMove? stack;
    internal bool DraggingStack => stack != null;

    internal void Displays(Display[] screens, Func<IEnumerable<(nint Handle, Rectangle Frame)>> scan)
    {
        var fresh = screens.Where(s => Docks[s] == null &&
            !Docks.Screens.Any(old => old.Id == s.Id)).ToArray();
        Docks.Reconcile(screens, tree => Apply(tree) ? tree : null);
        if (fresh.Length == 0) return;
        var candidates = scan().ToArray();
        foreach (var screen in fresh)
        {
            var layout = LayoutDetection.Detect(screen.Work,
                candidates.Where(w => !Docks.Contains(w.Handle)), 12);
            if (layout != null && Apply(layout)) Docks.Set(screen,layout);
        }
    }

    internal bool BeginStack(nint id)
    {
        var move = PaneMove.Begin(Docks,id);
        if (move == null || !Apply(move.Remaining)) return false;
        stack = move;
        return true;
    }

    internal Rectangle? MoveStack(Point cursor, bool cancel, bool release, Action<Guid,Guid> merging)
    {
        if (stack is not {} move) return null;
        var drop = cancel ? null : move.Plan(Docks,cursor);
        if (!release && !cancel)
        {
            var area = move.Stack.Area;
            area.Location = new(cursor.X - area.Width/2,cursor.Y - 15);
            Apply(move.Stack.Arrange(area));
            return drop?.Preview;
        }
        stack = null;
        if (drop == null || !Apply(drop.Destination))
        {
            if (!Apply(move.Original)) Docks.Set(move.Source,null);
            return null;
        }
        var target = drop.Destination.Find(move.Stack.Active)!;
        if (move.Stack.Id != target.Id) merging(move.Stack.Id,target.Id);
        if (drop.Target != move.Source) Docks.Set(move.Source,move.Remaining);
        Docks.Set(drop.Target,drop.Destination);
        windows.Raise(move.Stack.Active);
        return null;
    }
    private PendingDrop? pending;
    internal bool Settling => pending != null;
    internal void VerifyDrop(long now, bool interrupted = false)
    {
        if (pending?.Finish(Docks,now,interrupted) == true) pending = null;
    }

    private nint source;
    private Rectangle initial;
    private bool moving, resizing;

    internal void Begin(nint id, Rectangle frame)
    {
        source = id;
        initial = frame;
        moving = resizing = false;
    }

    internal Rectangle? Track(Rectangle frame, Point cursor, bool shift, bool released, long? now = null)
    {
        if (source == 0) return null;
        if (!moving && !resizing)
        {
            resizing = frame.Size != initial.Size;
            moving = !resizing && frame.Location != initial.Location;
            if (moving) Forget(source);
        }

        if (resizing && Docks.Group(source) is {} root)
        {
            var next = ScreenDock.Resize(root, source, frame);
            if (Apply(next, released ? 0 : source)) Docks.Replace(root,next);
            else if (released) windows.Place(source,root.Find(source)!.Area);
        }

        var screen = Docks.At(cursor);
        PanelNode? plan = moving && shift && screen != null
            ? ScreenDock.Plan(Docks[screen], screen.Work, source, cursor)
            : null;
        if (!released) return plan?.Find(source)?.Area;
        if (plan != null)
        {
            var drop = new PendingDrop(windows,screen!,plan,source,now ?? Environment.TickCount64,log);
            if (drop.Start()) pending = drop;
        }
        else if (moving) log?.Invoke($"no drop shift={shift} screen={screen?.Id} cursor={cursor}");
        source = 0;
        return null;
    }

    internal void Forget(nint id)
    {
        var next = Docks.Remove(id);
        if (next != null && !Apply(next)) Docks.Replace(next,null);
    }

    internal void Tab(nint id, int index)
    {
        if (Docks.Group(id) is not {} root) return;
        if (index >= 0) Docks.Replace(root,root.MoveTab(id,index));
        else
        {
            Docks.Replace(root,root.Select(id));
            windows.Raise(id);
        }
    }

    private bool Apply(PanelNode? next, nint skip = 0)
    {
        var undo = new Stack<(nint Id, Rectangle Frame)>();
        foreach (var pane in next?.Leaves ?? [])
        foreach (var id in pane.Tabs)
        {
            if (id == skip) continue;
            var before = windows.Frame(id);
            if (before == pane.Area) continue;
            if (before != null)
            {
                undo.Push((id, before.Value));
                if (windows.Place(id, pane.Area)) continue;
            }
            foreach (var entry in undo) windows.Place(entry.Id, entry.Frame);
            return false;
        }
        return true;
    }
}

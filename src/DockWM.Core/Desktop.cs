using System.Drawing;

namespace DockWM.Core;

public sealed partial class Desktop(IWindowSystem windows, Action<string>? log = null)
{
    public MonitorDocks Docks { get; } = new();
    public PaneMove? Stack { get; private set; }
    public bool DraggingStack => Stack != null;

    (Display Screen, PanelNode Layout, Rectangle Preview)? Plan(nint id, Point cursor)
    {
        if (Docks.Contains(id) || Docks.At(cursor) is not {} screen) return null;
        var layout = ScreenDock.Plan(Docks[screen],screen.Work,id,cursor);
        if (layout?.Find(id) is not {} pane) return null;
        return (screen,layout,pane.Area);
    }

    void StartDrop(nint id, Display screen, PanelNode layout, long now)
    {
        if (Settling || DraggingStack) return;
        var drop = new PendingDrop(windows,screen,Docks[screen],id,now,log);
        if (drop.Start(layout)) pending = drop;
    }

    private PendingDrop? pending;
    public bool Settling => pending != null;
    public void VerifyDrop(long now, bool interrupted = false)
    {
        if (pending?.Finish(Docks,now,interrupted) == true) pending = null;
    }

    private nint source;
    private Rectangle initial;
    private bool moving, resizing, startedMaximized;
    private Rectangle? preview;

    public void Begin(nint id, Rectangle frame, bool maximized = false)
    {
        if (Settling) VerifyDrop(Environment.TickCount64,true);
        opening.Remove(id);
        if (beforeDisplayChange != null) movedByUser.Add(id);
        source = id;
        initial = frame;
        startedMaximized = maximized;
        preview = null;
        moving = resizing = false;
    }

    public Rectangle? Track(Rectangle frame, Point cursor, bool shift, bool released, long? now = null)
    {
        if (source == 0) return null;
        if (!moving && !resizing)
        {
            // A title-bar drag across displays can change both dimensions at once.
            bool crossing = Docks.At(cursor) is {} targetScreen &&
                targetScreen.Work != (Docks.Group(source)?.Area ?? Docks.At(initial.Location)?.Work);
            // Dragging a maximized window restores its normal frame. A floating
            // window may also change size before its first stable move sample.
            bool restored = startedMaximized && frame.Size != initial.Size;
            resizing = !restored && frame.Size != initial.Size &&
                (!crossing || frame.Width == initial.Width || frame.Height == initial.Height);
            if (resizing && !Docks.Contains(source))
            {
                initial = frame;
                resizing = false;
            }
            moving = !resizing && (restored || frame.Location != initial.Location);
            if (moving) Forget(source);
        }

        if (resizing) Resize(source,frame,released);

        var plan = moving && shift ? Plan(source,cursor) : null;
        if (!released)
        {
            // Distinguish a cleared preview from a quick gesture first seen on release.
            preview = plan?.Preview ?? Rectangle.Empty;
            return plan?.Preview;
        }
        if (plan is {} target && (preview == null || preview == target.Preview))
            StartDrop(source,target.Screen,target.Layout,now ?? Environment.TickCount64);
        else if (moving) log?.Invoke($"no drop shift={shift} screen={Docks.At(cursor)?.Id} cursor={cursor}");
        source = 0;
        return null;
    }

    public Rectangle? MoveStack(Point cursor, bool cancel, bool release, Action<Guid,Guid> merging)
    {
        if (Stack is not {} move) return null;
        if (cancel || release)
        {
            EndStack(cancel ? null : cursor,merging);
            return null;
        }
        return FloatStack(cursor,new(move.Stack.Area.Width/2,15));
    }

    public Rectangle? FloatStack(Point cursor, Point anchor)
    {
        if (Stack is not {} move) return null;
        var area = move.Stack.Area;
        area.Location = new(cursor.X - anchor.X,cursor.Y - anchor.Y);
        Apply(move.Stack.Arrange(area), skipMaximized: true);
        return PreviewStack(cursor);
    }

    public bool Resize(nint id, Rectangle frame, bool final)
    {
        if (Docks.Group(id) is not {} root) return false;
        var next = ScreenDock.Resize(root,id,frame);
        var skip = final ? 0 : id;
        var placed = FitAndPlace(next,final ? null : root,skip,root);
        if (placed == null)
        {
            Apply(root,skip);
            return false;
        }
        Docks.Replace(root,placed);
        return true;
    }

    public bool Forget(nint id)
    {
        hidden.Remove(id);
        opening.Remove(id);
        if (!Docks.Contains(id)) return false;
        var next = Docks.Remove(id);
        if (next != null && !Apply(next)) Docks.Replace(next,null);
        return true;
    }

    public void DropTab(nint id, double left, double width)
    {
        if (width <= 0 || Docks.Group(id)?.Find(id) is not {} pane) return;
        var drag = new TabDrag(Enumerable.Repeat(width,pane.Tabs.Length),Array.IndexOf(pane.Tabs,id),0);
        drag.Track(left);
        MoveTab(id,drag.Target);
    }

    public void MoveTab(nint id, int index)
    {
        if (Docks.Group(id) is not {} root) return;
        var next = root.MoveTab(id,index);
        if (!ReferenceEquals(root,next)) Docks.Replace(root,next);
    }

    // The return value tells the UI whether to synchronize its tab strip.
    public bool FocusChanged(nint id, nint moving)
    {
        if (Settling || DraggingStack || Docks.Group(id)?.Find(id) is not {} pane) return false;
        if (pane.HasTabs) return SelectTab(id,false);
        if (id != moving && !windows.Minimized(id) && !windows.Maximized(id) &&
            windows.Frame(id) is {} frame && !WindowFit.Close(frame,pane.Content))
            windows.Place(id,pane.Content);
        return false;
    }

    public bool SelectTab(nint id, bool raise)
    {
        var root = Docks.Group(id);
        if (root?.Find(id) is not {} pane || !windows.Available(id)) return false;
        if (windows.Minimized(id)) windows.Restore(id);
        if (!windows.Maximized(id) && windows.Frame(id) is {} frame && frame != pane.Content)
            windows.Place(id,pane.Content);
        if (pane.Active != id) Docks.Replace(root,root.Select(id));
        if (raise) windows.Raise(id);
        return true;
    }

    public bool BeginStack(nint id)
    {
        if (Settling) VerifyDrop(Environment.TickCount64,true);
        if (DraggingStack || PaneMove.Begin(Docks,id) is not {} move) return false;
        Stack = move;
        if (Apply(move.Remaining)) return true;
        Stack = null;
        return false;
    }

    public Rectangle? PreviewStack(Point cursor) => Stack?.Plan(Docks,cursor)?.Preview;

    public bool EndStack(Point? cursor, Action<Guid,Guid> merging)
    {
        if (Stack is not {} move) return false;
        Stack = null;
        if (cursor is not {} point || move.Plan(Docks,point) is not {} drop)
        {
            Restore(move.Source,Docks[move.Source]);
            return false;
        }
        var placed = FitAndPlace(drop.Destination,drop.Previous);
        if (placed == null)
        {
            Restore(move.Source,move.Original);
            if (move.Source != drop.Target) Restore(drop.Target,drop.Previous);
            return false;
        }
        var target = placed.Find(move.Stack.Active)!;
        if (move.Stack.Id != target.Id) merging(move.Stack.Id,target.Id);
        if (drop.Target != move.Source) Docks.Set(move.Source,move.Remaining);
        Docks.Set(drop.Target,placed);
        if (windows.Minimized(target.Active)) windows.Restore(target.Active);
        windows.Raise(target.Active);
        return true;
    }

    void Restore(Display screen, PanelNode? layout)
    {
        if (layout != null && FitAndPlace(layout,null) == null) Docks.Set(screen,null);
    }

    public PanelNode? FitAndPlace(PanelNode tree, PanelNode? previous, nint skip = 0,
        PanelNode? resizeOrigin = null) =>
        WindowFit.Place(tree,previous,skip,resizeOrigin,(id,target,wait) =>
            windows.Minimized(id) ? target : windows.Measure(id,target,
                previous is Pane global && global.Find(id) != null && tree is Branch,wait));

    bool Apply(PanelNode? next, nint skip = 0, bool skipMaximized = false)
    {
        var undo = new Stack<(nint Id, Rectangle Frame)>();
        foreach (var pane in next?.Leaves ?? [])
        foreach (var id in pane.Tabs)
        {
            if (id == skip || windows.Minimized(id) || (skipMaximized && windows.Maximized(id))) continue;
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

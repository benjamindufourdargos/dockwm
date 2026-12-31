using System.Drawing;
using System.Runtime.InteropServices;
using DockWM.Core;

namespace DockWM.Mac;

internal sealed class Program : IWindows
{
    private const string Library = "DockMac";
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Box(int X, int Y, int Width, int Height)
    {
        public Box(Rectangle r) : this(r.X, r.Y, r.Width, r.Height) { }
        public Rectangle Rect => new(X,Y,Width,Height);
    }

    private delegate void Tick(int down, int shift, int x, int y, Box screen);
    private delegate void MouseUp(int shift, int x, int y);
    private delegate void TabAction(nint id, int index);
    private delegate void ChoosePane(nint id);
    private delegate nint Pick(PickPhase phase, int x, int y, out Box highlight);
    [DllImport(Library)] private static extern int checkPicker(Pick pick);
    [DllImport(Library)] private static extern void configureSharing(ChoosePane choose, Pick pick);
    [DllImport(Library)] private static extern void present(nint id, Box area);
    [DllImport(Library)] private static extern void testShare();
    [DllImport(Library)] private static extern void runDock(Tick tick, TabAction action, MouseUp mouseUp, int diagnostics);
    [DllImport(Library)] private static extern void checkBridge(Tick tick, TabAction action, MouseUp mouseUp);
    [DllImport(Library)] private static extern nint hit(int x, int y);
    [DllImport(Library)] private static extern int readFrame(nint id, out Box box);
    [DllImport(Library)] private static extern int place(nint id, Box box);
    [DllImport(Library)] private static extern void raiseWindow(nint id);
    [DllImport(Library)] private static extern int releaseWindow(nint id);
    [DllImport(Library)] private static extern void preview(Box box);
    [DllImport(Library)] private static extern void tabs(Box box, [In] nint[] ids, int count, nint active);

    public Rectangle? Frame(nint id) => readFrame(id, out var box) == 1 ? box.Rect : null;
    public bool Place(nint id, Rectangle frame) => place(id, new(frame)) == 1;
    public void Raise(nint id) => raiseWindow(id);

    private readonly Updates updates = new();
    private readonly Desktop desktop;
    private readonly PresentationSession presentation = new();
    private readonly PanePicker picker = new();
    private bool gripVisible;
    private delegate void DisplayFound(uint id, Box area, uint scale);
    private delegate void WindowFound(nint id, Box frame);
    private delegate void StackAction(nint id, int x, int y, int phase);
    [DllImport(Library)] private static extern void scanScreens(DisplayFound found);
    [DllImport(Library)] private static extern void scanWindows(WindowFound found);
    [DllImport(Library)] private static extern void configureStack(StackAction callback);

    private IEnumerable<(nint, Rectangle)> Scan()
    {
        var result = new List<(nint,Rectangle)>();
        scanWindows((id,box) => {
            tracked.Add(id);
            result.Add((id,box.Rect));
        });
        return result;
    }

    private void Stack(nint id, int x, int y, int phase)
    {
        if (phase == 0) desktop.VerifyDrop(Environment.TickCount64,true);
        if (phase == 0 && !desktop.BeginStack(id)) return;
        var target = desktop.MoveStack(new(x,y),phase == 3,phase == 2,presentation.Merging);
        preview(new(target ?? Rectangle.Empty));
        if (!desktop.DraggingStack)
        {
            shown = null;
            tabs(default,[],0,0);
            SyncSharing();
        }
    }
    private PaneSource current;
    private enum PickPhase { Begin, Hover, Press, Release, Cancel }

    private nint PickAt(PickPhase phase, int x, int y, out Box highlight)
    {
        highlight = default;
        if (phase == PickPhase.Begin && (desktop.Settling || desktop.DraggingStack || drag != 0)) return 0;
        if (phase == PickPhase.Begin) shown = null;
        var docks = desktop.Docks;
        Point cursor = new(x,y);
        switch (phase)
        {
            case PickPhase.Begin: return picker.Begin(docks) ? 1 : 0;
            case PickPhase.Release: return picker.Release(docks,cursor)?.Active ?? 0;
            case PickPhase.Cancel: picker.Cancel(); return 0;
            default:
                var pane = phase == PickPhase.Press ? picker.Press(docks,cursor) : picker.Hover(docks,cursor);
                if (pane != null) highlight = new(pane.Area);
                return 0;
        }
    }

    private void Choose(nint id)
    {
        presentation.Choose(desktop.Docks.Group(id),id);
        SyncSharing(true);
    }

    private void SyncSharing(bool force = false)
    {
        var source = presentation.FollowAll(desktop.Docks.Active);
        if (!force && current == source) return;
        current = source;
        present(source.Window,new(source.Area));
    }
    private readonly HashSet<nint> tracked = [];
    private bool pressed;
    private nint drag;
    private Point origin;
    private bool dragged;
    private Pane? shown;
    private long nextCheck = Environment.TickCount64;

    private readonly MouseRelease release = new();
    private readonly Action<string>? log;
    private Program(bool diagnostics)
    {
        if (diagnostics) log = message => Console.Error.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {message}");
        desktop = new(this,log);
    }

    private void OnMouseUp(int shift, int x, int y)
    {
        if (pressed && drag != 0) release.Capture(shift != 0,new(x,y));
    }

    private void Poll(int down, int shift, int x, int y, Box screen)
    {
        updates.Poll();
        if (desktop.DraggingStack || picker.Active) return;
        var cursor = new Point(x,y);
        var now = Environment.TickCount64;
        desktop.VerifyDrop(now,down != 0);
        if (desktop.Settling) return;
        if (pressed && drag != 0)
        {
            var up = release.Read(down != 0,shift != 0,cursor,now);
            if (up is {} end)
            {
                down = 0;
                shift = end.Shift ? 1 : 0;
                cursor = end.Cursor;
                if (dragged) log?.Invoke($"release window={drag} native={end.Native} shift={end.Shift} cursor={cursor}");
            }
            else if (down == 0) return;
        }
        if (down != 0 && !pressed)
        {
            release.Reset();
            origin = cursor;
            dragged = false;
            drag = hit(x,y);
            if (drag != 0)
            {
                tracked.Add(drag);
                if (Frame(drag) is Rectangle start) desktop.Begin(drag, start);
                else drag = 0;
            }
        }
        pressed = down != 0;
        dragged |= cursor != origin;
        if (drag != 0 && dragged)
        {
            var frame = Frame(drag);
            if (frame == null) log?.Invoke($"tracking lost window={drag} frame unavailable");
            var target = frame == null ? null :
                desktop.Track(frame.Value, cursor, shift != 0, !pressed);
            preview(new(target ?? Rectangle.Empty));
            if (!pressed || frame == null) drag = 0;
        }
        if (!pressed) drag = 0;

        if (desktop.Settling) return;
        if (!pressed && Environment.TickCount64 >= nextCheck)
        {
            nextCheck = Environment.TickCount64 + 750;
            var screens = new List<Display>();
            scanScreens((id,box,scale) => screens.Add(new(id.ToString(), $"Display {id}",box.Rect,scale)));
            desktop.Displays(screens.ToArray(),Scan);
            foreach (var id in tracked.ToArray())
            {
                if (readFrame(id, out _) < 0)
                    desktop.Forget(id);
                if (!desktop.Docks.Contains(id))
                {
                    if (releaseWindow(id) != 0) tracked.Remove(id);
                }
            }
        }

        SyncSharing();
        if (pressed && drag == 0) return; // A tab may be tracking the pointer.
        var pane = pressed ? null : desktop.Docks.Active.SelectMany(t => t.Leaves).FirstOrDefault(p =>
            p.HasTabs && p.Area.Contains(cursor) && y - p.Area.Top <
                (shift != 0 ? 120 : shown?.Id == p.Id ? 36 : 5));
        if (pane == shown && gripVisible == (shift != 0)) return;
        gripVisible = shift != 0;
        shown = pane;
        tabs(new(pane?.Area ?? Rectangle.Empty), pane?.Tabs ?? [], pane?.Tabs.Length ?? 0, pane?.Active ?? 0);
    }

    static int Main(string[] args)
    {
        if (!OperatingSystem.IsMacOS())
        {
            Console.Error.WriteLine("DockWM.Mac requires macOS.");
            return 1;
        }
        if (args is ["--check-bridge"])
        {
            bool pointer = false, tab = false, released = false;
            checkBridge((down,shift,x,y,screen) => pointer = down == 1 && shift == 1 &&
                x == -42 && y == 80 && screen.Rect == new Rectangle(-1200,25,1200,800),
                (id,index) => tab = id == 3 && index == -1,
                (shift,x,y) => released = shift == 1 && x == -42 && y == 80);
            int pickerCheck = checkPicker((PickPhase phase, int x, int y, out Box highlight) =>
            {
                highlight = new(-1200,25,1200,800);
                return phase == PickPhase.Release && x == -42 && y == 80 ? 17 : 0;
            });
            return pointer && tab && released && pickerCheck == 1 ? 0 : 1;
        }
        if (args is ["--test-share"])
        {
            testShare();
            return 1;
        }
        bool diagnostics = args is ["--diagnose-drops"];
        var app = new Program(diagnostics);
        ChoosePane choose = app.Choose;
        Pick pick = app.PickAt;
        configureSharing(choose,pick);
        StackAction stack = app.Stack;
        configureStack(stack);
        runDock(app.Poll, (id,index) => {
            if (index != -2) app.desktop.Tab(id,index);
        }, app.OnMouseUp, diagnostics ? 1 : 0);
        GC.KeepAlive(stack);
        GC.KeepAlive(choose);
        GC.KeepAlive(pick);
        return 0;
    }
}

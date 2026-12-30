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
    private delegate void TabAction(nint id, int index);
    private delegate void ChoosePane(nint id);
    [DllImport(Library)] private static extern void configureSharing(ChoosePane choose);
    [DllImport(Library)] private static extern void listPanes([In] nint[] ids, int count);
    [DllImport(Library)] private static extern void present(nint id, Box area);
    [DllImport(Library)] private static extern void testShare();
    [DllImport(Library)] private static extern void runDock(Tick tick, TabAction action);
    [DllImport(Library)] private static extern void checkBridge(Tick tick, TabAction action);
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
    private readonly Presentation presentation = new();
    private PanelNode[] listed = [];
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
    private Source current;

    private void Choose(nint id)
    {
        presentation.Choose(desktop.Docks.Group(id),id);
        SyncSharing(true);
    }

    private void SyncSharing(bool force = false)
    {
        if (!listed.SequenceEqual(desktop.Docks.Active))
        {
            listed = desktop.Docks.Active.ToArray();
            var ids = listed.SelectMany(t => t.Leaves).Where(p => p.Active != 0).Select(p => p.Active).ToArray();
            listPanes(ids,ids.Length);
        }
        var source = presentation.FollowAll(listed);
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

    private Program() => desktop = new(this);

    private void Poll(int down, int shift, int x, int y, Box screen)
    {
        updates.Poll();
        if (desktop.DraggingStack) return;
        var cursor = new Point(x,y);
        if (down != 0 && !pressed)
        {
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
            var target = frame == null ? null :
                desktop.Track(frame.Value, cursor, shift != 0, !pressed);
            preview(new(target ?? Rectangle.Empty));
            if (!pressed || frame == null) drag = 0;
        }
        if (!pressed) drag = 0;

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
            bool pointer = false, tab = false;
            checkBridge((down,shift,x,y,screen) => pointer = down == 1 && shift == 1 &&
                x == -42 && y == 80 && screen.Rect == new Rectangle(-1200,25,1200,800),
                (id,index) => tab = id == 3 && index == -1);
            return pointer && tab ? 0 : 1;
        }
        if (args is ["--test-share"])
        {
            testShare();
            return 1;
        }
        var app = new Program();
        ChoosePane choose = app.Choose;
        configureSharing(choose);
        StackAction stack = app.Stack;
        configureStack(stack);
        runDock(app.Poll, (id,index) => {
            if (index == -2) app.listed = [];
            else app.desktop.Tab(id,index);
        });
        GC.KeepAlive(stack);
        GC.KeepAlive(choose);
        return 0;
    }
}

using System.Drawing;
using System.Runtime.InteropServices;
using DockWM.Core;
using Box = DockWM.Mac.Program.Box;

namespace DockWM.Mac;

internal sealed class WindowOperations : IWindowSystem
{
    private const string Library = "DockMac";
    private readonly HashSet<nint> tracked = [];
    private delegate void DisplayFound(uint id, Box area, uint scale);
    private delegate void WindowFound(nint id, Box frame);
    [DllImport(Library)] private static extern nint hit(int x, int y);
    [DllImport(Library)] private static extern int readFrame(nint id, out Box box);
    [DllImport(Library)] private static extern int writeFrame(nint id, Box box);
    [DllImport(Library)] private static extern void raiseWindow(nint id);
    [DllImport(Library)] private static extern int isMinimized(nint id);
    [DllImport(Library)] private static extern void restoreWindow(nint id);
    [DllImport(Library)] private static extern int releaseWindow(nint id);
    [DllImport(Library)] private static extern void scanScreens(DisplayFound found);
    [DllImport(Library)] private static extern void scanWindows(WindowFound found);

    public Rectangle? Frame(nint id) => readFrame(id, out var box) == 1 ? box.Rect : null;
    public bool Available(nint id) => readFrame(id, out _) >= 0;
    public int DropStabilityMs => 80;
    public bool Place(nint id, Rectangle frame) =>
        writeFrame(id,new(frame)) == 1 && Frame(id) is {} actual && WindowFit.Close(actual,frame);

    public Rectangle? Measure(nint id, Rectangle target, bool restoreMaximized, bool waitForFrame)
    {
        if (Frame(id) is not {} before) return null;
        if (before == target) return before;
        if (writeFrame(id,new(target)) == 0) return null;
        return ConfirmMeasurement(before,target,Frame(id));
    }

    internal static Rectangle? ConfirmMeasurement(Rectangle before, Rectangle target, Rectangle? measured)
    {
        if (measured is not {} actual) return null;
        if (WindowFit.Close(actual,target)) return actual;
        // A move may arrive before the size change. Never turn stale dimensions
        // into minimum sizes that would unnecessarily shrink a neighboring pane.
        if (actual.Location != target.Location || actual.Width < target.Width || actual.Height < target.Height ||
            (actual.Width > target.Width && actual.Width == before.Width) ||
            (actual.Height > target.Height && actual.Height == before.Height)) return null;
        return actual;
    }
    public void Raise(nint id) => raiseWindow(id);
    public bool Minimized(nint id) => isMinimized(id) != 0;
    public void Restore(nint id) => restoreWindow(id);

    public IEnumerable<(nint Handle, Rectangle Frame)> Scan()
    {
        var result = new List<(nint,Rectangle)>();
        scanWindows((id,box) => {
            tracked.Add(id);
            result.Add((id,box.Rect));
        });
        return result;
    }

    internal nint Hit(Point cursor)
    {
        var id = hit(cursor.X,cursor.Y);
        if (id != 0) tracked.Add(id);
        return id;
    }

    internal Display[] Displays()
    {
        var screens = new List<Display>();
        scanScreens((id,box,scale) => screens.Add(new(id.ToString(), $"Display {id}",box.Rect,scale)));
        return screens.ToArray();
    }

    internal void ReleaseUnused(Desktop desktop)
    {
        foreach (var id in tracked.ToArray())
        {
            // AX timeouts are temporary. Only an invalid element means it was destroyed.
            if (!Available(id)) desktop.Forget(id);
            if (!desktop.Docks.Contains(id) && releaseWindow(id) != 0) tracked.Remove(id);
        }
    }
}

using System.Drawing;
using DockWM.Core;
using static DockWM.Win.Native;

namespace DockWM.Win;

internal sealed class WindowOperations(Func<HashSet<nint>?> samples) : IWindowSystem
{
    public IEnumerable<(nint Handle, Rectangle Frame)> Scan() => Candidates(samples());
    public void Restore(nint id) => ShowWindow(id,9);
    public Rectangle? Frame(nint id) => IsWindow(id) ? Native.Frame(id) : null;
    public int ScreenUnits(Display screen, int logical) => logical*(int)screen.Dpi/96;
    public bool Maximized(nint id) => IsZoomed(id);
    public bool Available(nint id) => IsWindow(id) && IsWindowVisible(id);
    public bool Minimized(nint id) => IsIconic(id);

    public void Raise(nint id)
    {
        SetWindowPos(id,0,0,0,0,0,0x213);
        SetForegroundWindow(id);
    }

    public bool Place(nint id, Rectangle target)
    {
        if (IsZoomed(id)) return WindowFit.Close(Native.Frame(id),target);
        var dpi = GetDpiForWindow(id);
        if (!Native.Place(id,target)) return false;
        // WM_DPICHANGED can alter both the size and invisible borders.
        if (dpi == GetDpiForWindow(id)) return true;
        FlushFrame();
        return Native.Place(id,target);
    }

    public Rectangle? Measure(nint id, Rectangle target, bool restoreMaximized, bool waitForFrame)
    {
        if (IsZoomed(id) && restoreMaximized && !WindowFit.Close(Native.Frame(id),target))
        {
            ShowWindow(id,4); // SW_SHOWNOACTIVATE
            FlushFrame();
        }
        if (!Place(id,target)) return null;
        var actual = Frame(id);
        if (!waitForFrame || actual == null || WindowFit.Close(actual.Value,target)) return actual;
        FlushFrame();
        return Frame(id);
    }
}

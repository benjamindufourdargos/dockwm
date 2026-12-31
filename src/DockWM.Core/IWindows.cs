using System.Drawing;

namespace DockWM.Core;

public interface IWindows
{
    Rectangle? Frame(nint id);
    bool Place(nint id, Rectangle frame);
    void Raise(nint id);
    int ScreenUnits(Display screen, int logical) => logical;
    bool Maximized(nint id) => false;
    bool Available(nint id) => true;
    bool Minimized(nint id) => false;

    // Return the measured bounds, or null if placement is not yet confirmed.
    Rectangle? Measure(nint id, Rectangle target, bool restoreMaximized, bool waitForFrame) =>
        Frame(id) == target ? target : Place(id,target) ? Frame(id) : null;
}

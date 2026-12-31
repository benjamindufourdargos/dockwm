using System.Drawing;

namespace DockWM.Core;

public interface IWindowSystem
{
    IEnumerable<(nint Handle, Rectangle Frame)> Scan();
    Rectangle? Frame(nint id);
    bool Place(nint id, Rectangle frame);
    void Restore(nint id);
    void Raise(nint id);
    int ScreenUnits(Display screen, int logical) => logical;
    bool Maximized(nint id) => false;
    bool Available(nint id);
    bool Minimized(nint id);
    // Some window servers can overwrite the first matching frame after mouse-up.
    int DropStabilityMs => 0;

    // Return the measured bounds, or null if placement is not yet confirmed.
    Rectangle? Measure(nint id, Rectangle target, bool restoreMaximized, bool waitForFrame) =>
        Frame(id) == target ? target : Place(id,target) ? Frame(id) : null;
}

using System.Drawing;

namespace DockWM.Core;

public readonly record struct Release(bool Shift, Point Cursor, bool Native);

public sealed class MouseRelease
{
    private Release? captured;
    private long? firstUp;

    public void Capture(bool shift, Point cursor) => captured ??= new(shift,cursor,true);

    // Allow a late native event two timer ticks before falling back to polling.
    public Release? Read(bool down, bool shift, Point cursor, long now)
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
    public void Reset() { captured = null; firstUp = null; }
}

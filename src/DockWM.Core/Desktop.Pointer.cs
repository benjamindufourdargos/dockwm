using System.Drawing;

namespace DockWM.Core;

// Adapts sampled input to the same Begin/Track calls used by native move events.
public sealed partial class Desktop
{
    readonly MouseRelease release = new();
    Point pointerOrigin;
    bool dragged;
    public bool PointerDown { get; private set; }
    public nint PointerWindow { get; private set; }

    public void MouseUp(bool shift, Point cursor)
    {
        if (PointerDown && PointerWindow != 0) release.Capture(shift,cursor);
    }

    public bool PollPointer(bool down, bool shift, Point cursor, long now,
        Func<Point,nint> hit, Action<Rectangle> preview)
    {
        if (DraggingStack) return false;
        VerifyDrop(now,down);
        if (Settling) return false;
        if (PointerDown && PointerWindow != 0)
        {
            if (release.Read(down,shift,cursor,now) is {} end)
            {
                down = false;
                shift = end.Shift;
                cursor = end.Cursor;
                if (dragged) log?.Invoke($"release window={PointerWindow} native={end.Native} shift={shift} cursor={cursor}");
            }
            else if (!down) return false;
        }

        if (down && !PointerDown)
        {
            release.Reset();
            pointerOrigin = cursor;
            dragged = false;
            PointerWindow = hit(cursor);
            if (PointerWindow != 0 && windows.Frame(PointerWindow) is {} start)
                Begin(PointerWindow,start);
            else PointerWindow = 0;
        }
        PointerDown = down;
        dragged |= cursor != pointerOrigin;
        if (PointerWindow != 0 && dragged)
        {
            var frame = windows.Frame(PointerWindow);
            if (frame == null) log?.Invoke($"tracking lost window={PointerWindow} frame unavailable");
            var target = frame == null ? null : Track(frame.Value,cursor,shift,!down,now);
            preview(target ?? Rectangle.Empty);
            if (frame == null) PointerWindow = 0;
        }
        if (!down) PointerWindow = 0;
        return !Settling;
    }
}

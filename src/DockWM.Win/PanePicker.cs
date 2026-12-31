using System.Windows.Threading;
using static DockWM.Win.Native;

namespace DockWM.Win;

// Owns mouse capture for one pane choice. The caller owns the window and the result.
internal sealed class PanePicker
{
    enum Phase { Idle, Activating, Tracking, WaitingForRelease }

    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(20) };
    readonly Func<Guid?> paneAtCursor;
    readonly Func<bool> leftHeld;
    readonly Action<Guid?> highlight;
    readonly Func<bool> prepare;
    readonly Action<Guid?> complete;
    Phase phase;
    nint window;
    long deadline;
    Guid? hovered, pressed;

    public bool Active => phase != Phase.Idle;

    public PanePicker(Func<Guid?> paneAtCursor, Func<bool> leftHeld, Action<Guid?> highlight,
        Func<bool> prepare, Action<Guid?> complete)
    {
        this.paneAtCursor = paneAtCursor;
        this.leftHeld = leftHeld;
        this.highlight = highlight;
        this.prepare = prepare;
        this.complete = complete;
        timer.Tick += (_, _) => Track();
    }

    public void Start(nint handle)
    {
        if (Active) return;
        window = handle;
        phase = Phase.Activating;
        deadline = Environment.TickCount64 + 800;
        timer.Start();
    }

    public void Stop()
    {
        if (!Active) return;
        timer.Stop();
        // ReleaseCapture can synchronously send WM_CAPTURECHANGED.
        phase = Phase.Idle;
        hovered = pressed = null;
        if (GetCapture() == window) ReleaseCapture();
        highlight(null);
    }

    public void Cancel() => Finish(null);

    void Finish(Guid? pane)
    {
        if (!Active) return;
        Stop();
        complete(pane);
    }

    void Track()
    {
        switch (phase)
        {
            case Phase.Activating:
                // WPF activation may precede the foreground handoff.
                if (GetForegroundWindow() != window)
                {
                    if (Environment.TickCount64 >= deadline) Cancel();
                    return;
                }
                if (leftHeld()) return;
                if (!prepare()) { Stop(); return; }
                SetCapture(window);
                if (GetCapture() != window)
                {
                    if (Environment.TickCount64 >= deadline) Cancel();
                    return;
                }
                phase = Phase.Tracking;
                break;
            case Phase.WaitingForRelease:
                if (Down(27) || Down(2) || Environment.TickCount64 >= deadline || paneAtCursor() != pressed)
                    Cancel();
                else if (!leftHeld())
                    Finish(pressed);
                return;
            case Phase.Idle:
                return;
        }

        if (GetCapture() != window || GetForegroundWindow() != window)
        {
            LostFocus();
            return;
        }
        // A parked window may not receive WM_MOUSEMOVE.
        hovered = paneAtCursor();
        highlight(hovered);
    }

    public void LostFocus(bool captureChanged = false)
    {
        if (phase != Phase.Tracking) return;
        // A sharing picker can take focus before WM_LBUTTONDOWN arrives.
        if (leftHeld() && hovered is {} pane && (pressed == null || pressed == pane) && paneAtCursor() == pane)
        {
            pressed = pane;
            phase = Phase.WaitingForRelease;
            deadline = Environment.TickCount64 + 2000;
        }
        else if (captureChanged && pressed == null && Environment.TickCount64 < deadline &&
                 GetForegroundWindow() == window)
        {
            // Retry on a timer tick, never inside WM_CAPTURECHANGED.
            phase = Phase.Activating;
            hovered = null;
            highlight(null);
        }
        else Cancel();
    }

    public bool HandleMessage(int message)
    {
        if (phase is Phase.Idle or Phase.Activating) return false;
        const int Move = 0x200, LeftDown = 0x201, LeftUp = 0x202, RightDown = 0x204,
            RightUp = 0x205, CancelMode = 0x1f, CaptureChanged = 0x215;
        switch (message)
        {
            case CancelMode:
            case CaptureChanged:
                LostFocus(captureChanged: true);
                return false;
            case RightDown:
                pressed = null;
                return true;
            case RightUp:
                Cancel();
                return true;
            case Move:
                return true;
            case LeftDown:
                pressed = paneAtCursor() ?? Guid.Empty;
                highlight(pressed);
                return true;
            case LeftUp:
                // Ignore the release that activated the window.
                if (pressed != null) Finish(paneAtCursor() == pressed ? pressed : null);
                return true;
            default:
                return false;
        }
    }
}

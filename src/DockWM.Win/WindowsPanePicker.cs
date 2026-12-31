using System.Windows.Threading;
using DockWM.Core;
using static DockWM.Win.Native;

namespace DockWM.Win;

// Owns mouse capture for one pane choice. The caller owns the window and the result.
internal sealed class WindowsPanePicker
{
    enum Phase { Idle, Activating, Tracking, WaitingForRelease }

    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(20) };
    readonly PanePicker picker = new();
    readonly MonitorDocks docks;
    readonly Func<System.Drawing.Point> cursor;
    readonly Func<bool> leftHeld;
    readonly Action<Guid?> highlight;
    readonly Func<bool> prepare;
    readonly Action<Guid?> complete;
    Phase phase;
    nint window;
    long deadline;
    Pane? hovered;

    public bool Active => phase != Phase.Idle;

    public WindowsPanePicker(MonitorDocks docks, Func<System.Drawing.Point> cursor, Func<bool> leftHeld, Action<Guid?> highlight,
        Func<bool> prepare, Action<Guid?> complete)
    {
        this.docks = docks;
        this.cursor = cursor;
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
        picker.Cancel();
        hovered = null;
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
                if (!prepare() || !picker.Begin(docks)) { Stop(); return; }
                SetCapture(window);
                if (GetCapture() != window)
                {
                    if (Environment.TickCount64 >= deadline) Cancel();
                    return;
                }
                phase = Phase.Tracking;
                break;
            case Phase.WaitingForRelease:
                if (Down(27) || Down(2) || Environment.TickCount64 >= deadline || !picker.Matches(picker.Hover(docks, cursor())))
                    Cancel();
                else if (!leftHeld())
                    Finish(picker.Release(docks, cursor())?.Id);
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
        hovered = picker.Hover(docks, cursor());
        highlight(hovered?.Id);
    }

    public void LostFocus(bool captureChanged = false)
    {
        if (phase != Phase.Tracking) return;
        // A sharing picker can take focus before WM_LBUTTONDOWN arrives.
        var point = cursor();
        var current = picker.Hover(docks, point);
        if (leftHeld() && hovered != null && current?.Id == hovered.Id && current.Active == hovered.Active &&
            (!picker.HasPress || picker.Matches(current)))
        {
            if (!picker.HasPress) picker.Press(docks, point);
            phase = Phase.WaitingForRelease;
            deadline = Environment.TickCount64 + 2000;
        }
        else if (captureChanged && !picker.HasPress && Environment.TickCount64 < deadline &&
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
                picker.Cancel();
                return true;
            case RightUp:
                Cancel();
                return true;
            case Move:
                return true;
            case LeftDown:
                hovered = picker.Press(docks, cursor());
                highlight(hovered?.Id);
                return true;
            case LeftUp:
                // Ignore the release that activated the window.
                if (picker.HasPress) Finish(picker.Release(docks, cursor())?.Id);
                return true;
            default:
                return false;
        }
    }
}

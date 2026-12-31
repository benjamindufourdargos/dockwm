using System.Windows.Threading;
using DockWM.Core;
using static DockWM.Win.Native;

namespace DockWM.Win;

// Owns mouse capture for one pane choice. The caller owns the window and the result.
internal sealed class WindowsPanePicker
{

    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(20) };
    readonly PanePicker picker = new();
    readonly MonitorDocks docks;
    readonly Func<System.Drawing.Point> cursor;
    readonly Func<bool> leftHeld;
    readonly Action<Guid?> highlight;
    readonly Func<bool> prepare;
    readonly Action<Guid?> complete;
    bool tracking;
    nint window;
    long deadline;

    public bool Active => timer.IsEnabled;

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
        deadline = Environment.TickCount64 + 800;
        timer.Start();
    }

    public void Stop()
    {
        if (!Active) return;
        timer.Stop();
        // ReleaseCapture can synchronously send WM_CAPTURECHANGED.
        tracking = false;
        picker.Cancel();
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
        long now = Environment.TickCount64;
        if (picker.WaitingForRelease)
        {
            if (picker.CheckRelease(docks,cursor(),leftHeld(),Down(27) || Down(2),now,out var pane))
                Finish(pane?.Id);
            return;
        }
        if (!tracking)
        {
            // WPF activation may precede the foreground handoff.
            if (GetForegroundWindow() != window)
            {
                if (now >= deadline) Cancel();
                return;
            }
            if (leftHeld()) return;
            if (!prepare() || !picker.Begin(docks)) { Stop(); return; }
            SetCapture(window);
            if (GetCapture() != window)
            {
                if (now >= deadline) Cancel();
                return;
            }
            tracking = true;
        }

        if (GetCapture() != window || GetForegroundWindow() != window) LostFocus();
        else highlight(picker.Hover(docks,cursor())?.Id);
    }

    public void LostFocus(bool captureChanged = false)
    {
        if (!tracking || picker.WaitingForRelease) return;
        long now = Environment.TickCount64;
        if (picker.HoldClick(docks,cursor(),leftHeld(),now)) return;
        if (captureChanged && !picker.HasPress && now < deadline && GetForegroundWindow() == window)
        {
            // Retry on a timer tick, never inside WM_CAPTURECHANGED.
            tracking = false;
            picker.Cancel();
            highlight(null);
        }
        else Cancel();
    }

    public bool HandleMessage(int message)
    {
        if (!tracking) return false;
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
                highlight(picker.Press(docks,cursor())?.Id);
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

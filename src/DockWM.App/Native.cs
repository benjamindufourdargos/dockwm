using System.Runtime.InteropServices;
using System.Drawing;

namespace DockWM.App;

internal static partial class Native
{
    const string User = "user32.dll";
    internal delegate void EventProc(nint hook, uint type, nint hwnd, int obj, int child, uint thread, uint time);
    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int Left, Top, Right, Bottom;
        public Rectangle Bounds => Rectangle.FromLTRB(Left,Top,Right,Bottom); }

    [DllImport(User)] internal static extern bool SetProcessDpiAwarenessContext(nint context);
    [DllImport(User, SetLastError=true)] internal static extern nint SetWinEventHook(uint first,uint last,nint module,EventProc proc,uint pid,uint tid,uint flags);
    [DllImport(User)] internal static extern bool UnhookWinEvent(nint hook);
    [DllImport(User)] internal static extern bool GetCursorPos(out Point pos);
    [DllImport(User)] internal static extern nint SetCapture(nint hwnd);
    [DllImport(User)] internal static extern nint GetCapture();
    [DllImport(User)] internal static extern bool ReleaseCapture();
    [DllImport(User,CharSet=CharSet.Unicode)] internal static extern int RegisterWindowMessage(string name);
    [DllImport(User)] internal static extern bool ClientToScreen(nint hwnd,ref Point point);
    [DllImport(User)] internal static extern nint WindowFromPoint(Point point);
    [DllImport(User)] internal static extern nint GetAncestor(nint window,uint flags);
    [DllImport(User,CharSet=CharSet.Unicode)]
    static extern int GetClassName(nint window,System.Text.StringBuilder name,int capacity);

    internal static bool PointerOverTaskbar()
    {
        if(!GetCursorPos(out var cursor))return false;
        var root=GetAncestor(WindowFromPoint(cursor),2); // GA_ROOT
        var name=new System.Text.StringBuilder(128);
        return root!=0 && GetClassName(root,name,name.Capacity)>0 &&
            name.ToString() is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "TaskListThumbnailWnd";
    }
    [DllImport(User)] internal static extern nint GetWindow(nint window,uint command);
    [DllImport(User)] static extern short GetAsyncKeyState(int key);
    [DllImport(User)] static extern bool GetWindowRect(nint h,out Rect r);
    [DllImport(User)] internal static extern bool IsIconic(nint h);
    [DllImport(User)] internal static extern bool IsWindowVisible(nint h);
    [DllImport(User, EntryPoint="GetWindowLongW")] internal static extern int Style(nint h,int index);
    [DllImport(User, EntryPoint="SetWindowLongW")] internal static extern int SetStyle(nint h,int index,int style);
    [DllImport(User)] internal static extern bool SetWindowPos(nint h,nint order,int x,int y,int w,int height,uint flags);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint h,int attr,out Rect r,int size);

    [DllImport("dwmapi.dll",EntryPoint="DwmFlush")] internal static extern int FlushFrame();
    internal static bool Down(int key) => GetAsyncKeyState(key)<0;
    [DllImport(User)] static extern bool GetClientRect(nint h,out Rect r);
    internal static Size ClientSize(nint h)=>GetClientRect(h,out var r) ? r.Bounds.Size : Size.Empty;
    internal static Rectangle Bounds(nint h) => GetWindowRect(h,out var r) ? r.Bounds : Rectangle.Empty;

    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo { public int Size; public Rect Screen, Work; public uint Flags; }
    [DllImport(User)] static extern nint MonitorFromPoint(Point point,uint flags);
    [DllImport(User,EntryPoint="GetMonitorInfoW")] static extern bool GetMonitorInfo(nint monitor,ref MonitorInfo info);
    internal static Rectangle WorkArea(Point point)
    {
        var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};
        return GetMonitorInfo(MonitorFromPoint(point,0),ref info) ? info.Work.Bounds : Rectangle.Empty;
    }

    [DllImport(User)] internal static extern bool IsZoomed(nint h);
    [DllImport(User)] internal static extern bool ShowWindow(nint h,int cmd);
    [DllImport(User)] internal static extern bool IsWindow(nint h);
    [DllImport(User)] internal static extern uint GetWindowThreadProcessId(nint h,out uint pid);

    internal static Rectangle Frame(nint h) =>
        DwmGetWindowAttribute(h,9,out Rect frame,16)==0 ? frame.Bounds : Bounds(h);

    internal static bool Place(nint h,Rectangle desired)
    {
        if(!IsWindowVisible(h) || IsIconic(h) || desired.Width<=0 || desired.Height<=0) return false;
        var raw=Bounds(h);
        var visible=Frame(h);
        if(visible==desired) return true;
        // Correct for the invisible resize margins around the DWM frame.
        return SetWindowPos(h,0,desired.X+raw.X-visible.X,desired.Y+raw.Y-visible.Y,
            desired.Width+raw.Width-visible.Width,desired.Height+raw.Height-visible.Height,0x214);
    }
    [DllImport(User)] internal static extern bool SetForegroundWindow(nint h);
    [DllImport(User)] internal static extern nint GetForegroundWindow();
    [DllImport(User, CharSet=CharSet.Unicode)] static extern int GetWindowText(nint h,System.Text.StringBuilder text,int count);
    internal static string Title(nint h)
    {
        var title=new System.Text.StringBuilder(512);
        return GetWindowText(h,title,title.Capacity)>0 ? title.ToString() : "Window";
    }
    internal static string AppName(nint h)
    {
        GetWindowThreadProcessId(h,out var pid);
        var apps=catalog.Value;
        if(apps.FromId(WindowAppId(h)) is {} windowName)return windowName;
        if(apps.FromId(ProcessAppId(pid)) is {} packageName)return packageName;
        if(apps.FromId(ShellAppId(h)) is {} shellName)return shellName;
        string? processName=null;
        System.Diagnostics.FileVersionInfo? metadata=null;
        try
        {
            using var process=System.Diagnostics.Process.GetProcessById((int)pid);
            processName=process.ProcessName;
            var module=process.MainModule;
            if(apps.FromPath(module?.FileName) is {} shortcut)return shortcut;
            metadata=module?.FileVersionInfo;
        }
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or
            System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Protected processes may expose a name but deny access to the executable.
        }
        return DockWM.Core.TabNames.DefaultName(metadata?.FileDescription,metadata?.ProductName,processName);
    }
}


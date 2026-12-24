using System.Runtime.InteropServices;
using System.Drawing;

namespace DockWM.App;

internal static class Native
{
    const string User = "user32.dll";
    internal delegate void EventProc(nint hook, uint type, nint hwnd, int obj, int child, uint thread, uint time);
    delegate bool EnumProc(nint hwnd, nint data);
    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int Left, Top, Right, Bottom;
        public Rectangle Bounds => Rectangle.FromLTRB(Left,Top,Right,Bottom); }

    [DllImport(User)] internal static extern bool SetProcessDpiAwarenessContext(nint context);
    [DllImport(User, SetLastError=true)] internal static extern nint SetWinEventHook(uint first,uint last,nint module,EventProc proc,uint pid,uint tid,uint flags);
    [DllImport(User)] internal static extern bool UnhookWinEvent(nint hook);
    [DllImport(User)] internal static extern bool GetCursorPos(out Point pos);
    [DllImport(User)] static extern short GetAsyncKeyState(int key);
    [DllImport(User)] static extern bool GetWindowRect(nint h,out Rect r);
    [DllImport(User)] static extern bool EnumWindows(EnumProc callback,nint data);
    [DllImport(User)] internal static extern bool IsIconic(nint h);
    [DllImport(User)] static extern bool IsWindowVisible(nint h);
    [DllImport(User, EntryPoint="GetWindowLongW")] internal static extern int Style(nint h,int index);
    [DllImport(User, EntryPoint="SetWindowLongW")] internal static extern int SetStyle(nint h,int index,int style);
    [DllImport(User)] internal static extern bool SetWindowPos(nint h,nint order,int x,int y,int w,int height,uint flags);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint h,int attr,out Rect r,int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint h,int attr,out int value,int size);

    internal static bool Down(int key) => GetAsyncKeyState(key)<0;
    internal static Rectangle Bounds(nint h) => GetWindowRect(h,out var r) ? r.Bounds : Rectangle.Empty;

    internal static nint FindTarget(Point cursor,nint moving,nint overlay,HashSet<nint>? allowed)
    {
        nint found=0;
        EnumWindows((h,_)=>{
            if(h==moving || h==overlay || (allowed!=null && !allowed.Contains(h))
                || !IsWindowVisible(h) || IsIconic(h) || (Style(h,-20)&0x80)!=0
                || (Style(h,-16)&0x40000)==0 || !Bounds(h).Contains(cursor)) return true;
            if(DwmGetWindowAttribute(h,14,out int cloaked,4)==0 && cloaked!=0) return true;
            var bounds=DwmGetWindowAttribute(h,9,out Rect frame,16)==0 ? frame.Bounds : Bounds(h);
            if(!bounds.Contains(cursor)) return true;
            found=h;
            return false;
        },0);
        return found;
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
        return GetWindowText(h,title,title.Capacity)>0 ? title.ToString() : "Fenêtre";
    }
    internal static string AppName(nint h)
    {
        GetWindowThreadProcessId(h,out var pid);
        try
        {
            using var process=System.Diagnostics.Process.GetProcessById((int)pid);
            var name=process.ProcessName;
            return name.ToLowerInvariant() switch
            {
                "olk" or "outlook" => "Outlook",
                "ms-teams" or "teams" => "Teams",
                "msedge" => "Edge", "chrome" => "Chrome", "firefox" => "Firefox",
                "explorer" => "Explorateur", "winword" => "Word", "excel" => "Excel",
                "powerpnt" => "PowerPoint", "onenote" => "OneNote", "notepad" => "Bloc-notes",
                "code" => "VS Code", "devenv" => "Visual Studio", "windowsterminal" => "Terminal",
                "dockwm.app" => Title(h).Split('•')[0].Trim(),
                _ => name.Length>0 ? char.ToUpperInvariant(name[0])+name[1..] : "Application"
            };
        }
        catch(ArgumentException){return "Application";}
        catch(InvalidOperationException){return "Application";}
        catch(System.ComponentModel.Win32Exception){return "Application";}
    }
}


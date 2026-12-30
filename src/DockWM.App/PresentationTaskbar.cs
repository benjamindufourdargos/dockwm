using System.Runtime.InteropServices;

namespace DockWM.App;

// Changing WPF's ShowInTaskbar can hide the window and give it an owner.
// Only change Explorer's button so pickers can still enumerate the same HWND.
internal sealed class PresentationTaskbar
{
    [ComImport,Guid("56FDF344-FD6D-11D0-958A-006097C9A090")]
    class TaskbarList {}

    [ComImport,Guid("56FDF342-FD6D-11D0-958A-006097C9A090"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITaskbarList
    {
        void HrInit();
        void AddTab(nint hwnd);
        void DeleteTab(nint hwnd);
    }

    internal readonly int ButtonCreated=Native.RegisterWindowMessage("TaskbarButtonCreated");
    ITaskbarList? list;
    internal bool? ButtonVisible {get; private set;}

    internal void SetVisible(nint window,bool visible)
    {
        try
        {
            if(list==null)
            {
                list=(ITaskbarList)new TaskbarList();
                list.HrInit();
            }
            if(visible)list.AddTab(window);
            else list.DeleteTab(window);
            ButtonVisible=visible;
        }
        catch(COMException error)
        {
            // A restarting Explorer must not interrupt capture.
            list=null;
            ButtonVisible=null;
            Console.Error.WriteLine($"Presentation taskbar button: {error.Message}");
        }
    }
}

using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

namespace DockWM.App;

internal sealed record TrayItem(string Text,Action? Run=null,bool Checked=false)
{
    internal static readonly TrayItem Separator=new("");
}

// The notification icon has no public HWND. Own the native popup with a hidden
// top-level window so Windows can dismiss it.
internal sealed class TrayMenu : Forms.NativeWindow,IDisposable
{
    const uint Grayed=1,Checked=8,Separator=0x800;
    const uint RightButton=2,ReturnCommand=0x100;
    [DllImport("user32.dll",SetLastError=true)] static extern nint CreatePopupMenu();
    [DllImport("user32.dll",SetLastError=true,CharSet=CharSet.Unicode)]
    static extern bool AppendMenu(nint menu,uint flags,nuint id,string text);
    [DllImport("user32.dll")] static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")] static extern int TrackPopupMenuEx(nint menu,uint flags,int x,int y,nint owner,nint options);
    [DllImport("user32.dll")] static extern bool PostMessageW(nint window,int message,nint w,nint l);

    bool showing;

    internal TrayMenu()
    {
        CreateHandle(new Forms.CreateParams {Style=unchecked((int)0x80000000)}); // WS_POPUP
    }

    nint Build(IReadOnlyList<TrayItem> items)
    {
        var menu=CreatePopupMenu();
        if(menu==0)throw new Win32Exception();
        try
        {
            for(int index=0;index<items.Count;index++)
            {
                var item=items[index];
                uint flags=item==TrayItem.Separator ? Separator :
                    item.Run==null ? Grayed : item.Checked ? Checked : 0;
                if(!AppendMenu(menu,flags,(nuint)(index+1),item.Text))throw new Win32Exception();
            }
            return menu;
        }
        catch {DestroyMenu(menu);throw;}
    }

    internal void Show(Point point,IReadOnlyList<TrayItem> items)
    {
        if(showing)return;
        showing=true;
        nint menu=0;
        Action? run=null;
        try
        {
            menu=Build(items);
            Native.SetForegroundWindow(Handle);
            var id=TrackPopupMenuEx(menu,RightButton|ReturnCommand,point.X,point.Y,Handle,0);
            PostMessageW(Handle,0,0,0);
            if(id>0 && id<=items.Count)run=items[id-1].Run;
        }
        finally
        {
            if(menu!=0)DestroyMenu(menu);
            showing=false;
        }
        run?.Invoke();
    }

    public void Dispose()=>DestroyHandle();
}

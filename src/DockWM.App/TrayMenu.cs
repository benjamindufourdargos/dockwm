using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

namespace DockWM.App;

internal sealed record TrayItem(string Text,Action? Run=null,bool Checked=false,
    Guid? Pane=null,IReadOnlyList<TrayItem>? Children=null)
{
    internal static readonly TrayItem Separator=new("");
}

// The notification icon has no public HWND. Own the native popup with a hidden
// top-level window so Windows can dismiss it and report submenu selections.
internal sealed class TrayMenu : Forms.NativeWindow,IDisposable
{
    const uint Grayed=1,Checked=8,Popup=0x10,Separator=0x800;
    const uint RightButton=2,ReturnCommand=0x100;
    const int MenuSelect=0x11f,UninitMenuPopup=0x125;
    [DllImport("user32.dll",SetLastError=true)] static extern nint CreatePopupMenu();
    [DllImport("user32.dll",SetLastError=true,CharSet=CharSet.Unicode)]
    static extern bool AppendMenu(nint menu,uint flags,nuint id,string text);
    [DllImport("user32.dll")] static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")] static extern int TrackPopupMenuEx(nint menu,uint flags,int x,int y,nint owner,nint options);
    [DllImport("user32.dll")] static extern bool PostMessageW(nint window,int message,nint w,nint l);

    readonly Action<Guid?> highlight;
    readonly List<TrayItem> commands=[];
    bool showing;

    internal TrayMenu(Action<Guid?> highlight)
    {
        this.highlight=highlight;
        CreateHandle(new Forms.CreateParams {Style=unchecked((int)0x80000000)}); // WS_POPUP
    }

    nint Build(IReadOnlyList<TrayItem> items)
    {
        var menu=CreatePopupMenu();
        if(menu==0)throw new Win32Exception();
        try
        {
            foreach(var item in items)
            {
                var child=item.Children is {} children ? Build(children) : 0;
                uint flags=child!=0 ? Popup : item==TrayItem.Separator ? Separator :
                    item.Run==null ? Grayed : item.Checked ? Checked : 0;
                if(child==0)commands.Add(item);
                if(!AppendMenu(menu,flags,child!=0 ? (nuint)child : (nuint)commands.Count,item.Text))
                {
                    var error=new Win32Exception();
                    if(child!=0)DestroyMenu(child);
                    throw error;
                }
            }
            return menu;
        }
        catch {DestroyMenu(menu);throw;}
    }

    TrayItem? Command(int id)=>id>0 && id<=commands.Count ? commands[id-1] : null;

    internal void TestSelection(Guid pane)
    {
        int id=commands.FindIndex(item=>item.Pane==pane)+1;
        if(id!=0)Program.SendMessageW(Handle,MenuSelect,id,0);
    }

    protected override void WndProc(ref Forms.Message m)
    {
        if(m.Msg==MenuSelect)
        {
            int flags=(int)(m.WParam>>16);
            highlight((flags&Popup)==0 ? Command((int)(m.WParam&0xffff))?.Pane : null);
        }
        else if(m.Msg==UninitMenuPopup)highlight(null);
        base.WndProc(ref m);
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
            run=Command(id)?.Run;
        }
        finally
        {
            highlight(null);
            if(menu!=0)DestroyMenu(menu);
            commands.Clear();
            showing=false;
        }
        run?.Invoke();
    }

    public void Dispose()=>DestroyHandle();
}

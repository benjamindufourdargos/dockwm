using System.Runtime.InteropServices;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.DirectX;
using Windows.Graphics.Imaging;
using WinRT;

namespace DockWM.App;

// Capture one explicitly selected HWND. Never fall back to the monitor.
internal sealed class WindowFeed : IDisposable
{
    [DllImport("d3d11.dll")]
    static extern int D3D11CreateDevice(nint adapter,int type,nint software,uint flags,nint levels,
        uint count,uint sdk,out nint device,out int level,out nint context);
    [DllImport("d3d11.dll")]
    static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi,out nint device);

    [ComImport,Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICaptureInterop
    {
        nint CreateForWindow(nint hwnd,ref Guid iid);
    }

    static GraphicsCaptureItem Item(nint hwnd)
    {
        var interop=GraphicsCaptureItem.As<ICaptureInterop>();
        var iid=new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
        var ptr=interop.CreateForWindow(hwnd,ref iid);
        try {return GraphicsCaptureItem.FromAbi(ptr);}
        finally {Marshal.Release(ptr);}
    }

    static IDirect3DDevice CreateDevice()
    {
        int result=D3D11CreateDevice(0,1,0,32,0,0,7,out var d3d,out _,out var context);
        if(result<0) result=D3D11CreateDevice(0,5,0,32,0,0,7,out d3d,out _,out context);
        Marshal.ThrowExceptionForHR(result);
        nint dxgi=0,ptr=0;
        try
        {
            var iid=new Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(d3d,in iid,out dxgi));
            Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi,out ptr));
            return MarshalInterface<IDirect3DDevice>.FromAbi(ptr);
        }
        finally
        {
            if(ptr!=0)Marshal.Release(ptr);
            if(dxgi!=0)Marshal.Release(dxgi);
            Marshal.Release(context);
            Marshal.Release(d3d);
        }
    }

    const DirectXPixelFormat Format=DirectXPixelFormat.B8G8R8A8UIntNormalized;
    readonly IDirect3DDevice device;
    GraphicsCaptureItem item;
    Direct3D11CaptureFramePool pool;
    GraphicsCaptureSession session;
    long awaitingResize;
    Windows.Graphics.SizeInt32 size;
    public nint Source { get; }
    internal bool CapturesCursor=>session.IsCursorCaptureEnabled;
    public WindowFeed(nint hwnd)
    {
        if(!GraphicsCaptureSession.IsSupported())throw new NotSupportedException();
        Source=hwnd;
        item=Item(hwnd);
        device=CreateDevice();
        try
        {
            size=item.Size;
            pool=Direct3D11CaptureFramePool.CreateFreeThreaded(device,Format,2,size);
            StartSession();
        }
        catch {session?.Dispose();pool?.Dispose();device.Dispose();throw;}
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(session))]
    void StartSession()
    {
        session=pool.CreateCaptureSession(item);
        // The presenter points at the source, not at the shared preview.
        session.IsCursorCaptureEnabled=true;
        session.StartCapture();
    }

    public async Task<SoftwareBitmap?> ReadAsync()
    {
        var frame=pool.TryGetNextFrame();
        if(frame!=null)
        {
            var current=frame.ContentSize;
            bool resized=current.Width!=size.Width || current.Height!=size.Height;
            using(frame)
            {
                if(!resized)
                {
                    // A queued frame can report the new content size but still use
                    // the old texture. Only a matching surface ends resize recovery.
                    var surface=frame.Surface;
                    var texture=surface.Description;
                    if(texture.Width==size.Width && texture.Height==size.Height)
                    {
                        awaitingResize=0;
                        return await SoftwareBitmap.CreateCopyFromSurfaceAsync(surface);
                    }
                }
            }
            if(resized && current.Width>0 && current.Height>0)
            {
                size=current;
                pool.Recreate(device,Format,2,size);
                awaitingResize=Environment.TickCount64;
            }
            else if(awaitingResize==0)awaitingResize=Environment.TickCount64;
        }
        // A static source may not submit a fresh frame after resizing.
        if(awaitingResize!=0 && Environment.TickCount64-awaitingResize>400)
        {
            awaitingResize=0;
            session.Dispose();
            pool.Dispose();
            item=Item(Source);
            size=item.Size;
            pool=Direct3D11CaptureFramePool.CreateFreeThreaded(device,Format,2,size);
            StartSession();
        }
        return null;
    }
    public void Dispose(){session.Dispose();pool.Dispose();device.Dispose();}
}

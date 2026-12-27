using System.Runtime.InteropServices.WindowsRuntime;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DockWM.Core;
using static DockWM.App.Native;
using Forms=System.Windows.Forms;

namespace DockWM.App;

internal sealed partial class Program
{
    Presentation? presenter;
    void ConfigurePresentation(Forms.ContextMenuStrip menu)
    {
        var choose=new Forms.ToolStripMenuItem("Present a pane");
        var depth=new Forms.ToolStripMenuItem();
        menu.Items.Add(depth);
        depth.Click+=(_,_)=>presenter?.ToggleDepth();
        var pause=new Forms.ToolStripMenuItem("Pause presentation");
        var stop=new Forms.ToolStripMenuItem("Close presentation");
        menu.Items.Add(choose);
        menu.Items.Add(pause);
        menu.Items.Add(stop);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Opening+=(_,_)=>{
            foreach(var old in choose.DropDownItems.Cast<Forms.ToolStripItem>().ToArray())old.Dispose();
            choose.DropDownItems.Clear();
            int number=0;
            foreach(var pane in layout?.Leaves ?? Enumerable.Empty<Pane>())
            {
                if(pane.Active==0)continue;
                var id=pane.Id;
                var names=string.Join(" · ",pane.Tabs.Select(AppName)).Replace("&","&&");
                var entry=new Forms.ToolStripMenuItem($"{++number}. {names}"){Checked=presenter?.PanelId==id};
                entry.Click+=(_,_)=>Present(id);
                choose.DropDownItems.Add(entry);
            }
            if(number==0)choose.DropDownItems.Add("Hold Shift and drag a window to dock it first").Enabled=false;
            depth.Visible=pause.Visible=stop.Visible=presenter!=null;
            depth.Text=presenter?.Behind==true ? "Show presentation" : "Send presentation to back";
            pause.Text=presenter?.Paused==true ? "Resume presentation" : "Pause presentation";
        };
        pause.Click+=(_,_)=>presenter?.TogglePause();
        stop.Click+=(_,_)=>presenter?.Close();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
    static extern nint MinimizeForTest(nint h,int message,nint command,nint data);
    async Task<int> TestPresentation(nint a,nint b)
    {
        Window SampleWindow(nint h)=>(Window)HwndSource.FromHwnd(h)!.RootVisual;
        var one=SampleWindow(a);
        var two=SampleWindow(b);
        one.Content=two.Content=null;
        var full=WorkArea(Frame(b).Location);
        // A full-height source plus the presentation caption exceeds the normal
        // Windows tracking limit. A narrow pane exposes any resulting side bars.
        full.Width=Math.Min(full.Width,Math.Max(400,full.Height*7/9));
        Place(b,full);
        Place(a,Frame(b));
        one.Background=Brushes.Red;
        two.Background=Brushes.Blue;
        layout=new Pane(Frame(a),[a,b],a);
        var id=layout.Find(a)!.Id;
        Present(id);
        var output=presenter!;
        var handle=output.Handle;
        async Task<bool> WaitFor(nint h,int channel)
        {
            for(int i=0;i<80;i++)
            {
                await Task.Delay(100);
                if(output.Displayed==h && output.CenterPixel() is { Length:4 } pixel && pixel[channel]>200)return true;
            }
            return false;
        }
        if(!await WaitFor(a,2))return 81;
        await Task.Delay(250);
        Console.WriteLine($"Presentation {ClientSize(handle)} source {Frame(a).Size}");
        if(!output.IsNativeSize() || ClientSize(handle)!=Frame(a).Size)return 96;
        using var receiver=new WindowFeed(handle);
        async Task<bool> Receive(int channel)
        {
            for(int i=0;i<40;i++)
            {
                await Task.Delay(100);
                using var captured=await receiver.ReadAsync();
                if(captured==null)continue;
                int w=captured.PixelWidth,height=captured.PixelHeight;
                var data=new byte[w*height*4];
                captured.CopyToBuffer(data.AsBuffer());
                int center=((height/2)*w+w/2)*4;
                // Sample just inside the two native window borders as well as the center.
                int left=(height/2*w+4)*4;
                int right=(height/2*w+w-5)*4;
                if(data[center+channel]>200 && data[left+channel]>200 && data[right+channel]>200 &&
                   Frame(handle).Size==new System.Drawing.Size(w,height))return true;
                if(i%5==0)Console.WriteLine($"Receiver {w}x{height} BGR {data[center]} {data[center+1]} {data[center+2]}");
            }
            return false;
        }
        if(!await Receive(2))return 86;
        Console.WriteLine("Red source OK");
        var before=ClientSize(handle);
        MinimizeForTest(handle,0x112,0xf020,0);
        await Task.Delay(250);
        if(!output.Behind || IsIconic(handle) || ClientSize(handle)!=before)return 88;
        Console.WriteLine($"Minimize intercepted, output {before.Width} x {before.Height}");
        layout=layout.Select(b);
        if(!await WaitFor(b,0) || output.Handle!=handle)return 82;
        if(!await Receive(0))return 87;
        if(!output.Behind || IsIconic(handle) || !output.IsNativeSize())return 89;
        Console.WriteLine($"Background capture OK {ClientSize(handle)}");
        var cover=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            ShowActivated=false,ShowInTaskbar=false,Background=Brushes.Black,Width=10,Height=10};
        cover.Show();
        var outer=Bounds(handle);
        SetWindowPos(new WindowInteropHelper(cover).Handle,0,outer.Left-40,outer.Top-40,outer.Width+80,outer.Height+80,0x210);
        await Task.Delay(350);
        two.Background=Brushes.Lime;
        if(!await WaitFor(b,1) || !await Receive(1))return 92;
        cover.Close();
        Console.WriteLine("New frame while fully covered OK");
        var original=Frame(b);
        var smaller=original;
        smaller.Width/=2;
        smaller.Height/=2;
        foreach(var target in new[]{smaller,original,smaller})
        {
            Place(b,target);
            int channel=target==smaller ? 2 : 0;
            two.Background=channel==2 ? Brushes.Red : Brushes.Blue;
            if(!await WaitFor(b,channel))return 93;
            if(!await Receive(channel))return 94;
            if(!output.IsNativeSize() || ClientSize(handle)!=Frame(b).Size)return 95;
            Console.WriteLine($"Background resize OK {ClientSize(handle)}");
        }
        output.ToggleDepth();
        if(output.Behind || output.Handle!=handle)return 91;
        output.TogglePause();
        if(output.Displayed!=0)return 83;
        output.TogglePause();
        if(!await WaitFor(b,2))return 84;
        layout=null;
        await Task.Delay(400);
        if(output.Displayed!=0)return 85;
        output.Close();
        Console.WriteLine("Pause and pane removal OK");
        return 0;
    }

    void Present(Guid id)
    {
        if(presenter==null)
        {
            presenter=new Presentation(key=>layout?.Leaves.FirstOrDefault(p=>p.Id==key)?.Active ?? 0);
            presenter.Closed+=(_,_)=>presenter=null;
            presenter.Show();
        }
        presenter.Follow(id);
    }
}

internal sealed class Presentation : Window
{
    readonly Func<Guid,nint> resolve;
    readonly Image image=new(){Stretch=Stretch.Uniform};
    readonly TextBlock message=new(){Foreground=Brushes.White,FontSize=26,
        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(66)};
    WindowFeed? feed;
    WriteableBitmap? pixels;
    byte[] buffer=[];
    bool reading,closed;
    public Guid PanelId {get; private set;}
    public bool Paused {get; private set;}
    public nint Handle=>new WindowInteropHelper(this).Handle;
    internal nint Displayed {get; private set;}
    internal bool IsNativeSize()=>pixels!=null && ClientSize(Handle)==new System.Drawing.Size(pixels.PixelWidth,pixels.PixelHeight);
    internal byte[] CenterPixel()
    {
        if(pixels==null)return [];
        byte[] sample=new byte[4];
        pixels.CopyPixels(new Int32Rect(pixels.PixelWidth/2,pixels.PixelHeight/2,1,1),sample,4,0);
        return sample;
    }

    public Presentation(Func<Guid,nint> resolve)
    {
        this.resolve=resolve;
        Title="DockWM – Presentation";
        ResizeMode=ResizeMode.CanMinimize;
        UseLayoutRounding=true;
        SourceInitialized+=(_,_)=>HwndSource.FromHwnd(Handle)!.AddHook(WindowMessage);
        Activated+=(_,_)=>Behind=false;
        StateChanged+=(_,_)=>{
            if(WindowState==WindowState.Minimized)
                Dispatcher.InvokeAsync(()=>{if(!closed && WindowState==WindowState.Minimized)SendBehind();});
        };
        Width=Math.Min(1296,SystemParameters.WorkArea.Width*.8);
        Height=Width*9/16+32;
        Background=Brushes.Black;
        Content=new Grid{Children={image,message}};
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        timer.Tick+=async (_,_)=>await Tick();
        Closed+=(_,_)=>{closed=true;timer.Stop();Clear("");};
        PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Space && !e.IsRepeat)TogglePause();};
    }

    public bool Behind {get; private set;}
    System.Drawing.Size requestedOuter;

    [StructLayout(LayoutKind.Sequential)]
    struct MinMaxInfo
    {
        public System.Drawing.Point Reserved,MaxSize,MaxPosition,MinTrackSize,MaxTrackSize;
    }

    nint WindowMessage(nint hwnd,int message,nint wParam,nint lParam,ref bool handled)
    {
        const int WmGetMinMaxInfo=0x24;
        if(message==WmGetMinMaxInfo && !requestedOuter.IsEmpty)
        {
            // Allow the non-client area to extend beyond the monitor without
            // reducing the number of source pixels available to the receiver.
            var limits=Marshal.PtrToStructure<MinMaxInfo>(lParam);
            limits.MaxTrackSize.X=Math.Max(limits.MaxTrackSize.X,requestedOuter.Width);
            limits.MaxTrackSize.Y=Math.Max(limits.MaxTrackSize.Y,requestedOuter.Height);
            Marshal.StructureToPtr(limits,lParam,false);
            // WPF must also see the revised limits when it measures the image.
        }
        const int WmSysCommand=0x112, Minimize=0xf020;
        if(message==WmSysCommand && (wParam.ToInt64()&0xfff0)==Minimize)
        {
            handled=true;
            SendBehind();
        }
        return 0;
    }

    public void ToggleDepth()
    {
        if(!Behind){SendBehind();return;}
        Behind=false;
        SetWindowPos(Handle,0,0,0,0,0,0x203);
        Activate();
    }

    void SendBehind()
    {
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        var source=resolve(PanelId);
        if(source!=0 && IsWindow(source) && !IsIconic(source))SetForegroundWindow(source);
        Behind=true;
        if(pixels!=null)SizeOutput(pixels.PixelWidth,pixels.PixelHeight);
        else SetWindowPos(Handle,1,0,0,0,0,0x213);
    }

    // Work in physical pixels. Preserve the source resolution independently of
    // display scaling and do not minimize the HWND being captured by Teams.
    void SizeOutput(int width,int height)
    {
        var outer=Bounds(Handle);
        var client=ClientSize(Handle);
        if(client.IsEmpty)return;
        int w=width+outer.Width-client.Width;
        int h=height+outer.Height-client.Height;
        var work=WorkArea(outer.Location);
        int x=outer.Left,y=outer.Top;
        if(Behind && feed!=null)
        {
            var source=Frame(feed.Source);
            x=source.Left+(source.Width-w)/2;
            y=source.Top+(source.Height-h)/2;
        }
        else if(!work.IsEmpty)
        {
            x=Math.Clamp(x,work.Left,Math.Max(work.Left,work.Right-w));
            y=Math.Clamp(y,work.Top,Math.Max(work.Top,work.Bottom-h));
        }
        requestedOuter=new(w,h);
        SetWindowPos(Handle,Behind ? 1 : 0,x,y,w,h,Behind ? 0x210u : 0x214u);
    }

    public void Follow(Guid id)
    {
        PanelId=id;
        Paused=false;
        Clear("Connecting to pane…");
        timer.Start();
    }

    public void TogglePause()
    {
        if(Paused){Follow(PanelId);return;}
        Paused=true;
        timer.Stop();
        Clear("Presentation paused");
    }

    void Clear(string text)
    {
        image.Source=null;
        pixels=null;
        buffer=[];
        Displayed=0;
        message.Text=text;
        var old=feed;
        feed=null;
        old?.Dispose();
    }

    async Task Tick()
    {
        if(closed || Paused || reading)return;
        reading=true;
        WindowFeed? current=null;
        try
        {
            var h=resolve(PanelId);
            if(h==0 || !IsWindow(h) || h==Handle || IsIconic(h))
            {
                Clear(h==0 ? "Pane closed" : "Window unavailable");
                if(h==0)timer.Stop();
                return;
            }
            if(feed?.Source!=h)
            {
                Clear("Connecting to pane…");
                feed=new WindowFeed(h);
            }
            current=feed;
            using var bitmap=await current.ReadAsync();
            if(current!=feed || closed || Paused || resolve(PanelId)!=h || bitmap==null)return;
            int w=bitmap.PixelWidth, height=bitmap.PixelHeight;
            if(pixels==null || pixels.PixelWidth!=w || pixels.PixelHeight!=height)
            {
                SizeOutput(w,height);
                pixels=new WriteableBitmap(w,height,96,96,PixelFormats.Bgr32,null);
                buffer=new byte[checked(w*height*4)];
            }
            bitmap.CopyToBuffer(buffer.AsBuffer());
            pixels.WritePixels(new Int32Rect(0,0,w,height),buffer,w*4,0);
            image.Source=pixels;
            message.Text="";
            Displayed=h;
        }
        catch(Exception ex)
        {
            if(closed || Paused || (current!=null && current!=feed))return;
            Console.Error.WriteLine(ex);
            timer.Stop();
            Clear("Capture unavailable");
        }
        finally {reading=false;}
    }
}

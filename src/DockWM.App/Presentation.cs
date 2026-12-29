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
    Guid? highlightedPane;

    void HighlightPane(Guid id)
    {
        if(moving!=0 || floating!=null)return;
        var pane=docks.Active.SelectMany(t=>t.Leaves).FirstOrDefault(p=>p.Id==id);
        highlightedPane=pane?.Id;
        Render(pane?.Area ?? default,presentation:true);
    }

    void ClearHighlight(Guid? id=null)
    {
        if(highlightedPane==null || (id!=null && highlightedPane!=id))return;
        highlightedPane=null;
        if(moving==0 && floating==null)Render(default);
    }

    void ConfigurePresentation(Forms.ContextMenuStrip menu)
    {
        var choose=new Forms.ToolStripMenuItem("Present a pane");
        menu.Items.Add(choose);
        var stop=menu.Items.Add("Stop presenting",null,(_,_)=>presenter?.Close());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Opening+=(_,_)=>
        {
            stop.Available=presenter!=null;
            PopulatePresentationMenu(choose);
        };
        choose.DropDownClosed+=(_,_)=>ClearHighlight();
        menu.Closed+=(_,_)=>ClearHighlight();
    }

    void PopulatePresentationMenu(Forms.ToolStripMenuItem choose)
    {
        ClearHighlight();
        foreach(var old in choose.DropDownItems.Cast<Forms.ToolStripItem>().ToArray())old.Dispose();
        choose.DropDownItems.Clear();
        foreach(var pane in docks.Active.SelectMany(tree=>tree.Leaves))
        {
            if(pane.Active==0)continue;
            var id=pane.Id;
            var names=string.Join(" · ",pane.Tabs.Select(h=>tabNames.Get(h) ?? AppName(h))).Replace("&","&&");
            var entry=new Forms.ToolStripMenuItem(names){Checked=presenter?.PanelId==id};
            entry.MouseEnter+=(_,_)=>HighlightPane(id);
            entry.MouseLeave+=(_,_)=>ClearHighlight(id);
            entry.Click+=(_,_)=>{ClearHighlight();Present(id);};
            choose.DropDownItems.Add(entry);
        }
        if(choose.DropDownItems.Count==0)choose.DropDownItems.Add("Hold Shift and drag a window to dock it first").Enabled=false;
    }

    [DllImport("user32.dll")]
    static extern nint SendMessageW(nint window,int message,nint param,nint data);

    async Task<int> TestPresentation(nint a,nint b)
    {
        Window SampleWindow(nint h)=>(Window)HwndSource.FromHwnd(h)!.RootVisual;
        var one=SampleWindow(a);
        var two=SampleWindow(b);
        one.Content=two.Content=null;
        var full=WorkArea(Frame(b).Location);
        // A narrow full-height source exposes any side bars or scaling.
        full.Width=Math.Min(full.Width,Math.Max(400,full.Height*7/9));
        Place(b,full);
        Place(a,Frame(b));
        one.Background=Brushes.Red;
        two.Background=Brushes.Blue;
        var screen=docks.At(full.Location)!;
        var layout=new Pane(Frame(a),[a,b],a);
        docks.Set(screen,layout);
        var id=layout.Id;
        bool taskbar=false;
        Present(id,()=>taskbar);
        var output=presenter!;
        var handle=output.Handle;
        if(!Frame(handle).IntersectsWith(WorkArea(full.Location)))return 101;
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
        if(!output.IsNativeSize() || output.VideoSize!=Frame(a).Size)return 96;
        if(!output.CapturesCursor)return 97;
        using var receiver=new WindowFeed(handle);
        bool AtBottom()=>output.CapturesCursor && receiver.CapturesCursor &&
            Bounds(handle).Top==WorkArea(Frame(b).Location).Bottom-1;
        if(!AtBottom() || !output.Behind || output.CaptionHeight!=0 || IsIconic(handle))return 100;
        if(GetForegroundWindow()!=handle)return 108;
        Console.WriteLine("Presentation opens focused at the bottom, without controls, at source resolution OK");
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
                if(w!=output.VideoSize.Width || height!=output.VideoSize.Height)continue;
                if(output.Behind && data[(w*2+w/2)*4+channel]<=200)continue;
                if(data[center+channel]>200 && data[left+channel]>200 && data[right+channel]>200 &&
                   Frame(handle).Size==new System.Drawing.Size(w,height))return true;
                if(i%5==0)Console.WriteLine($"Receiver {w}x{height} BGR {data[center]} {data[center+1]} {data[center+2]}");
            }
            return false;
        }
        if(!await Receive(2))return 86;
        Console.WriteLine("Red source OK");
        // A sharing picker can activate the window and request a restore.
        one.Activate();
        await Task.Delay(150);
        if(GetForegroundWindow()==handle)return 111;
        output.Activate();
        SendMessageW(handle,0x112,0xf120,0);
        await Task.Delay(250);
        if(GetForegroundWindow()!=handle || !AtBottom() || !output.Behind || output.CaptionHeight!=0)return 112;
        Console.WriteLine("External activation and restore keep the shared window parked OK");
        // Clicking the already active taskbar button requests minimization.
        taskbar=true;
        SendMessageW(handle,0x112,0xf020,0);
        taskbar=false;
        await Task.Delay(250);
        if(output.Behind || AtBottom() || output.CaptionHeight==0 || output.Handle!=handle)return 109;
        var before=ClientSize(handle);
        var initial=Bounds(handle);
        one.Activate();
        await Task.Delay(250);
        if(output.Behind || output.Handle!=handle || Bounds(handle).Location!=initial.Location || GetForegroundWindow()==handle)return 102;
        Console.WriteLine("Changing focus leaves the preview in place OK");
        var now=Environment.TickCount64+2000;
        output.UpdateCaption(false,now);
        if(output.CaptionHeight!=0 || output.Behind || Frame(handle).Size!=before || Bounds(handle).Location!=initial.Location)return 104;
        output.UpdateCaption(true,now+50);
        if(output.CaptionHeight<=0 || output.Handle!=handle || ClientSize(handle)!=before || Bounds(handle)!=initial || GetForegroundWindow()==handle)return 105;
        output.UpdateCaption(false,now+100);
        if(output.CaptionHeight<=0)return 106;
        Console.WriteLine("Overlay hides and returns without taking focus or resizing the video OK");
        output.Activate();
        output.Caption.MinimizeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(250);
        if(!output.Behind || output.CaptionHeight!=0 || IsIconic(handle) || ClientSize(handle)!=before)return 88;
        if(!AtBottom() || GetForegroundWindow()==handle)return 107;
        Console.WriteLine($"Minimize intercepted, output {before.Width} x {before.Height}");
        docks.Set(screen,layout.Select(b));
        if(!await WaitFor(b,0) || output.Handle!=handle)return 82;
        if(!await Receive(0))return 87;
        if(!output.Behind || IsIconic(handle) || !output.IsNativeSize())return 89;
        if(!AtBottom())return 98;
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
            if(!output.IsNativeSize() || output.VideoSize!=Frame(b).Size)return 95;
            if(!AtBottom())return 99;
            Console.WriteLine($"Background resize OK {ClientSize(handle)}");
        }
        Console.WriteLine("Source cursor enabled and full image received without a title bar after resizing OK");
        // An inactive taskbar button activates the existing window.
        taskbar=true;
        output.Activate();
        await Task.Delay(150);
        taskbar=false;
        if(output.Behind || output.Handle!=handle || WorkArea(Frame(handle).Location).IsEmpty)return 91;
        var restored=Bounds(handle);
        two.Activate();
        await Task.Delay(250);
        if(output.Behind || Bounds(handle).Location!=restored.Location || GetForegroundWindow()==handle)return 103;
        Console.WriteLine("Restored preview stays in place after focus changes OK");
        PauseMissingDisplay(docks.Screens);
        if(output.Paused)return 111;
        PauseMissingDisplay(docks.Screens.Where(s=>s!=screen).ToArray());
        if(!output.Paused || output.Displayed!=0)return 83;
        Console.WriteLine("Missing source display pauses capture OK");
        output.TogglePause();
        if(!await WaitFor(b,2))return 84;
        docks.Set(screen,null);
        await Task.Delay(400);
        if(output.Displayed!=0)return 85;
        output.Caption.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(presenter!=null || IsWindow(handle))return 110;
        Console.WriteLine("Pause, pane removal and closing the preview OK");
        using var menu=new Forms.ContextMenuStrip();
        ConfigurePresentation(menu);
        var stop=menu.Items.Cast<Forms.ToolStripItem>().Single(item=>item.Text=="Stop presenting");
        menu.Show(full.Location);
        if(stop.Available)return 113;
        menu.Close();
        docks.Set(screen,layout);
        Present(id,()=>taskbar);
        output=presenter!;
        if(!await WaitFor(a,2))return 114;
        var preview=output.Handle;
        menu.Show(full.Location);
        if(!stop.Available || !stop.Enabled)return 115;
        stop.PerformClick();
        menu.Close();
        if(presenter!=null || IsWindow(preview) || output.Displayed!=0 || !IsWindow(a) || !IsWindow(b))return 116;
        menu.Show(full.Location);
        if(stop.Available)return 117;
        menu.Close();
        Console.WriteLine("Stop presenting closes only the preview and disappears from the tray menu OK");
        return 0;
    }

    void Present(Guid id,Func<bool>? overTaskbar=null)
    {
        if(presenter==null)
        {
            presenter=new Presentation(key=>docks.Active.SelectMany(t=>t.Leaves).FirstOrDefault(p=>p.Id==key)?.Active ?? 0,
                overTaskbar??PointerOverTaskbar);
            presenter.Closed+=(_,_)=>presenter=null;
        }
        presenter.Follow(id);
    }
}

internal sealed partial class PresentationCaption : DockPanel
{
    internal PresentationCaption()=>InitializeComponent();
}

internal sealed class Presentation : Window
{
    readonly Func<Guid,nint> resolve;
    readonly Image image=new(){Stretch=Stretch.Uniform};
    readonly TextBlock message=new(){Foreground=Brushes.White,FontSize=26,
        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(66)};
    readonly DispatcherTimer hover=new(){Interval=TimeSpan.FromMilliseconds(80)};
    long hideCaptionAt;
    WindowFeed? feed;
    WriteableBitmap? pixels;
    byte[] buffer=[];
    bool reading,closed;
    public Guid PanelId {get; private set;}
    public bool Paused {get; private set;}
    public nint Handle=>new WindowInteropHelper(this).Handle;
    internal nint Displayed {get; private set;}
    internal bool CapturesCursor=>feed?.CapturesCursor==true;
    internal PresentationCaption Caption {get;}=new();
    internal int CaptionHeight=>Caption.IsVisible ? (int)Caption.Height : 0;
    internal System.Drawing.Size VideoSize=>ClientSize(Handle);
    internal bool IsNativeSize()=>pixels!=null && VideoSize==new System.Drawing.Size(pixels.PixelWidth,pixels.PixelHeight);
    internal byte[] CenterPixel()
    {
        if(pixels==null)return [];
        byte[] sample=new byte[4];
        pixels.CopyPixels(new Int32Rect(pixels.PixelWidth/2,pixels.PixelHeight/2,1,1),sample,4,0);
        return sample;
    }

    readonly Func<bool> overTaskbar;

    public Presentation(Func<Guid,nint> resolve,Func<bool> overTaskbar)
    {
        this.resolve=resolve;
        this.overTaskbar=overTaskbar;
        Title="DockWM – Presentation";
        WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.CanMinimize;
        AllowsTransparency=true;
        UseLayoutRounding=true;
        SourceInitialized+=(_,_)=>HwndSource.FromHwnd(Handle)!.AddHook(WindowMessage);
        Activated+=(_,_)=>{if(Behind && restoreOnActivation && overTaskbar())RestorePreview();};
        StateChanged+=(_,_)=>{
            if(WindowState==WindowState.Minimized)
                Dispatcher.InvokeAsync(()=>{if(!closed && WindowState==WindowState.Minimized)SendBehind();});
        };
        Width=Math.Min(1296,SystemParameters.WorkArea.Width*.8);
        Height=Width*9/16;
        Background=Brushes.Black;
        Caption.MinimizeButton.Click+=(_,_)=>SendBehind();
        Caption.CloseButton.Click+=(_,_)=>Close();
        Caption.DragArea.MouseLeftButtonDown+=(_,_)=>DragMove();
        Content=new Grid{Children={image,message,Caption}};
        WindowStartupLocation=WindowStartupLocation.Manual;
        timer.Tick+=async (_,_)=>await Tick();
        hover.Tick+=(_,_)=>{
            if(Behind || Down(1) || !GetCursorPos(out var cursor))return;
            UpdateCaption(GetAncestor(WindowFromPoint(cursor),2)==Handle,Environment.TickCount64);
        };
        Closed+=(_,_)=>{closed=true;hover.Stop();timer.Stop();Clear("");};
        PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Space && !e.IsRepeat)TogglePause();};
    }

    public bool Behind {get; private set;}
    bool restoreOnActivation;
    internal void UpdateCaption(bool over,long now)
    {
        if(Behind)return;
        if(over)hideCaptionAt=now+500;
        else if(now<hideCaptionAt)return;
        SetCaption(over);
    }

    void SetCaption(bool visible)=>Caption.Visibility=visible ? Visibility.Visible : Visibility.Collapsed;

    bool positioned;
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
        const int WmSysCommand=0x112, Minimize=0xf020, Restore=0xf120;
        if(message==WmSysCommand)
        {
            var command=wParam.ToInt64()&0xfff0;
            if(Behind && (command==Restore || command==Minimize))
            {
                handled=true;
                // Teams can request SC_RESTORE when selecting the shared window.
                // Only a taskbar interaction should move the preview back on screen.
                if(restoreOnActivation && overTaskbar())
                {
                    RestorePreview();
                    Activate();
                }
            }
            else if(command==Minimize)
            {
                handled=true;
                SendBehind();
            }
        }
        return 0;
    }

    void RestorePreview()
    {
        if(!Behind)return;
        var video=VideoSize;
        Behind=false;
        SetCaption(true);
        hideCaptionAt=Environment.TickCount64+1500;
        positioned=false;
        SizeOutput(video.Width,video.Height);
    }

    void SendBehind()
    {
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        var source=resolve(PanelId);
        if(IsActive && source!=0 && IsWindow(source) && !IsIconic(source))SetForegroundWindow(source);
        var video=VideoSize;
        Behind=true;
        SetCaption(false);
        SizeOutput(video.Width,video.Height);
        SetWindowPos(Handle,1,0,0,0,0,0x213);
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
        var source=resolve(PanelId);
        var work=WorkArea(source!=0 ? Frame(source).Location : outer.Location);
        int x=outer.Left,y=outer.Top;
        if(!work.IsEmpty && (Behind || !positioned))
        {
            x=work.Left+Math.Max(0,(work.Width-w)/2);
            // Leave one row on the monitor for window pickers that filter off-screen windows.
            y=Behind ? work.Bottom-1 : Math.Max(work.Top,work.Bottom-h);
            positioned=true;
        }
        else if(!work.IsEmpty)
        {
            x=Math.Clamp(x,work.Left,Math.Max(work.Left,work.Right-w));
            y=Math.Clamp(y,work.Top,Math.Max(work.Top,work.Bottom-CaptionHeight));
        }
        requestedOuter=new(w,h);
        // A new capture size must not change the user's window order or focus.
        SetWindowPos(Handle,0,x,y,w,h,0x214);
    }

    public void Follow(Guid id)
    {
        PanelId=id;
        Paused=false;
        Clear("Connecting to pane…");
        if(!IsVisible)
        {
            // Start parked but active so the sharing picker sees a recent window.
            // Unlike a real minimize, the same HWND remains capturable.
            Behind=true;
            SetCaption(false);
            new WindowInteropHelper(this).EnsureHandle();
            var source=resolve(id);
            var initial=source!=0 ? Frame(source).Size : VideoSize;
            SizeOutput(initial.Width,initial.Height);
            Show();
            hover.Start();
            SizeOutput(initial.Width,initial.Height);
            Activate();
            // Only later activations should restore the parked preview.
            restoreOnActivation=true;
        }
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

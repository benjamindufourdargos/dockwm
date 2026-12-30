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

    void HighlightSelection(Guid? id)
    {
        if(id is {} pane){HighlightPane(pane);return;}
        if(highlightedPane==null)return;
        highlightedPane=null;
        if(moving==0 && floating==null)Render(default);
    }

    List<TrayItem> PaneChoices()
    {
        var choices=new List<TrayItem>();
        foreach(var pane in docks.Active.SelectMany(tree=>tree.Leaves))
        {
            if(pane.Active==0)continue;
            var id=pane.Id;
            var names=string.Join(" · ",pane.Tabs.Select(h=>tabNames.Get(h) ?? AppName(h))).Replace("&","&&");
            choices.Add(new(names,()=>presenter?.Follow(id),presenter?.PanelId==id,id));
        }
        if(choices.Count==0)choices.Add(new("Hold Shift and drag a window to dock it first"));
        return choices;
    }

    List<TrayItem> PresentationItems()
    {
        var items=new List<TrayItem>{new("Present a pane",Children:PaneChoices())};
        if(presenter is {Idle:false} or {NoDock:true})items.Add(new("Stop presenting",presenter.Stop));
        else if(presenter!=null && docks.Active.Any(t=>t.Leaves.Any(p=>p.Active!=0)))
            items.Add(new("Select pane on desktop",presenter.SelectOnDesktop));
        return items;
    }

    [DllImport("user32.dll")]
    internal static extern nint SendMessageW(nint window,int message,nint param,nint data);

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
        one.Activate();
        var cursor=layout.Area.Location;
        PreparePresentation(()=>taskbar,()=>cursor);
        var output=presenter!;
        var handle=output.Handle;
        if(!output.Idle || output.IsActive || output.CapturesCursor || !output.IsVisible ||
            output.Taskbar.ButtonVisible!=false)return 118;
        // A meeting app can start receiving the standby window before the user chooses a pane.
        using var receiver=new WindowFeed(handle);
        async Task<bool> ReceiveStandby()
        {
            for(int i=0;i<40;i++)
            {
                await Task.Delay(100);
                using var standby=await receiver.ReadAsync();
                if(standby is {PixelWidth:800,PixelHeight:450})return true;
            }
            return false;
        }
        if(!await ReceiveStandby())return 121;
        // Exercise the real HWND without moving the user's mouse or clicking their apps.
        void Pointer(int message,int x,int y)
        {
            var origin=new System.Drawing.Point();
            if(!ClientToScreen(handle,ref origin))throw new InvalidOperationException();
            SendMessageW(handle,message,0,((y-origin.Y)<<16)|(ushort)(x-origin.X));
        }
        int cx=layout.Area.Left+layout.Area.Width/2,cy=layout.Area.Top+layout.Area.Height/2;
        var split=layout.Remove(b)!.Insert(b,a,DockZone.Right);
        docks.Set(screen,split);
        // A picker can return focus briefly to its own window during activation.
        output.Activate();
        one.Activate();
        await Task.Delay(100);
        if(GetCapture()==handle || overlay.IsVisible)return 133;
        docks.Set(screen,null);
        output.Activate();
        await Task.Delay(200);
        var notice=Bounds(handle);
        var work=WorkArea(notice.Location);
        if(GetCapture()==handle || output.Taskbar.ButtonVisible!=true || !output.NoDock ||
            output.Behind || output.CaptionHeight==0 || output.CapturesCursor ||
            Math.Abs(notice.Left+notice.Right-work.Left-work.Right)>1 ||
            Math.Abs(notice.Top+notice.Bottom-work.Top-work.Bottom)>1)return 134;
        output.Caption.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(100);
        if(output.NoDock || !output.Behind || output.Taskbar.ButtonVisible!=false || output.Handle!=handle)return 136;
        one.Activate();
        output.Activate();
        await Task.Delay(200);
        if(!output.NoDock || !await ReceiveStandby())return 137;
        one.Activate();
        docks.Set(screen,layout);
        await Task.Delay(150);
        if(!output.NoDock || GetCapture()==handle || overlay.IsVisible || output.CapturesCursor)return 138;
        docks.Set(screen,split);
        await Task.Delay(150);
        if(!output.NoDock || Bounds(handle)!=notice || output.IsActive || output.Handle!=handle)return 139;
        output.Activate();
        await Task.Delay(200);
        if(GetCapture()!=handle || output.Taskbar.ButtonVisible!=true || output.NoDock ||
            !output.Behind || output.CaptionHeight!=0 || output.CapturesCursor)return 122;
        Console.WriteLine("Centered no-dock notice waits for focus after multiple layout changes OK");
        Console.WriteLine("Taskbar button available before pane selection OK");
        ReleaseCapture();
        await Task.Delay(150);
        if(GetCapture()!=handle || output.Taskbar.ButtonVisible!=true)return 135;
        Console.WriteLine("Mouse selection survives transient capture loss during activation OK");
        // Change only the sampled screen position. No WM_MOUSEMOVE or mouse button.
        cursor=new(cx-1,cy);
        await Task.Delay(100);
        if(highlightedPane!=id || !overlay.IsVisible || Bounds(surface)!=split.Find(a)!.Area)return 123;
        cursor=new(cx,cy);
        await Task.Delay(100);
        if(highlightedPane!=split.Find(b)!.Id || overlay.Background!=PresentationFill ||
            !overlay.IsVisible || Bounds(surface)!=split.Find(b)!.Area)return 124;
        cursor=new(cx,layout.Area.Bottom);
        await Task.Delay(100);
        if(overlay.IsVisible || highlightedPane!=null)return 130;
        cursor=new(cx,cy);
        Pointer(0x201,cx-1,cy);
        Pointer(0x202,cx,cy);
        if(GetCapture()==handle || overlay.IsVisible || !output.Idle || output.CapturesCursor ||
            output.Taskbar.ButtonVisible!=false)return 119;
        Console.WriteLine("Direct hover highlights panes, dragging across a divider cancels without capture OK");
        docks.Set(screen,layout);
        one.Activate();
        output.Activate();
        await Task.Delay(200);
        Pointer(0x202,cx,cy); // Release from the sharing picker, without a new press.
        Pointer(0x200,cx,cy);
        if(GetCapture()!=handle || highlightedPane!=id)return 126;
        var escape=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
            PresentationSource.FromVisual(output),Environment.TickCount,System.Windows.Input.Key.Escape)
            {RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent};
        output.RaiseEvent(escape);
        if(!escape.Handled || GetCapture()==handle || overlay.IsVisible || !output.Idle ||
            output.Taskbar.ButtonVisible!=false)return 127;
        SendMessageW(handle,0x112,0xf120,0); // SC_RESTORE on the already active standby window.
        await Task.Delay(200);
        Pointer(0x200,cx,cy);
        if(GetCapture()!=handle || highlightedPane!=id)return 128;
        one.Activate();
        if(GetCapture()==handle || overlay.IsVisible || !output.Idle)return 129;
        Console.WriteLine("Escape and focus loss release the mouse without presenting OK");
        PresentationItems().Single(i=>i.Text=="Select pane on desktop").Run!();
        await Task.Delay(200);
        Pointer(0x200,cx,cy);
        Pointer(0x201,cx,cy);
        Pointer(0x202,cx,cy);
        if(output.PanelId!=id || GetCapture()==handle || overlay.IsVisible || output.Taskbar.ButtonVisible!=true)return 125;
        Console.WriteLine("Direct click selects the pane and releases mouse capture OK");
        if(output.Handle!=handle)return 120;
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
        if(!output.Paused || output.Displayed!=0 || output.Taskbar.ButtonVisible!=true)return 83;
        Console.WriteLine("Missing source display pauses capture OK");
        output.TogglePause();
        if(!await WaitFor(b,2))return 84;
        docks.Set(screen,null);
        await Task.Delay(400);
        if(output.Displayed!=0 || !output.NoDock || output.CapturesCursor ||
            output.Taskbar.ButtonVisible!=true || !await ReceiveStandby())return 85;
        output.Caption.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(!output.Idle || output.Handle!=handle || !IsWindow(handle) || output.Taskbar.ButtonVisible!=false)return 110;
        Console.WriteLine("Pause, pane removal and returning to standby OK");
        if(PresentationItems().Count!=1)return 113;
        docks.Set(screen,layout);
        PresentationItems()[0].Children![0].Run!();
        if(!await WaitFor(a,2))return 114;
        var preview=output.Handle;
        var items=PresentationItems();
        if(items.Count!=2 || items[1].Text!="Stop presenting" || !items[0].Children![0].Checked ||
            output.Taskbar.ButtonVisible!=true)return 115;
        items[1].Run!();
        if(!output.Idle || preview!=handle || !IsWindow(preview) || output.Displayed!=0 ||
            output.CapturesCursor || !IsWindow(a) || !IsWindow(b))return 116;
        if(!await ReceiveStandby() || PresentationItems().Any(i=>i.Text=="Stop presenting") ||
            output.Taskbar.ButtonVisible!=false)return 117;
        Console.WriteLine("Taskbar button added during presentation and removed on stop with the same window OK");
        return 0;
    }

    void PreparePresentation(Func<bool> overTaskbar,Func<System.Drawing.Point>? cursor=null)
    {
        presenter=new Presentation(key=>docks.Active.SelectMany(t=>t.Leaves).FirstOrDefault(p=>p.Id==key)?.Active ?? 0,
            overTaskbar,docks,HighlightSelection,cursor ?? (()=>System.Windows.Forms.Cursor.Position));
        presenter.ShowStandby();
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
    public bool Idle=>PanelId==Guid.Empty;
    internal bool NoDock=>notice.Visibility==Visibility.Visible;
    readonly StackPanel notice=new()
    {
        Visibility=Visibility.Collapsed,VerticalAlignment=VerticalAlignment.Center,
        Margin=new Thickness(24,32,24,0),
        Children={
            new TextBlock{Text="No docked panes available",FontSize=26,FontWeight=FontWeights.SemiBold,
                Foreground=Brushes.White,TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text="Hold Shift and drag windows to dock them.\nReturn to this window to choose a pane.",
                FontSize=16,Foreground=Brushes.LightGray,Margin=new Thickness(0,14,0,0),
                TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap}
        }
    };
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

    readonly MonitorDocks docks;
    readonly Action<Guid?> highlight;
    readonly Func<System.Drawing.Point> cursorPosition;
    readonly DispatcherTimer selection=new(){Interval=TimeSpan.FromMilliseconds(20)};
    internal PresentationTaskbar Taskbar {get;}=new();
    bool choosing;
    long choiceDeadline;
    Guid? pressed;

    public Presentation(Func<Guid,nint> resolve,Func<bool> overTaskbar,MonitorDocks docks,
        Action<Guid?> highlight,Func<System.Drawing.Point> cursorPosition)
    {
        this.cursorPosition=cursorPosition;
        selection.Tick+=(_,_)=>TrackChoice();
        this.docks=docks;
        this.highlight=highlight;
        this.resolve=resolve;
        this.overTaskbar=overTaskbar;
        ShowActivated=false;
        Title="DockWM – Presentation";
        WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.CanMinimize;
        AllowsTransparency=true;
        UseLayoutRounding=true;
        SourceInitialized+=(_,_)=>HwndSource.FromHwnd(Handle)!.AddHook(WindowMessage);
        Activated+=(_,_)=>{
            if(Idle)RequestChoices();
            else if(Behind && restoreOnActivation && overTaskbar())RestorePreview();
        };
        Deactivated+=(_,_)=>{if(choosing)EndChoice();};
        StateChanged+=(_,_)=>{
            if(WindowState==WindowState.Minimized)
                Dispatcher.InvokeAsync(()=>{if(!closed && WindowState==WindowState.Minimized)SendBehind();});
        };
        Width=Math.Min(1296,SystemParameters.WorkArea.Width*.8);
        Height=Width*9/16;
        Background=Brushes.Black;
        Caption.MinimizeButton.Click+=(_,_)=>SendBehind();
        Caption.CloseButton.Click+=(_,_)=>Stop();
        Caption.DragArea.MouseLeftButtonDown+=(_,_)=>DragMove();
        Content=new Grid{Children={image,message,notice,Caption}};
        WindowStartupLocation=WindowStartupLocation.Manual;
        timer.Tick+=async (_,_)=>await Tick();
        hover.Tick+=(_,_)=>{
            if(Behind || Down(1) || !GetCursorPos(out var cursor))return;
            UpdateCaption(GetAncestor(WindowFromPoint(cursor),2)==Handle,Environment.TickCount64);
        };
        Closing+=(_,e)=>{e.Cancel=true;Stop();};
        Closed+=(_,_)=>{closed=true;hover.Stop();timer.Stop();Clear("");};
        PreviewKeyDown+=(_,e)=>{
            if(NoDock && e.Key==System.Windows.Input.Key.Escape){Stop();e.Handled=true;return;}
            if(selection.IsEnabled && e.Key==System.Windows.Input.Key.Escape){EndChoice();e.Handled=true;}
            if(e.Key==System.Windows.Input.Key.Space && !e.IsRepeat)TogglePause();
        };
    }

    public bool Behind {get; private set;}
    internal void SelectOnDesktop()
    {
        if(!Idle)return;
        Activate();
        RequestChoices();
    }

    internal void RequestChoices()
    {
        if(closed || selection.IsEnabled || !Idle)return;
        // WPF activation and the foreground handoff need not complete in the same turn.
        choiceDeadline=Environment.TickCount64+800;
        selection.Start();
    }

    // The parked window may receive clicks without the intervening WM_MOUSEMOVE messages.
    void TrackChoice()
    {
        if(!choosing)
        {
            if(closed || !Idle || (GetForegroundWindow()!=Handle && Environment.TickCount64>=choiceDeadline))
            {
                EndChoice();
                return;
            }
            if(GetForegroundWindow()!=Handle)return;
            if(Taskbar.ButtonVisible!=true)Taskbar.SetVisible(Handle,true);
            if(Down(1))return;
            if(!docks.Active.Any(t=>t.Leaves.Any(p=>p.Active!=0)))
            {
                ShowNoDock();
                return;
            }
            if(NoDock)
            {
                HideNotice();
                message.Text="Waiting for a pane";
                Behind=true;
                SetCaption(false);
                SizeOutput(800,450);
            }
            SetCapture(Handle);
            choosing=GetCapture()==Handle;
            if(!choosing)return;
        }
        if(GetCapture()!=Handle || GetForegroundWindow()!=Handle){EndChoice();return;}
        highlight(docks.OccupiedPaneAt(cursorPosition())?.Id);
    }

    void EndChoice(bool presenting=false)
    {
        if(!selection.IsEnabled)return;
        selection.Stop();
        if(choosing)
        {
            choosing=false;
            pressed=null;
            if(GetCapture()==Handle)ReleaseCapture();
            highlight(null);
        }
        if(!presenting && !closed && Idle)Taskbar.SetVisible(Handle,false);
    }

    bool PickPane(int message,nint param)
    {
        const int Move=0x200,LeftDown=0x201,LeftUp=0x202,RightDown=0x204,RightUp=0x205,
            CancelMode=0x1f,CaptureChanged=0x215;
        if(message is CancelMode or CaptureChanged)
        {
            // A picker can release the mouse after handing us the foreground.
            // Retry on the next timer tick, never during WM_CAPTURECHANGED.
            if(pressed==null && Environment.TickCount64<choiceDeadline && GetForegroundWindow()==Handle)
            {
                choosing=false;
                highlight(null);
            }
            else EndChoice();
            return false;
        }
        if(message==RightDown){pressed=null;return true;}
        if(message==RightUp){EndChoice();return true;}
        if(message==Move)return true;
        if(message is not (LeftDown or LeftUp))return false;
        // Captured mouse messages use signed coordinates relative to the parked window.
        var point=new System.Drawing.Point((short)param,(short)(param>>16));
        var id=ClientToScreen(Handle,ref point) ? docks.OccupiedPaneAt(point)?.Id : null;
        if(message==LeftUp)
        {
            if(pressed==null)return true; // Ignore the release that activated DockWM.
            var start=pressed;
            if(id is {} pane && pane==start)Follow(pane);
            else EndChoice();
        }
        else
        {
            pressed=id ?? Guid.Empty;
            highlight(id);
        }
        return true;
    }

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
        // Explorer can create the initial button asynchronously or after a restart.
        if(message!=0 && message==Taskbar.ButtonCreated && Idle && !NoDock && !selection.IsEnabled)
        {
            Dispatcher.InvokeAsync(()=>{if(!closed && Idle && !NoDock && !selection.IsEnabled)Taskbar.SetVisible(Handle,false);});
        }
        if(choosing && PickPane(message,lParam)){handled=true;return 0;}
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
                if(Idle)
                {
                    if(command==Restore || overTaskbar())SelectOnDesktop();
                    return 0;
                }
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
            y=Behind ? work.Bottom-1 : NoDock ? work.Top+Math.Max(0,(work.Height-h)/2) :
                Math.Max(work.Top,work.Bottom-h);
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

    void ShowNoDock()
    {
        // Stop polling. Only a new activation should check the rebuilt layout.
        selection.Stop();
        if(NoDock && !Behind)return;
        timer.Stop();
        hover.Stop();
        Paused=true;
        PanelId=Guid.Empty;
        Clear("");
        notice.Visibility=Visibility.Visible;
        Caption.MinimizeButton.Visibility=Visibility.Collapsed;
        SetCaption(true);
        Behind=false;
        positioned=false;
        SizeOutput(800,450);
    }

    void HideNotice()
    {
        notice.Visibility=Visibility.Collapsed;
        Caption.MinimizeButton.Visibility=Visibility.Visible;
    }

    public void ShowStandby()
    {
        new WindowInteropHelper(this).EnsureHandle();
        Behind=true;
        SetCaption(false);
        SizeOutput(800,450);
        Show();
        Stop();
    }

    public void Stop()
    {
        EndChoice();
        HideNotice();
        timer.Stop();
        hover.Stop();
        Paused=true;
        Clear("Waiting for a pane");
        SendBehind();
        PanelId=Guid.Empty;
        Taskbar.SetVisible(Handle,false);
        SizeOutput(800,450);
    }

    public void Follow(Guid id)
    {
        EndChoice(presenting:true);
        HideNotice();
        bool starting=Idle;
        PanelId=id;
        Paused=false;
        Clear("Connecting to pane…");
        if(starting)
        {
            if(Taskbar.ButtonVisible!=true)Taskbar.SetVisible(Handle,true);
            // Start parked but active so the sharing picker sees a recent window.
            // Unlike a real minimize, the same HWND remains capturable.
            Behind=true;
            SetCaption(false);
            restoreOnActivation=false;
            var source=resolve(id);
            var initial=source!=0 ? Frame(source).Size : VideoSize;
            SizeOutput(initial.Width,initial.Height);
            hover.Start();
            Activate();
            // Only later activations should restore the parked preview.
            restoreOnActivation=true;
        }
        timer.Start();
    }

    public void TogglePause()
    {
        if(Idle)return;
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
                if(h==0 && !docks.Active.Any(t=>t.Leaves.Any(p=>p.Active!=0)))
                {
                    ShowNoDock();
                    return;
                }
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

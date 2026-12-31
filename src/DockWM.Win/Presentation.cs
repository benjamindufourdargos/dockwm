using System.Runtime.InteropServices.WindowsRuntime;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DockWM.Core;
using static DockWM.Win.Native;

namespace DockWM.Win;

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

    TrayItem? StopPresentationItem()=>presenter is {Idle:false} or {NoDock:true}
        ? new("Stop presenting",presenter.Stop) : null;

    [DllImport("user32.dll")]
    internal static extern nint SendMessageW(nint window,int message,nint param,nint data);

    void PreparePresentation(Func<bool> overTaskbar,Func<System.Drawing.Point>? cursor=null,Func<bool>? leftHeld=null)
    {
        presenter=new Presentation(overTaskbar,docks,HighlightSelection,cursor ?? (()=>System.Windows.Forms.Cursor.Position),leftHeld ?? (()=>Down(1)));
        presenter.SelectionCancelled+=()=>PreparePresentation(overTaskbar,cursor,leftHeld);
        presenter.ShowStandby();
    }
}

internal sealed partial class PresentationCaption : DockPanel
{
    internal PresentationCaption()=>InitializeComponent();
}

internal sealed class Presentation : Window
{
    readonly PresentationSession session = new();
    nint SourceHandle => session.Resolve(docks.Active).Window;
    internal void Merging(Guid from, Guid into)
    {
        if(Idle)return;
        session.Merging(from,into);
        if(Idle)Stop();
    }
    readonly Image image=new(){Stretch=Stretch.Uniform};
    readonly TextBlock message=new(){Foreground=Brushes.White,FontSize=26,
        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(66)};
    readonly DispatcherTimer hover=new(){Interval=TimeSpan.FromMilliseconds(80)};
    long hideCaptionAt;
    WindowFeed? feed;
    WriteableBitmap? pixels;
    byte[] buffer=[];
    bool reading,closed,retiring;
    internal event Action? SelectionCancelled;
    public Guid PanelId => session.PanelId ?? Guid.Empty;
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
    readonly WindowsPanePicker picker;
    internal PresentationTaskbar Taskbar {get;}=new();

    public Presentation(Func<bool> overTaskbar,MonitorDocks docks,Action<Guid?> highlight,
        Func<System.Drawing.Point> cursorPosition,Func<bool> leftHeld)
    {
        this.docks=docks;
        picker=new WindowsPanePicker(docks,cursorPosition,
            leftHeld,highlight,PrepareChoice,CompleteChoice);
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
        Deactivated+=(_,_)=>picker.LostFocus();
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
        Closing+=(_,e)=>{if(!retiring){e.Cancel=true;Stop();}};
        Closed+=(_,_)=>{closed=true;picker.Stop();hover.Stop();timer.Stop();Clear("");};
        PreviewKeyDown+=(_,e)=>{
            if(NoDock && e.Key==System.Windows.Input.Key.Escape){Stop();e.Handled=true;return;}
            if(picker.Active && e.Key==System.Windows.Input.Key.Escape){picker.Cancel();e.Handled=true;}
        };
    }

    public bool Behind {get; private set;}
    void SelectOnDesktop()
    {
        if(!Idle)return;
        Activate();
        RequestChoices();
    }

    internal void RequestChoices()
    {
        if(!closed && !retiring && Idle)picker.Start(Handle);
    }

    bool PrepareChoice()
    {
        if(Taskbar.ButtonVisible!=true)Taskbar.SetVisible(Handle,true);
        if(!docks.HasOccupiedPanes)
        {
            ShowNoDock();
            return false;
        }
        if(NoDock)
        {
            HideNotice();
            message.Text="Waiting for a pane";
            Behind=true;
            SetCaption(false);
            SizeOutput(800,450);
        }
        return true;
    }

    void CompleteChoice(Guid? pane)
    {
        if(closed || retiring || !Idle)return;
        if(pane is {} id)
        {
            Follow(id);
            return;
        }
        // A meeting can still be capturing the standby HWND. Destroy it before
        // advertising another target, outside the activation or mouse callback.
        retiring=true;
        Taskbar.SetVisible(Handle,false);
        Dispatcher.InvokeAsync(()=>
        {
            if(closed || Dispatcher.HasShutdownStarted)return;
            Close();
            SelectionCancelled?.Invoke();
        });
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
        if(message!=0 && message==Taskbar.ButtonCreated && Idle && !NoDock && !picker.Active)
        {
            Dispatcher.InvokeAsync(()=>{if(!closed && Idle && !NoDock && !picker.Active)Taskbar.SetVisible(Handle,false);});
        }
        if(picker.HandleMessage(message)){handled=true;return 0;}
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
        var source=SourceHandle;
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
        var source=SourceHandle;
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
        picker.Stop();
        if(NoDock && !Behind)return;
        timer.Stop();
        hover.Stop();
        session.Stop();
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
        picker.Cancel();
        HideNotice();
        timer.Stop();
        hover.Stop();
        Clear("Waiting for a pane");
        SendBehind();
        session.Stop();
        Taskbar.SetVisible(Handle,false);
        SizeOutput(800,450);
    }

    public void Follow(Guid id)
    {
        picker.Stop();
        HideNotice();
        bool starting=Idle;
        session.Start(id);
        Clear("Connecting to pane…");
        if(starting)
        {
            if(Taskbar.ButtonVisible!=true)Taskbar.SetVisible(Handle,true);
            // Start parked but active so the sharing picker sees a recent window.
            // Unlike a real minimize, the same HWND remains capturable.
            Behind=true;
            SetCaption(false);
            restoreOnActivation=false;
            var source=SourceHandle;
            var initial=source!=0 ? Frame(source).Size : VideoSize;
            SizeOutput(initial.Width,initial.Height);
            hover.Start();
            Activate();
            // Only later activations should restore the parked preview.
            restoreOnActivation=true;
        }
        timer.Start();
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
        if(closed || Idle || reading)return;
        reading=true;
        WindowFeed? current=null;
        try
        {
            var h=session.FollowAll(docks.Active).Window;
            if(h==0 || !IsWindow(h) || h==Handle || IsIconic(h))
            {
                if(h==0 && !docks.HasOccupiedPanes)
                {
                    ShowNoDock();
                    return;
                }
                if(h==0)Stop();
                else Clear("Window unavailable");
                return;
            }
            if(feed?.Source!=h)
            {
                Clear("Connecting to pane…");
                feed=new WindowFeed(h);
            }
            current=feed;
            using var bitmap=await current.ReadAsync();
            if(current!=feed || closed || Idle || SourceHandle!=h || bitmap==null)return;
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
            if(closed || Idle || (current!=null && current!=feed))return;
            Console.Error.WriteLine(ex);
            timer.Stop();
            Clear("Capture unavailable");
        }
        finally {reading=false;}
    }
}

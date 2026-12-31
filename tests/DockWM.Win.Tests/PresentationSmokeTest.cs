using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using DockWM.Core;
using static DockWM.Win.Native;

namespace DockWM.Win;

internal sealed partial class DesktopScenario
{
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
        bool leftHeld=false;
        PreparePresentation(()=>taskbar,()=>cursor,()=>leftHeld);
        var output=presenter!;
        var handle=output.Handle;
        if(!output.Idle || output.IsActive || output.CapturesCursor || !output.IsVisible ||
            output.Taskbar.ButtonVisible!=false)return 118;
        // A meeting app can start receiving the standby window before the user chooses a pane.
        using var initialReceiver=new WindowFeed(handle);
        async Task<bool> ReceiveStandby(WindowFeed receiver)
        {
            for(int i=0;i<40;i++)
            {
                await Task.Delay(100);
                using var standby=await receiver.ReadAsync();
                if(standby is {PixelWidth:800,PixelHeight:450})return true;
            }
            return false;
        }
        if(!await ReceiveStandby(initialReceiver))return 121;
        // Exercise the real HWND without moving the user's mouse or clicking their apps.
        void Pointer(int message,int x,int y)
        {
            cursor=new(x,y);
            var origin=new System.Drawing.Point();
            if(!ClientToScreen(handle,ref origin))throw new InvalidOperationException();
            SendMessageW(handle,message,0,((y-origin.Y)<<16)|(ushort)(x-origin.X));
        }
        async Task<bool> Replaced()
        {
            for(int i=0;i<40 && output==presenter;i++)await Task.Delay(25);
            if(IsWindow(handle) || presenter==null || output==presenter)return false;
            output=presenter;
            handle=output.Handle;
            return IsWindow(handle) && output.Idle && output.Taskbar.ButtonVisible==false;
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
        for(int i=0;i<40 && !output.NoDock;i++)await Task.Delay(25);
        var notice=Bounds(handle);
        var work=WorkArea(notice.Location);
        if(GetCapture()==handle || output.Taskbar.ButtonVisible!=true || !output.NoDock ||
            output.Behind || output.CaptionHeight==0 || output.CapturesCursor ||
            Math.Abs(notice.Left+notice.Right-work.Left-work.Right)>1 ||
            Math.Abs(notice.Top+notice.Bottom-work.Top-work.Bottom)>1){
            Console.WriteLine($"Notice {notice}, work {work}, active {output.IsActive}, no dock {output.NoDock}, button {output.Taskbar.ButtonVisible}");
            return 134;
        }
        output.Caption.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(100);
        if(output.NoDock || !output.Behind || output.Taskbar.ButtonVisible!=false || output.Handle!=handle)return 136;
        one.Activate();
        output.Activate();
        await Task.Delay(200);
        if(!output.NoDock || !await ReceiveStandby(initialReceiver))return 137;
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
        if(!await Replaced())return 144;
        one.Activate();
        output.Activate();
        await Task.Delay(200);
        leftHeld=true;
        SendMessageW(handle,0x1f,0,0);
        one.Activate();
        cursor=new(cx-1,cy);
        leftHeld=false;
        await Task.Delay(100);
        if(!output.Idle || output.Taskbar.ButtonVisible!=false || !await Replaced())return 140;
        cursor=new(cx,cy);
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
            output.Taskbar.ButtonVisible!=false || !await Replaced())return 127;
        output.Activate();
        SendMessageW(handle,0x112,0xf120,0);
        await Task.Delay(200);
        Pointer(0x200,cx,cy);
        if(GetCapture()!=handle || highlightedPane!=id)return 128;
        one.Activate();
        if(GetCapture()==handle || overlay.IsVisible || !output.Idle)return 129;
        if(!await Replaced())return 145;
        output.Activate();
        await Task.Delay(200);
        Pointer(0x204,cx,cy);
        Pointer(0x205,cx,cy);
        if(!await Replaced())return 146;
        Console.WriteLine("Cancellation destroys the shared HWND and offers a fresh target OK");
        using var receiver=new WindowFeed(handle);
        if(!await ReceiveStandby(receiver))return 147;
        output.Activate();
        await Task.Delay(200);
        Pointer(0x200,cx,cy);
        // The parked window can report client coordinates outside the highlighted pane.
        SendMessageW(handle,0x201,0,0);
        Pointer(0x202,cx,cy);
        if(output.PanelId!=id || GetCapture()==handle || overlay.IsVisible || output.Taskbar.ButtonVisible!=true)return 125;
        Console.WriteLine("Direct click selects the pane and releases mouse capture OK");
        output.Stop();
        one.Activate();
        output.Activate();
        await Task.Delay(200);
        if(highlightedPane!=id)return 141;
        leftHeld=true;
        SendMessageW(handle,0x1f,0,0);
        one.Activate();
        await Task.Delay(60);
        if(!output.Idle || output.Taskbar.ButtonVisible!=true)return 142;
        leftHeld=false;
        await Task.Delay(150);
        if(output.PanelId!=id || overlay.IsVisible || output.Taskbar.ButtonVisible!=true)return 143;
        Console.WriteLine("Click survives WM_CANCELMODE and focus loss until release OK");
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
        void PressSpace()=>output.RaiseEvent(new System.Windows.Input.KeyEventArgs(
            System.Windows.Input.Keyboard.PrimaryDevice,HwndSource.FromHwnd(handle)!,
            Environment.TickCount,System.Windows.Input.Key.Space)
            { RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent });
        PressSpace();
        if(output.Idle || output.Displayed!=b)return 118;
        StopIfDisplayMissing(docks.Screens);
        if(output.Idle)return 111;
        var selected=output.PanelId;
        StopIfDisplayMissing(docks.Screens.Where(s=>s!=screen).ToArray());
        if(!output.Idle || output.Displayed!=0 || output.Taskbar.ButtonVisible!=false ||
            output.CapturesCursor || StopPresentationItem()!=null)return 83;
        StopIfDisplayMissing(docks.Screens);
        PressSpace();
        if(!output.Idle || !await ReceiveStandby(receiver))return 119;
        Console.WriteLine("Missing source display stops capture, reconnect and Space keep standby OK");
        output.Follow(selected);
        if(!await WaitFor(b,2))return 84;
        docks.Set(screen,null);
        await Task.Delay(400);
        if(output.Displayed!=0 || !output.NoDock || output.CapturesCursor ||
            output.Taskbar.ButtonVisible!=true || !await ReceiveStandby(receiver))return 85;
        output.Caption.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(!output.Idle || output.Handle!=handle || !IsWindow(handle) || output.Taskbar.ButtonVisible!=false)return 110;
        Console.WriteLine("Pane removal and returning to standby OK");
        if(StopPresentationItem()!=null)return 113;
        docks.Set(screen,layout);
        output.Follow(layout.Id);
        if(!await WaitFor(a,2))return 114;
        var preview=output.Handle;
        var stop=StopPresentationItem();
        if(stop?.Text!="Stop presenting" || output.Taskbar.ButtonVisible!=true)return 115;
        stop.Run!();
        if(!output.Idle || preview!=handle || !IsWindow(preview) || output.Displayed!=0 ||
            output.CapturesCursor || !IsWindow(a) || !IsWindow(b))return 116;
        if(!await ReceiveStandby(receiver) || StopPresentationItem()!=null ||
            output.Taskbar.ButtonVisible!=false)return 117;
        Console.WriteLine("Taskbar button added during presentation and removed on stop with the same window OK");
        output.Follow(layout.Id);
        if(!await WaitFor(a,2))return 130;
        taskbar=true;
        var oldOutput=output;
        SendMessageW(handle,0x112,0xf060,0); // WM_SYSCOMMAND / SC_CLOSE
        oldOutput.RequestChoices(); // late foreground notification for the closing window
        if(!await Replaced())return 131;
        await Task.Delay(150);
        if(highlightedPane!=null || overlay.IsVisible || GetCapture()==handle ||
           output.IsActive || output.Taskbar.ButtonVisible!=false || oldOutput.CapturesCursor)return 132;
        using var freshReceiver=new WindowFeed(handle);
        if(!await ReceiveStandby(freshReceiver))return 133;
        Console.WriteLine("Taskbar close ignores late activation and creates an inactive standby window OK");
        bool PressEscape()
        {
            var key=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                HwndSource.FromHwnd(handle)!,Environment.TickCount,System.Windows.Input.Key.Escape)
                {RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent};
            output.RaiseEvent(key);
            return key.Handled;
        }
        taskbar=false;
        output.Follow(layout.Id);
        if(!await WaitFor(a,2))return 151;
        one.Activate();
        await Task.Delay(150);
        if(output.IsActive || PressEscape() || output.Idle)return 152;
        output.Activate();
        await Task.Delay(150);
        var previous=output;
        if(!output.IsActive || !PressEscape() || !await Replaced())return 153;
        await Task.Delay(150);
        if(previous.CapturesCursor || previous.Displayed!=0 || output.IsActive ||
           highlightedPane!=null || overlay.IsVisible || output.Taskbar.ButtonVisible!=false)return 154;
        Console.WriteLine("Escape closes only the focused presentation and leaves selection inactive OK");
        return 0;
    }
}

internal static class FrameChecks
{
    internal static bool IsNativeSize(this Presentation output)=>output.FramePixels!=null && output.VideoSize==new System.Drawing.Size(output.FramePixels.PixelWidth,output.FramePixels.PixelHeight);
    internal static byte[] CenterPixel(this Presentation output)
    {
        if(output.FramePixels==null)return [];
        byte[] sample=new byte[4];
        output.FramePixels.CopyPixels(new Int32Rect(output.FramePixels.PixelWidth/2,output.FramePixels.PixelHeight/2,1,1),sample,4,0);
        return sample;
    }
}

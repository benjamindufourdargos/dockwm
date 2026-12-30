using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DockWM.Core;
using Forms = System.Windows.Forms;
using Rectangle = System.Drawing.Rectangle;
using static DockWM.App.Native;

namespace DockWM.App;

internal sealed partial class Program
{
    readonly Application app = new(){ShutdownMode=ShutdownMode.OnExplicitShutdown};
    readonly DispatcherTimer timer = new(){Interval=TimeSpan.FromMilliseconds(20)};
    static readonly Brush DockFill=new SolidColorBrush(Color.FromArgb(78,36,132,255));
    static readonly Brush PresentationFill=new SolidColorBrush(Color.FromArgb(56,255,190,32));
    readonly Window overlay = new(){
        WindowStyle=WindowStyle.None, AllowsTransparency=true, ShowActivated=false,
        Topmost=true, ShowInTaskbar=false, ResizeMode=ResizeMode.NoResize,
        Background=DockFill,
        Content=new Border { BorderBrush=Brushes.DodgerBlue, BorderThickness=new Thickness(3) },
        IsHitTestVisible=false, Width=1, Height=1
    };
    HashSet<nint>? demo;
    nint moving, surface;
    Rectangle initial;

    [STAThread]
    static int Main(string[] args)
    {
        SetProcessDpiAwarenessContext(-4);
#if DOCKWM_MSI
        if(args is ["--update-action",var uri])return UpdateToast.Activate(uri);
        if(args.Contains("--update-action"))return 1;
#endif
        using var mutex=new Mutex(true,(args.Contains("--smoke") || args.Contains("--test-share")) ? @"Local\DockWM.Smoke" : @"Local\DockWM.Preview",out bool first);
        if(!first){Console.WriteLine("DockWM is already running.");return 1;}
#if DOCKWM_MSI
        if(args.Length==0)
        {
            UpdateToast.Identify();
            if(PendingUpdate.Resume())return 0;
        }
#endif
        return new Program().Run(args.Contains("--demo"),args.Contains("--smoke"),args.Contains("--test-share"));
    }

    int Run(bool demoMode,bool smoke,bool testShare)
    {
        LoadAppCatalog();
        surface=new WindowInteropHelper(overlay).EnsureHandle();
        // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT
        SetStyle(surface,-20,Style(surface,-20)|0x080000A0);
        // Complete WPF's first Show before a tray menu owns mouse capture.
        // Keep this one-pixel initialization invisible and non-activating.
        overlay.Opacity=0;
        overlay.Show();
        overlay.Hide();
        overlay.Opacity=1;
        timer.Tick+=(_,_)=>Update();
        EventProc callback=OnEvent;
        var hook=SetWinEventHook(10,11,0,callback,0,0,0);
        if(hook==0){Console.Error.WriteLine("Failed to register the Win32 event hook.");return 2;}
        EventProc lifecycle=OnWindowLifecycle;
        var lifecycleHook=SetWinEventHook(0x8001,0x8002,0,lifecycle,0,0,0);
        EventProc focus=OnFocus;
        var focusHook=SetWinEventHook(3,3,0,focus,0,0,0);
        Console.CancelKeyPress+=(_,e)=>{e.Cancel=true;app.Dispatcher.InvokeAsync(()=>app.Shutdown());};
        try
        {
            using var menu=new TrayMenu();
            if(demoMode || smoke || testShare)
            {
                demo=[];
                var area=SystemParameters.WorkArea;
                double x=area.Left+area.Width*.025, y=area.Top+area.Height*.06;
                double w=area.Width*.27, h=area.Height*.26;
                var a=Sample("A   •   Column","1. Shift-drag this window to the left edge of the screen.",x,y,w,h);
                var b=Sample("B   •   Workspace","2. Shift-drag this window into the empty half.",area.Left+area.Width*.33,y,area.Width*.64,area.Height*.86);
                var c=Sample("C   •   Pane","3. Shift-drag this window to the bottom of the right pane.",x,y+area.Height*.30,w,h);
                var d=Sample("D   •   Tab","4. Shift-drag this window to the center of C.",x,y+area.Height*.60,w,h);
                if(testShare)app.Dispatcher.InvokeAsync(async ()=>{
                    try {app.Shutdown(await TestPresentation(a,b));}
                    catch(Exception ex){Console.Error.WriteLine(ex);app.Shutdown(90);}
                },DispatcherPriority.ApplicationIdle);
                else if(smoke) app.Dispatcher.InvokeAsync(()=>{
                    app.Shutdown(Smoke(a,b,c,d));
                },DispatcherPriority.ApplicationIdle);
            }
            Console.WriteLine(demoMode ? "Demo windows A, B, C and D. Press Ctrl+C to quit." : "DockWM is running. Press Ctrl+C to quit.");
            Console.WriteLine("Hold Shift and drag a title bar. Drop on an edge to split or in the center to add a tab.");
            var version=typeof(Program).Assembly.GetName().Version!.ToString(3);
#if DOCKWM_MSI
            var title=$"DockWM v{version} (MSI)";
#else
            var title=$"DockWM v{version} (local build)";
#endif
            ConfigureScreens(smoke || testShare);
            if(!testShare)PreparePresentation(PointerOverTaskbar);
            using var icon=new System.Drawing.Icon(typeof(Program).Assembly.GetManifestResourceStream("DockWM.ico")!,Forms.SystemInformation.SmallIconSize);
            using var tray = new Forms.NotifyIcon
            {
                Text = "DockWM — Shift + drag",
                Icon = icon,
                Visible = !demoMode && !smoke
            };
#if DOCKWM_MSI
            using var updates=demoMode || smoke || testShare ? null : new UpdateMenu(tray,()=>app.Shutdown());
#else
            UpdateMenu? updates=null;
#endif
            tray.MouseClick+=(_,e)=>
            {
                if(e.Button is not (Forms.MouseButtons.Left or Forms.MouseButtons.Right))return;
                var items=new List<TrayItem>{new(title),new("View on GitHub",OpenRepository),TrayItem.Separator};
                if(StopPresentationItem() is {} stop)
                {
                    items.Add(stop);
                    items.Add(TrayItem.Separator);
                }
                updates?.AddTo(items);
                items.Add(new("Quit DockWM",()=>{if(updates!=null)updates.Quit();else app.Shutdown();}));
                menu.Show(Forms.Cursor.Position,items);
            };
            return app.Run();
        }
        finally { UnhookWinEvent(focusHook); GC.KeepAlive(focus); UnhookWinEvent(lifecycleHook); GC.KeepAlive(lifecycle); UnhookWinEvent(hook); GC.KeepAlive(callback); }
    }

    static void OpenRepository()
    {
        const string url="https://github.com/"+ReleaseUpdate.Repository;
        try
        {
            using var browser=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url){UseShellExecute=true});
        }
        catch(System.ComponentModel.Win32Exception)
        {
            MessageBox.Show($"Could not open your browser. Visit {url}","DockWM");
        }
    }

    nint Sample(string title,string text,double x,double y,double w,double h)
    {
        var window=new Window{Title=title,Left=x,Top=y,Width=w,Height=h,Background=new SolidColorBrush(Color.FromRgb(25,36,54)),
            Content=new TextBlock{Text=text,Foreground=Brushes.White,FontSize=19,Margin=new Thickness(24),TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center}};
        window.Show();
        var handle=new WindowInteropHelper(window).Handle;
        demo!.Add(handle);
        window.Closed+=(_,_)=>{if(!app.Dispatcher.HasShutdownStarted && demo.Remove(handle) && demo.Count==0) app.Shutdown();};
        return handle;
    }

    void OnEvent(nint hook,uint type,nint h,int obj,int child,uint tid,uint time)
    {
        if(type==11){if(h==moving && h!=0)Finish();return;}
        if(h==0 || h==surface || h==presenter?.Handle || (demo!=null && !demo.Contains(h)) ||
           (Style(h,-20)&0x80)!=0 || (Style(h,-16)&0x40000)==0) return;
        Stop();
        opening.Remove(h);
        if(beforeDisplayChange!=null)movedByUser.Add(h);
        initial=Bounds(h); resizing=false; pending=Rectangle.Empty;
        moving=h;
        timer.Start();
    }

    void Render(Rectangle r,bool presentation=false)
    {
        if(r.IsEmpty)
        {
            if(overlay.IsVisible)overlay.Hide();
            return;
        }
        var fill=presentation ? PresentationFill : DockFill;
        if(overlay.Background!=fill)
        {
            overlay.Background=fill;
            ((Border)overlay.Content).BorderBrush=presentation ? Brushes.Orange : Brushes.DodgerBlue;
        }
        if(!overlay.IsVisible)overlay.Show();
        // WPF can rescale the first move during WM_DPICHANGED. The planned
        // bounds are already in physical pixels, so verify the actual HWND.
        if(Bounds(surface)==r)return;
        if(SetWindowPos(surface,-1,r.X,r.Y,r.Width,r.Height,0x10) && Bounds(surface)!=r)
            SetWindowPos(surface,-1,r.X,r.Y,r.Width,r.Height,0x10);
    }

    void Stop(){timer.Stop();moving=0;Render(default);}
}

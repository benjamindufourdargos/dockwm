using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DockWM.Core;
using Rectangle = System.Drawing.Rectangle;
using static DockWM.App.Native;

namespace DockWM.App;

internal sealed partial class Program
{
    readonly Application app = new(){ShutdownMode=ShutdownMode.OnExplicitShutdown};
    readonly DispatcherTimer timer = new(){Interval=TimeSpan.FromMilliseconds(20)};
    readonly Window overlay = new(){
        WindowStyle=WindowStyle.None, AllowsTransparency=true, ShowActivated=false,
        Topmost=true, ShowInTaskbar=false, ResizeMode=ResizeMode.NoResize,
        Background=new SolidColorBrush(Color.FromArgb(78,36,132,255)),
        BorderBrush=Brushes.DodgerBlue, BorderThickness=new Thickness(3),
        IsHitTestVisible=false, Width=1, Height=1
    };
    HashSet<nint>? demo;
    nint moving, surface;
    Rectangle initial, shown;

    [STAThread]
    static int Main(string[] args)
    {
        SetProcessDpiAwarenessContext(-4);
        using var mutex=new Mutex(true,(args.Contains("--smoke") || args.Contains("--test-share")) ? @"Local\DockWM.Smoke" : @"Local\DockWM.Preview",out bool first);
        if(!first){Console.WriteLine("DockWM est déjà actif.");return 1;}
        return new Program().Run(args.Contains("--demo"),args.Contains("--smoke"),args.Contains("--test-share"));
    }

    int Run(bool demoMode,bool smoke,bool testShare)
    {
        surface=new WindowInteropHelper(overlay).EnsureHandle();
        // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT
        SetStyle(surface,-20,Style(surface,-20)|0x080000A0);
        timer.Tick+=(_,_)=>Update();
        EventProc callback=OnEvent;
        var hook=SetWinEventHook(10,11,0,callback,0,0,0);
        if(hook==0){Console.Error.WriteLine("Échec du hook Win32.");return 2;}
        EventProc destroyed=OnDestroyed;
        var destroyHook=SetWinEventHook(0x8001,0x8001,0,destroyed,0,0,0);
        EventProc focus=OnFocus;
        var focusHook=SetWinEventHook(3,3,0,focus,0,0,0);
        Console.CancelKeyPress+=(_,e)=>{e.Cancel=true;app.Dispatcher.InvokeAsync(()=>app.Shutdown());};
        try
        {
            if(demoMode || smoke || testShare)
            {
                demo=[];
                var area=SystemParameters.WorkArea;
                double x=area.Left+area.Width*.025, y=area.Top+area.Height*.06;
                double w=area.Width*.27, h=area.Height*.26;
                var a=Sample("A   •   Colonne","1. Maj + glisser vers la gauche de l’écran.",x,y,w,h);
                var b=Sample("B   •   Espace de travail","2. Dépose-moi dans la moitié libre.",area.Left+area.Width*.33,y,area.Width*.64,area.Height*.86);
                var c=Sample("C   •   Panneau","3. Dépose-moi en bas du panneau droit.",x,y+area.Height*.30,w,h);
                var d=Sample("D   •   Onglet","4. Dépose-moi au centre de C avec Maj.",x,y+area.Height*.60,w,h);
                if(testShare)app.Dispatcher.InvokeAsync(async ()=>{
                    try {app.Shutdown(await TestPresentation(a,b));}
                    catch(Exception ex){Console.Error.WriteLine(ex);app.Shutdown(90);}
                },DispatcherPriority.ApplicationIdle);
                else if(smoke) app.Dispatcher.InvokeAsync(()=>{
                    app.Shutdown(Smoke(a,b,c,d));
                },DispatcherPriority.ApplicationIdle);
            }
            Console.WriteLine(demoMode ? "Démo A, B, C et D. Ctrl+C pour quitter." : "Ancrage actif sur les fenêtres redimensionnables. Ctrl+C pour quitter.");
            Console.WriteLine("Maj + glisser par la barre de titre. Bord pour diviser, centre pour empiler.");
            using var menu = new System.Windows.Forms.ContextMenuStrip();
            ConfigurePresentation(menu);
            menu.Items.Add("Quitter DockWM", null, (_,_) => app.Shutdown());
            using var tray = new System.Windows.Forms.NotifyIcon
            {
                Text = "DockWM — Maj + glisser",
                Icon = System.Drawing.SystemIcons.Application,
                ContextMenuStrip = menu,
                Visible = !demoMode && !smoke
            };
            return app.Run();
        }
        finally { UnhookWinEvent(focusHook); GC.KeepAlive(focus); UnhookWinEvent(destroyHook); GC.KeepAlive(destroyed); UnhookWinEvent(hook); GC.KeepAlive(callback); }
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
        initial=Bounds(h); resizing=false; pending=Rectangle.Empty;
        moving=h;
        timer.Start();
    }

    void Render(Rectangle r)
    {
        if(r==shown)return;
        shown=r;
        if(r.IsEmpty){overlay.Hide();return;}
        if(!overlay.IsVisible)overlay.Show();
        SetWindowPos(surface,-1,r.X,r.Y,r.Width,r.Height,0x10);
    }

    void Stop(){timer.Stop();moving=0;Render(default);}
}

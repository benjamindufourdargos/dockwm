using DockWM.Core;
using System.Drawing;
using static DockWM.App.Native;

namespace DockWM.App;

internal sealed partial class Program
{
    readonly List<PanelNode> groups=[];
    readonly Dictionary<nint,TabStrip> bars=[];
    static readonly Size Minimum=new(160,90);
    bool resizing;
    nint candidate;
    DockPreview pending;
    Rectangle targetArea;

    PanelNode? Group(nint h)=>groups.FirstOrDefault(g=>g.Find(h)!=null);

    void OnDestroyed(nint hook,uint type,nint h,int obj,int child,uint tid,uint time)
    {
        if(obj!=0 || child!=0)return;
        if(Group(h)==null)return;
        if(h==moving)Stop();
        Detach(h);
    }

    void OnFocus(nint hook,uint type,nint h,int obj,int child,uint tid,uint time)
    {
        if(h!=0 && h==GetForegroundWindow() && Group(h)?.Find(h)?.Header>0)
            SelectTab(h,false);
    }

    void SelectTab(nint h,bool clicked)
    {
        var root=Group(h);
        if(root==null || !IsWindow(h))return;
        if(IsIconic(h))ShowWindow(h,9);
        var next=root.Find(h)!.Active==h ? root : root.Select(h);
        if(next!=root)groups[groups.IndexOf(root)]=next;
        var pane=next.Find(h)!;
        if(!IsZoomed(h))Place(h,pane.Content);
        if(clicked)
        {
            SetWindowPos(h,0,0,0,0,0,0x213);
            SetForegroundWindow(h);
        }
        RefreshBars();
    }

    void MoveTab(nint h,int destination)
    {
        var root=Group(h);
        if(root==null)return;
        var next=root.MoveTab(h,destination);
        if(ReferenceEquals(root,next))return;
        groups[groups.IndexOf(root)]=next;
        // The strip moves its own controls during capture. Keep native focus unchanged.
    }

    bool refreshing, refreshRequested;
    void RefreshBars()
    {
        if(refreshing){refreshRequested=true;return;}
        refreshing=true;
        try { RefreshBarsOnce(); }
        finally
        {
            refreshing=false;
            if(refreshRequested)
            {
                refreshRequested=false;
                app.Dispatcher.InvokeAsync(RefreshBars);
            }
        }
    }

    void RefreshBarsOnce()
    {
        var keep=new HashSet<nint>();
        foreach(var pane in groups.SelectMany(g=>g.Leaves).Where(p=>p.Header>0).ToArray())
        {
            var key=pane.Tabs.FirstOrDefault(bars.ContainsKey,pane.Tabs[0]);
            keep.Add(key);
            if(!bars.TryGetValue(key,out var strip))
                bars[key]=strip=new TabStrip(h=>SelectTab(h,true),MoveTab);
            if(IsZoomed(pane.Active) || IsIconic(pane.Active)){strip.Hide();continue;}
            // Inactive tabs stay behind the active window. No process is hidden or suspended.
            foreach(var h in pane.Tabs)
                if(h!=pane.Active && !IsIconic(h))SetWindowPos(h,pane.Active,0,0,0,0,0x213);
            strip.ShowPane(pane);
        }
        foreach(var key in bars.Keys.Except(keep).ToArray())
        {
            bars.Remove(key,out var old);
            old!.Close();
        }
    }

    static bool Apply(PanelNode tree,nint skip=0)
    {
        bool ok=true;
        foreach(var p in tree.Leaves)
            foreach(var h in p.Tabs)
            {
                if(h==skip || IsIconic(h))continue;
                if(IsZoomed(h) || !Place(h,p.Content) || Frame(h)!=p.Content)ok=false;
            }
        return ok;
    }

    void Detach(nint a)
    {
        var old=Group(a);
        if(old==null)return;
        var next=old.Remove(a);
        groups.Remove(old);
        if(next!=null)
        {
            Apply(next);
            if(next is not Pane { Tabs.Length:1 })groups.Add(next);
        }
        RefreshBars();
    }

    bool Dock(nint a,nint b,Rectangle area,DockPreview preview)
    {
        if(a==b || Group(a)!=null || !IsWindow(a) || !IsWindow(b))return false;
        var old=Group(b);
        var root=old ?? new Pane(Frame(b),[b],b);
        if(root.Find(b)!.Area!=area)return false;
        var next=root.Insert(a,b,preview.Zone);
        if(!next.Fits)return false;
        var before=Frame(a);
        bool maximized=IsZoomed(b);
        if(maximized)ShowWindow(b,9);
        if(!Apply(next))
        {
            Place(a,before);
            Apply(root);
            if(maximized)ShowWindow(b,3);
            Console.WriteLine("Ancrage annulé : dimensions ou placement refusés.");
            return false;
        }
        if(old!=null)groups.Remove(old);
        groups.Add(next);
        RefreshBars();
        return true;
    }

    void Sync(nint a,bool final)
    {
        var root=Group(a);
        if(root==null || IsZoomed(a))return;
        var next=root.Resize(a,Frame(a));
        if(!Apply(next,final ? 0 : a))
        {
            Apply(root,final ? 0 : a);
            return;
        }
        groups[groups.IndexOf(root)]=next;
        RefreshBars();
    }
    void Update()
    {
        if(!Down(1)){timer.Stop();Render(default);return;}
        if(!GetCursorPos(out var p)){Stop();return;}
        var current=Bounds(moving);
        candidate=0;
        if(current.IsEmpty){Stop();return;}
        if(current.Size!=initial.Size && Group(moving)!=null)resizing=true;
        if(resizing){Render(default);Sync(moving,false);return;}
        if(current.Size!=initial.Size){initial=current;Render(default);return;}
        if(current.Location==initial.Location){Render(default);return;}
        Detach(moving);
        if(!Down(16)){Render(default);return;}
        var b=FindTarget(p,moving,surface,demo);
        if(b==0 || b==moving){Render(default);return;}
        targetArea=Group(b)?.Find(b)?.Area ?? Frame(b);
        var preview=DockPreview.Compute(targetArea,p,true);
        if(preview is null){Render(default);return;}
        pending=preview.Value;
        var root=Group(b) ?? new Pane(targetArea,[b],b);
        if(!root.Insert(moving,b,pending.Zone).Fits){Render(default);return;}
        candidate=b;
        Render(pending.Bounds);
    }

    void Finish()
    {
        var a=moving;
        var b=candidate;
        Stop();
        var current=Bounds(a);
        if(current.IsEmpty)return;
        if(resizing || (current.Size!=initial.Size && Group(a)!=null))
        {
            Sync(a,true);
            return;
        }
        if(current.Location==initial.Location)return;
        Detach(a);
        if(b!=0 && Down(16) && GetCursorPos(out var p) &&
            DockPreview.Compute(targetArea,p,true)==pending && FindTarget(p,a,surface,demo)==b)
            Dock(a,b,targetArea,pending);
    }

    void CloseSample(nint h)
    {
        ((System.Windows.Window)System.Windows.Interop.HwndSource.FromHwnd(h)!.RootVisual).Close();
        OnDestroyed(0,0x8001,h,0,0,0,0);
    }

    int Smoke(nint a,nint b,nint c,nint d)
    {
        var area=Frame(b);
        var origin=Frame(a);
        if(Native.AppName(a)!="A")return 27;
        foreach(var p in new Point[]{
            new(area.Left+5,area.Top+area.Height/2),new(area.Right-5,area.Top+area.Height/2),
            new(area.Left+area.Width/2,area.Top+5),new(area.Left+area.Width/2,area.Bottom-5)})
        {
            if(FindTarget(p,a,surface,demo)!=b)return 3;
            var preview=DockPreview.Compute(area,p,true)!.Value;
            Render(preview.Bounds);
            if(!overlay.IsVisible || Bounds(surface)!=preview.Bounds)return 4;
            Stop();
            if(!Dock(a,b,area,preview))return 5;
            var pair=DockPair.Split(area,preview);
            var changed=pair.Active;
            if(pair.Side==DockZone.Left)changed.Width+=18;
            if(pair.Side==DockZone.Right){changed.X-=18;changed.Width+=18;}
            if(pair.Side==DockZone.Top)changed.Height+=18;
            if(pair.Side==DockZone.Bottom){changed.Y-=18;changed.Height+=18;}
            if(!Place(a,changed))return 6;
            Sync(a,false);
            Sync(a,true);
            if(Frame(a)!=changed || Frame(b)!=pair.Resize(changed,Minimum).Other)return 7;
            if(!Place(b,pair.Other))return 9;
            Sync(b,false);
            Sync(b,true);
            if(Frame(a)!=pair.Active || Frame(b)!=pair.Other)return 10;
            Place(a,origin);
            Detach(a);
            if(Frame(b)!=area || groups.Count!=0)return 8;
            Console.WriteLine($"{preview.Zone} OK");
        }
        var last=DockPreview.Compute(area,new Point(area.Left+5,area.Top+area.Height/2),true)!.Value;
        if(!Dock(a,b,area,last))return 11;
        var right=Frame(b);
        var bottom=DockPreview.Compute(right,new Point(right.Left+right.Width/2,right.Bottom-5),true)!.Value;
        if(!Dock(c,b,right,bottom))return 13;
        var low=Frame(c);
        if(!Dock(d,c,low,new DockPreview(DockZone.Tabs,low)))return 14;
        if(bars.Count!=1 || !bars[c].IsVisible || Frame(c)!=Frame(d) || Group(d)!.Find(d)!.Active!=d)return 15;
        SelectTab(c,true);
        if(Group(d)!.Find(d)!.Active!=c)return 16;
        var strip=bars[c];
        strip.UpdateLayout();
        var midpoint=strip.ActualHeight/2;
        strip.BeginGesture(c,new System.Windows.Point(5,midpoint));
        strip.Track(new System.Windows.Point(strip.ActualWidth-4,midpoint));
        if(Group(c)!.Find(c)!.Tabs[0]!=d || !strip.IsMouseCaptured)return 30;
        strip.EndGesture(new System.Windows.Point(strip.ActualWidth-4,midpoint));
        var reordered=Group(c)!.Find(c)!;
        if(!reordered.Tabs.SequenceEqual(new nint[]{d,c}) || reordered.Active!=c || bars[c]!=strip)return 28;
        strip.BeginGesture(c,new System.Windows.Point(strip.ActualWidth-4,midpoint));
        strip.Track(new System.Windows.Point(1,midpoint));
        if(Group(c)!.Find(c)!.Tabs[0]!=c)return 31;
        strip.EndGesture(new System.Windows.Point(1,-10));
        if(Group(c)!.Find(c)!.Tabs[0]!=d)return 29;
        Console.WriteLine("Réorganisation et annulation OK");
        var resized=Frame(a);
        resized.Width+=20;
        Place(a,resized);
        Sync(a,true);
        if(Frame(b).Left!=resized.Right || Frame(d).Left!=resized.Right || Frame(d)!=Frame(c))return 17;
        Console.WriteLine("4 fenêtres, sélection et redimensionnement OK");
        Detach(d);
        if(bars.Count!=0 || Frame(c).Top!=Frame(b).Bottom)return 18;
        Detach(c);
        if(Frame(b).Height!=area.Height)return 19;
        var left=Frame(a);
        right=Frame(b);
        if(!Dock(c,a,left,new DockPreview(DockZone.Tabs,left)) ||
           !Dock(d,b,right,new DockPreview(DockZone.Tabs,right)))return 20;
        SelectTab(a,true);
        if(bars.Count!=2 || Group(a)!.Find(d)!.Active!=d || Group(a)!.Find(c)!.Active!=a)return 21;
        foreach(var (key,bar) in bars)
        {
            var actual=Bounds(new System.Windows.Interop.WindowInteropHelper(bar).Handle);
            var expected=Group(key)!.Find(key)!;
            if(actual!=new Rectangle(expected.Area.Location,new Size(expected.Area.Width,expected.Header)))return 22;
        }
        Console.WriteLine("Deux piles indépendantes et position des barres OK");
        CloseSample(d);
        if(bars.Count!=1 || Frame(b)!=right)return 23;
        CloseSample(c);
        if(bars.Count!=0 || Frame(a)!=left)return 24;
        demo!.Clear();
        CloseSample(a);
        if(Frame(b)!=area || groups.Count!=0)return 12;
        Console.WriteLine("Fermeture OK");
        return 0;
    }
}










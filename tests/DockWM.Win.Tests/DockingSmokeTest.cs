using DockWM.Core;
using System.Drawing;
using static DockWM.Win.Native;

namespace DockWM.Win;

internal sealed partial class DesktopScenario
{
    async Task CheckMinimize(nint a,nint b)
    {
        var area=WorkArea(Frame(b).Location);
        var left=new Point(area.Left+5,area.Top+area.Height/2);
        var half=DockPreview.Compute(area,left,true)!.Value.Bounds;
        var right=Rectangle.FromLTRB(half.Right,area.Top,area.Right,area.Bottom);
        async Task Until(Func<bool> done,string step)
        {
            for(int i=0;i<100;i++)
            {
                await Task.Delay(50);
                CheckWindowChanges();
                if(done())return;
            }
            throw new InvalidOperationException(step);
        }
        if(!Dock(a,left,half) || !Dock(b,new Point(right.Left+right.Width/2,left.Y),right))
            throw new InvalidOperationException("Set up split");
        ShowWindow(a,6);
        await Until(()=>IsIconic(a) && !docks.Contains(a) && Frame(b)==area,"Expand neighbor");
        ShowWindow(a,9);
        await Until(()=>!IsIconic(a) && desktop.CheckingWindows,"Observe restore");
        await Until(()=>!desktop.CheckingWindows,"Finish detection");
        if(docks.Contains(a) || Frame(b)!=area || !WindowFit.Close(Frame(a),half))
            throw new InvalidOperationException("Restored half should float");
        if(!Dock(a,new Point(area.Left+area.Width/2,left.Y),area))
            throw new InvalidOperationException("Set up stack");
        ShowWindow(a,6);
        await Until(()=>IsIconic(a) && !docks.Contains(a) && Group(b)?.Find(b)?.Active==b,"Select remaining tab");
        ShowWindow(a,9);
        await Until(()=>!IsIconic(a) && Group(b)?.Find(b)?.Tabs.Contains(a)==true,"Rejoin matching pane");
        Console.WriteLine("Native minimize, floating restore and automatic tab restore OK");
    }

    bool Dock(nint id,Point cursor,Rectangle expected)
    {
        var frame=Frame(id);
        desktop.Begin(id,frame with { X=frame.X-1 });
        if(desktop.Track(frame,cursor,true,false,0)!=expected)return false;
        desktop.Track(frame,cursor,true,true,0);
        desktop.VerifyDrop(40);
        desktop.VerifyDrop(120);
        desktop.VerifyDrop(350);
        RefreshBars();
        return desktop.Docks.Contains(id);
    }

    void Sync(nint id,bool final)
    {
        if(desktop.Resize(id,Frame(id),final))RefreshBars();
    }

    void CloseSample(nint h)
    {
        ((System.Windows.Window)System.Windows.Interop.HwndSource.FromHwnd(h)!.RootVisual).Close();
        OnWindowLifecycle(0,0x8001,h,0,0,0,0);
    }

    bool CheckPaneHighlight(Point point,Rectangle expected)
    {
        var focus=GetForegroundWindow();
        HighlightSelection(docks.OccupiedPaneAt(point)?.Id);
        bool correct=overlay.IsVisible && Bounds(surface)==expected && overlay.Background==PresentationFill &&
            ((System.Windows.Controls.Border)overlay.Content).BorderBrush==System.Windows.Media.Brushes.Orange &&
            GetForegroundWindow()==focus;
        HighlightSelection(null);
        return correct && !overlay.IsVisible && presenter is {Idle:true};
    }

    int Smoke(nint a,nint b,nint c,nint d)
    {
        var area=WorkArea(Frame(b).Location);
        var screen=docks.At(area.Location)!;
        var beforeB=Frame(b);
        static Point Center(Rectangle r)=>new(r.Left+r.Width/2,r.Top+r.Height/2);
        var origin=Frame(a);
        Console.WriteLine($"Detected {docks.Screens.Length} display(s)");
        if(StopPresentationItem()!=null)return 87;
        var physical=docks.Screens;
        var second=new Display("test","Second",area with {X=area.Right},screen.Dpi);
        docks.Reconcile([screen,second],desktop.RestoreLayout);
        docks.Set(screen,new Pane(area,[a],a));
        // First hover in a new process, before any docking preview.
        if(!CheckPaneHighlight(Center(area),area))return 99;
        Console.WriteLine("First desktop selection highlights the pane OK");
        docks.Set(second,new Pane(second.Work,[b],b));
        var sampleName=System.Diagnostics.FileVersionInfo.GetVersionInfo(Environment.ProcessPath!).FileDescription;
        if(string.IsNullOrWhiteSpace(sampleName) || Native.AppName(a)!=sampleName || Native.AppName(b)!=sampleName)return 27;
        if(docks.OccupiedPaneAt(Center(second.Work))?.Active!=b)return 88;
        docks.Reconcile([screen],desktop.RestoreLayout);
        if(docks.Active.Count()!=1 || docks.OccupiedPaneAt(Center(area))?.Active!=a)return 89;
        Console.WriteLine($"Executable description fallback used for both sample windows: {sampleName}");
        docks.Set(screen,null);
        docks.Set(second,null);
        docks.Reconcile(physical,desktop.RestoreLayout);
        Console.WriteLine("Pane selection across displays and after disconnect OK");
        foreach(var other in docks.Screens.Where(s=>s!=screen))
        {
            foreach(var target in new[]{screen,other,screen,other,screen})
            {
                var work=target.Work;
                var point=new Point(work.Left+5,work.Top+work.Height/2);
                var expected=DockPreview.Compute(work,point,true)!.Value.Bounds;
                Render(expected);
                var immediate=Bounds(surface);
                app.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ContextIdle);
                var settled=Bounds(surface);
                if(immediate!=expected || settled!=expected || !overlay.IsVisible)
                {
                    Console.WriteLine($"{target.Name} {target.Dpi} DPI: expected {expected}, immediate {immediate}, settled {settled}");
                    return 64;
                }
            }
            Render(default);
            Console.WriteLine($"Preview round trips at {screen.Dpi} and {other.Dpi} DPI OK");
            if(!Dock(a,Center(area),area) || !Dock(b,Center(other.Work),other.Work))return 58;
            if(Group(a)==Group(b) || Frame(a)!=area || !WindowFit.Close(Frame(b),other.Work))return 59;
            var all=docks.Screens;
            docks.Reconcile([screen],desktop.RestoreLayout);
            if(Group(b)!=null || !docks.Contains(b))return 60;
            Place(b,beforeB);
            docks.Reconcile(all,desktop.RestoreLayout);
            if(Group(b)==null || !WindowFit.Close(Frame(b),other.Work))return 61;
            var id=Group(b)!.Find(b)!.Id;
            var inset=Rectangle.Inflate(other.Work,-10,-8);
            if(!Place(b,inset) || Frame(b)!=inset)return 65;
            ReconcileDisplays(all,false);
            if(Frame(b)!=other.Work || Group(b)?.Find(b)?.Id!=id || Frame(a)!=area)return 66;
            Console.WriteLine("Late Windows inset after reconnect repaired without losing the pane OK");
            Detach(a);
            Detach(b);
            Place(a,origin);
            if(desktop.FitAndPlace(new Pane(beforeB,[b],b),null)==null)
            {
                Console.WriteLine($"Return across displays expected {beforeB}, got {Frame(b)}");
                return 63;
            }
            Console.WriteLine("Independent displays and simulated reconnect OK");
        }
        // The native minimum caption width scales with the monitor DPI.
        var small=new Rectangle(area.Left+120,area.Top+110,150*(int)screen.Dpi/96,80*(int)screen.Dpi/96);
        var tiny=desktop.FitAndPlace(new Pane(small,[a],a),null);
        if(tiny==null || !WindowFit.Close(Frame(a),small))return 36;
        Console.WriteLine($"Small pane {small.Width} × {small.Height} at {screen.Dpi} DPI OK");
        Place(a,origin);
        var sample=(System.Windows.Window)System.Windows.Interop.HwndSource.FromHwnd(a)!.RootVisual;
        var scale=System.Windows.Media.VisualTreeHelper.GetDpi(sample).DpiScaleX;
        sample.MinWidth=(area.Width/2+80)/scale;
        var leftPoint=new Point(area.Left+5,area.Top+area.Height/2);
        var half=DockPreview.Compute(area,leftPoint,true)!.Value.Bounds;
        if(!Dock(a,leftPoint,half))return 34;
        if(Frame(a).Width<=half.Width || Frame(a)!=Group(a)!.Find(a)!.Content)return 35;
        Console.WriteLine($"WPF minimum size: {half.Width} requested, {Frame(a).Width} accepted");
        sample.MinWidth=0;
        Detach(a);
        Place(a,origin);
        foreach(var p in new Point[]{
            new(area.Left+5,area.Top+area.Height/2),new(area.Right-5,area.Top+area.Height/2),
            new(area.Left+area.Width/2,area.Top+5),new(area.Left+area.Width/2,area.Bottom-5)})
        {
            if(docks.Active.Any())return 3;
            var preview=DockPreview.Compute(area,p,true)!.Value;
            Render(preview.Bounds);
            if(!overlay.IsVisible || Bounds(surface)!=preview.Bounds || overlay.Background!=DockFill ||
               ((System.Windows.Controls.Border)overlay.Content).BorderBrush!=System.Windows.Media.Brushes.DodgerBlue)return 4;
            Stop();
            var pair=DockPair.Split(area,preview);
            if(!Dock(a,p,pair.Active) || Frame(b)!=beforeB)
            {
                Console.WriteLine($"Expected unchanged {beforeB}, got {Frame(b)}");
                return 5;
            }
            if(!Dock(b,Center(pair.Other),pair.Other))return 32;
            var changed=pair.Active;
            if(pair.Side==DockZone.Left)changed.Width+=18;
            if(pair.Side==DockZone.Right){changed.X-=18;changed.Width+=18;}
            if(pair.Side==DockZone.Top)changed.Height+=18;
            if(pair.Side==DockZone.Bottom){changed.Y-=18;changed.Height+=18;}
            if(!Place(a,changed))return 6;
            Sync(a,false);
            Sync(a,true);
            if(Frame(a)!=changed || Frame(b)!=pair.Resize(changed,new Size(160,90)).Other)return 7;
            if(!Place(b,pair.Other))return 9;
            Sync(b,false);
            Sync(b,true);
            if(Frame(a)!=pair.Active || Frame(b)!=pair.Other)return 10;
            Place(a,origin);
            Detach(a);
            if(Frame(b)!=area || Group(b)?.Find(b)==null)return 8;
            Detach(b);
            Place(b,beforeB);
            Console.WriteLine($"{preview.Zone} OK");
        }
        var columns=new Pane(area,[a],a).Insert(c,a,DockZone.Right).Insert(b,a,DockZone.Right);
        docks.Set(screen,columns);
        if(desktop.FitAndPlace(columns,null)==null)return 150;
        var fixedPane=Frame(a);
        var third=Frame(c);
        third.X-=30;
        third.Width+=30;
        if(!Place(c,third))return 37;
        Sync(c,false);
        Sync(c,true);
        if(Frame(a)!=fixedPane || Frame(b).Left!=fixedPane.Right || Frame(b).Right!=third.Left || Frame(c)!=third)return 38;
        Console.WriteLine("Independent column dividers OK");
        docks.Set(screen,null);
        Place(a,origin);
        Place(b,beforeB);
        // A third tab must have a layout immediately, without mouse input or a test-side UpdateLayout.
        if(!Dock(a,Center(area),area) || !Dock(b,Center(area),area))return 45;
        var stack=bars[a].row;
        bars[a].UpdateLayout();
        SetForegroundWindow(c);
        if(!Dock(c,Center(area),area))return 46;
        var added=(System.Windows.Controls.TabItem)stack.Items[2];
        if(!added.IsSelected || !added.IsVisible || added.ActualWidth<=0 || !added.IsArrangeValid)return 47;
        var newBar=bars[a];
        var newHandle=new System.Windows.Interop.WindowInteropHelper(newBar).Handle;
        bool VisibleAfterDrop()=>GetForegroundWindow()==c && (Style(newHandle,-20)&8)!=0 &&
            IsWindowVisible(newHandle) && !newBar.Folded && Bounds(newHandle).Location==area.Location;
        if(!VisibleAfterDrop())return 123;
        // Simulate a late change to native z-order without sending a focus event.
        SetWindowPos(newHandle,-2,area.Left+12,area.Top+10,0,0,0x211);
        SetWindowPos(c,0,0,0,0,0,0x213);
        newBar.CheckPresentation();
        if(!VisibleAfterDrop())return 124;
        newBar.Suspend(Group(c)!.Find(c)!);
        newBar.CheckPresentation();
        if(!VisibleAfterDrop())return 125;
        Console.WriteLine("Newly stacked foreground window shows tabs before any focus switch OK");
        static bool ExpectedBorder(System.Windows.Controls.TabItem tab)
        {
            var border=tab.Template.FindName("Border",tab) as System.Windows.Controls.Border;
            if(border==null || border.RenderSize!=tab.RenderSize)return false;
            return tab.IsSelected ? border.BorderThickness==new System.Windows.Thickness(0) :
                border.BorderThickness.Bottom>0 && border.BorderBrush==tab.FindResource("AccentFillColorDefaultBrush");
        }
        if(!ExpectedBorder(added))return 109;
        SelectTab(a,true);
        if(added.IsSelected || stack.SelectedIndex!=0)return 48;
        if(stack.Items.Cast<System.Windows.Controls.TabItem>().Any(t=>!ExpectedBorder(t) || t.ActualHeight!=added.ActualHeight))return 110;
        Console.WriteLine($"Inactive outlines and equal tab heights ({added.ActualHeight} DIPs) OK");
        var firstTab=(System.Windows.Controls.TabItem)stack.Items[0];
        bool EditLabel(string expected,string replacement,System.Windows.Input.Key key)
        {
            firstTab.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
                System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount,System.Windows.Input.MouseButton.Left)
                { RoutedEvent=System.Windows.Controls.Control.PreviewMouseDoubleClickEvent });
            if(firstTab.Header is not System.Windows.Controls.TextBox editor ||
               !editor.IsKeyboardFocused || editor.Text!=expected)return false;
            editor.Text=replacement;
            var args=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                System.Windows.PresentationSource.FromVisual(editor),Environment.TickCount,key)
                { RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent };
            editor.RaiseEvent(args);
            return args.Handled && (string)firstTab.ToolTip==sample.Title && stack.SelectedIndex==0;
        }
        if(!EditLabel(sample.Title,"Project",System.Windows.Input.Key.Enter) || (string)firstTab.Header!="Project")return 111;
        if(!EditLabel("Project","Discard",System.Windows.Input.Key.Escape) || (string)firstTab.Header!="Project")return 112;
        if(!EditLabel("Project","",System.Windows.Input.Key.Enter) || (string)firstTab.Header!=sampleName)return 113;
        if(!EditLabel(sample.Title,"Work",System.Windows.Input.Key.Enter))return 114;
        Console.WriteLine("Inline rename, prefill, cancel, reset and real title tooltip OK");
        Detach(c);
        Detach(b);
        Detach(a);
        Place(a,origin);
        Place(b,beforeB);
        Console.WriteLine("Third tab visible and selected without mouse input OK");
        var last=DockPreview.Compute(area,new Point(area.Left+5,area.Top+area.Height/2),true)!.Value;
        var free=DockPair.Split(area,last).Other;
        if(!Dock(a,Center(last.Bounds) with { X=area.Left+5 },last.Bounds) || !Dock(b,Center(free),free))return 11;
        var right=Frame(b);
        var bottom=DockPreview.Compute(right,new Point(right.Left+right.Width/2,right.Bottom-5),true)!.Value;
        if(!Dock(c,new Point(right.Left+right.Width/2,right.Bottom-5),bottom.Bounds))return 13;
        var low=Frame(c);
        if(!Dock(d,Center(low),low))return 14;
        if(bars.Count!=1 || !bars[c].IsVisible || Frame(c)!=Frame(d) || Group(d)!.Find(d)!.Active!=d)return 15;
        SelectTab(c,true);
        if(Group(d)!.Find(d)!.Active!=c)return 16;
        var strip=bars[c];
        var now=Environment.TickCount64+2000;
        var edge=new Point(low.Left+30,low.Top+1);
        strip.UpdateHover(Center(low),false,now);
        if(!strip.IsVisible || !strip.Folded || Frame(c)!=low || Frame(d)!=low)return 50;
        var stripHandle=new System.Windows.Interop.WindowInteropHelper(strip).Handle;
        if((Style(stripHandle,-20)&0x20)==0)return 117;
        // Simulate repeated raises without a focus event, then activate another window.
        bool KeepsOrder()
        {
            var bounds=Bounds(stripHandle);
            if(GetForegroundWindow()!=c || (Style(stripHandle,-20)&8)==0)return false;
            for(int i=0;i<3;i++)
                if(!SetWindowPos(c,0,0,0,0,0,0x213) || (Style(stripHandle,-20)&8)==0)return false;
            var freeWindow=Sample("Free window","Cover tabs",100,100,480,320);
            var cover=new Rectangle(low.Left-40,low.Top-40,480,320);
            if(desktop.FitAndPlace(new Pane(cover,[freeWindow],freeWindow),null)==null)return false;
            SetForegroundWindow(freeWindow);
            OnFocus(0,3,freeWindow,0,0,0,0);
            if((Style(stripHandle,-20)&8)!=0 || GetForegroundWindow()!=freeWindow || GetWindow(c,3)!=stripHandle ||
               GetAncestor(WindowFromPoint(edge),2)!=freeWindow)return false;
            CloseSample(freeWindow);
            SelectTab(c,true);
            return GetForegroundWindow()==c && Bounds(stripHandle)==bounds && Frame(c)==low;
        }
        if(!KeepsOrder() || !strip.Folded)return 121;
        // Check the actual WPF pixels, including the native theme's bottom margin.
        strip.UpdateLayout();
        var hintDpi=System.Windows.Media.VisualTreeHelper.GetDpi(strip);
        var hintSize=Bounds(stripHandle).Size;
        var hint=new System.Windows.Media.Imaging.RenderTargetBitmap(hintSize.Width,hintSize.Height,
            96*hintDpi.DpiScaleX,96*hintDpi.DpiScaleY,System.Windows.Media.PixelFormats.Pbgra32);
        hint.Render((System.Windows.Media.Visual)strip.Content);
        var pixels=new int[hintSize.Width*hintSize.Height];
        hint.CopyPixels(pixels,hintSize.Width*4,0);
        foreach(System.Windows.Controls.TabItem tab in strip.row.Items)
        {
            var center=tab.TranslatePoint(new System.Windows.Point(tab.ActualWidth/2,0),strip);
            int x=(int)(center.X*hintDpi.DpiScaleX);
            if(tab.IsSelected && Enumerable.Range(1,TabStrip.HintPixels-1).Any(y=>pixels[y*hintSize.Width+x]!=pixels[x]))
            {
                Console.WriteLine($"Active fill: {string.Join(", ",Enumerable.Range(0,TabStrip.HintPixels).Select(y=>pixels[y*hintSize.Width+x].ToString("X8")))}");
                return 120;
            }
            if(Enumerable.Range(0,TabStrip.HintPixels).Any(y=>pixels[y*hintSize.Width+x]==0))return 119;
        }
        var rows=pixels.Chunk(hintSize.Width).Select(line=>line.Any(pixel=>pixel!=0)).ToArray();
        if(rows.Take(TabStrip.HintPixels).Count(x=>x)!=TabStrip.HintPixels || rows.Skip(TabStrip.HintPixels).Any(x=>x))
        {
            Console.WriteLine($"Unexpected folded tab rows: {string.Concat(rows.Select(x=>x ? '#' : '.'))}");
            return 118;
        }
        Console.WriteLine($"{TabStrip.HintPixels} visible pixel rows at {hintDpi.PixelsPerInchY} DPI, click-through enabled OK");
        strip.UpdateHover(edge,true,now+200);
        strip.UpdateHover(edge,false,now+400);
        if(!strip.Folded)return 51;
        strip.UpdateHover(edge,false,now+600);
        if(strip.Folded || (Style(stripHandle,-20)&0x20)!=0 || Frame(c)!=low)
        {
            Console.WriteLine($"Hover failed: folded={strip.Folded}, sample under pointer={GetAncestor(WindowFromPoint(edge),2)==c}");
            return 52;
        }
        var near=edge with { Y=low.Top+60 };
        if(!KeepsOrder() || strip.Folded)return 122;
        Console.WriteLine("Folded and open tabs stay above their window without taking focus or covering other apps OK");
        strip.UpdateHover(Center(low),false,now+950);
        strip.UpdateHover(near,true,now+960,shift:true);
        if(!strip.Folded)return 54;
        strip.UpdateHover(near,false,now+970,shift:true);
        if(strip.Folded || !strip.grip.IsVisible)return 55;
        Console.WriteLine("Shift reveals nearby tabs immediately without interrupting window drags OK");
        Console.WriteLine("Click-through tab hint, full-height panes and delayed reveal OK");
        strip.UpdateLayout();
        var midpoint=strip.ActualHeight/2;
        var control=strip.row;
        var farRight=new System.Windows.Point(control.ActualWidth-4,midpoint);
        var dragged=(System.Windows.Controls.TabItem)control.Items[0];
        var originalHeight=strip.ActualHeight;
        dragged.MinHeight=originalHeight+12;
        strip.UpdateLayout();
        if(strip.ActualHeight<dragged.MinHeight || Frame(c)!=low)return 56;
        dragged.MinHeight=0;
        strip.UpdateLayout();
        if(strip.ActualHeight!=originalHeight)return 57;
        Console.WriteLine("Tab strip follows header height without resizing the pane OK");
        strip.BeginGesture(c,new System.Windows.Point(5,midpoint));
        strip.UpdateHover(Center(low),true,now+1500);
        if(!strip.IsVisible)return 53;
        // A rendered frame must not feed its translation into the next pointer movement.
        foreach(int delta in new[]{10,14,12,16})
        {
            strip.Track(new System.Windows.Point(5+delta,midpoint));
            strip.UpdateLayout();
            if(Math.Abs(dragged.TranslatePoint(default,control).X-delta)>1)return 49;
        }
        strip.Track(farRight);
        if(Group(c)!.Find(c)!.Tabs[0]!=d || !strip.IsMouseCaptured)return 30;
        if(control.SelectedIndex!=1 || control.SelectedItem is not System.Windows.Controls.TabItem { Tag: nint selected } || selected!=c)return 39;
        strip.EndGesture(farRight);
        var reordered=Group(c)!.Find(c)!;
        if(!reordered.Tabs.SequenceEqual(new nint[]{d,c}) || reordered.Active!=c || bars[c]!=strip)return 28;
        strip.UpdateLayout();
        var lastTab=(System.Windows.Controls.TabItem)control.Items[1];
        strip.BeginGesture(c,lastTab.TranslatePoint(new System.Windows.Point(5,midpoint),control));
        strip.Track(new System.Windows.Point(1,midpoint));
        if(Group(c)!.Find(c)!.Tabs[0]!=c)return 31;
        strip.EndGesture(new System.Windows.Point(1,-10));
        if(Group(c)!.Find(c)!.Tabs[0]!=d)return 29;
        if(control.SelectedIndex!=1 || !strip.IsVisible)return 40;
        strip.BeginGesture(d,new System.Windows.Point(5,midpoint));
        strip.EndGesture(new System.Windows.Point(5,midpoint));
        if(control.SelectedIndex!=0 || Group(d)!.Find(d)!.Active!=d)return 41;
        SelectTab(c,true);
        strip.BeginGesture(d,new System.Windows.Point(5,midpoint));
        strip.Track(farRight);
        if(control.SelectedIndex!=0 || Group(c)!.Find(c)!.Active!=c || !strip.IsMouseCaptured)return 42;
        strip.EndGesture(new System.Windows.Point(1,-10));
        if(control.SelectedIndex!=1 || Group(c)!.Find(c)!.Tabs[0]!=d)return 43;
        Console.WriteLine("WPF tab selection, active and inactive tab reordering and cancellation OK");
        var resized=Frame(a);
        resized.Width+=20;
        Place(a,resized);
        Sync(a,true);
        if(Frame(b).Left!=resized.Right || Frame(d).Left!=resized.Right || Frame(d)!=Frame(c))return 17;
        Console.WriteLine("Four windows, selection and resizing OK");
        Detach(d);
        if(bars.Count!=0 || Frame(c).Top!=Frame(b).Bottom)return 18;
        Detach(c);
        if(Frame(b).Height!=area.Height)return 19;
        var left=Frame(a);
        right=Frame(b);
        if(!Dock(c,Center(left),left) ||
           !Dock(d,Center(right),right))return 20;
        SelectTab(a,true);
        if(bars.Count!=2 || Group(a)!.Find(d)!.Active!=d || Group(a)!.Find(c)!.Active!=a)return 21;
        foreach(var (key,bar) in bars)
        {
            var actual=Bounds(new System.Windows.Interop.WindowInteropHelper(bar).Handle);
            var expected=Group(key)!.Find(key)!;
            if(actual.Location!=expected.Area.Location || actual.Width!=expected.Area.Width || actual.Height<=0)return 22;
        }
        Console.WriteLine("Two independent tab groups and tab strip positions OK");
        if(StopPresentationItem()!=null)return 90;
        if(!CheckPaneHighlight(Center(left),left) || !CheckPaneHighlight(Center(right),right))return 91;
        Console.WriteLine("Desktop selection highlights both panes in amber and clears on dismissal OK");
        var saved=Group(a)!;
        var gripBar=bars[a];
        var overGrip=new Point(left.Left+10,left.Top+5);
        gripBar.UpdateHover(overGrip,false,now);
        if(gripBar.grip.IsVisible)return 75;
        gripBar.UpdateHover(overGrip,false,now,shift:true);
        gripBar.UpdateLayout();
        if(!gripBar.grip.IsVisible || gripBar.grip.ActualWidth<=0)return 67;
        var gripCenter=gripBar.grip.TranslatePoint(new System.Windows.Point(
            gripBar.grip.ActualWidth/2,gripBar.grip.ActualHeight/2),gripBar);
        if(gripBar.InputHitTest(gripCenter)!=gripBar.grip)
        {
            Console.WriteLine($"Grip hit test returned {gripBar.InputHitTest(gripCenter)}");
            return 76;
        }
        void PressGrip()
        {
            gripBar.grip.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
                System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount,System.Windows.Input.MouseButton.Left)
                { RoutedEvent=System.Windows.UIElement.PreviewMouseLeftButtonDownEvent });
        }
        void SendGrip(Point location,bool up)
        {
            var hwnd=new System.Windows.Interop.WindowInteropHelper(gripBar).Handle;
            var origin=Bounds(hwnd).Location;
            var packed=((location.Y-origin.Y)<<16) | ((location.X-origin.X)&0xffff);
            SendMessageW(hwnd,up ? 0x202 : 0x200,up ? 4 : 5,packed);
        }
        PressGrip();
        if(!gripBar.IsMouseCaptured)return 68;
        SendGrip(overGrip,true);
        if(desktop.DraggingStack || Frame(a)!=left || Frame(b)!=right || Group(a)!=saved)return 84;
        PressGrip();
        SendGrip(Center(area),false);
        if(Bounds(surface)!=area || Frame(a)==left || Frame(a)!=Frame(c) || Frame(b)!=area || Frame(d)!=area)return 69;
        gripBar.UpdateHover(overGrip,true,now,shift:false);
        if(overlay.IsVisible || Group(a)!=saved || gripBar.IsMouseCaptured || Frame(a)!=left || Frame(c)!=left || Frame(b)!=right || Frame(d)!=right)return 70;
        gripBar.UpdateHover(overGrip,false,now,shift:true);
        PressGrip();
        var oldSpace=new Point(left.Left+5,Center(left).Y);
        SendGrip(oldSpace,false);
        var stackPreview=DockPreview.Compute(area,oldSpace,true)!.Value.Bounds;
        if(Bounds(surface)!=stackPreview || Frame(b)!=area)return 85;
        SendGrip(oldSpace,true);
        if(Frame(a)!=stackPreview || Frame(c)!=stackPreview || Frame(b).Left!=stackPreview.Right || Frame(d)!=Frame(b))return 86;
        foreach(var other in docks.Screens.Where(s=>s!=screen))
        {
            PressGrip();
            SendGrip(Center(other.Work),false);
            if(Frame(b)!=area || Frame(d)!=area)return 83;
            SendGrip(Center(other.Work),true);
            if(Frame(a)!=other.Work || Frame(c)!=Frame(a) || Frame(b)!=area ||
               Group(c)!.Find(c)!.Id!=saved.Find(a)!.Id)return 71;
            gripBar.UpdateHover(Center(other.Work),false,now,shift:true);
            gripBar.UpdateLayout();
            PressGrip();
            if(!gripBar.IsMouseCaptured)return 77;
            SendGrip(Center(area),false);
            if(!overlay.IsVisible || Bounds(surface)!=area)return 78;
            SendGrip(Center(area),true);
            if(docks[other]!=null)return 72;
            break;
        }
        if(bars.Count==1)
        {
            if(!Group(a)!.Find(a)!.Tabs.SequenceEqual(new nint[]{b,d,a,c}))return 79;
            if(desktop.FitAndPlace(saved,null)==null)return 80;
            docks.Set(screen,saved);
            RefreshBars();
            gripBar=bars[a];
            gripBar.UpdateHover(overGrip,false,now,shift:true);
            gripBar.UpdateLayout();
        }
        PressGrip();
        var topEdge=Center(area) with {Y=right.Top+2};
        SendGrip(topEdge,false);
        if(Bounds(surface)!=DockPreview.Compute(area,topEdge,true)!.Value.Bounds)return 81;
        gripBar.ReleaseMouseCapture();
        gripBar.UpdateHover(Center(area),true,now,shift:true);
        if(!overlay.IsVisible || Bounds(surface)!=area || Frame(b)!=area || Frame(a)!=Frame(c))return 82;
        gripBar.UpdateHover(Center(area),false,now,shift:true);
        if(bars.Count!=1 || Group(a)!.Find(a)!.Active!=a ||
           !Group(a)!.Find(a)!.Tabs.SequenceEqual(new nint[]{b,d,a,c}) ||
           Frame(a)!=area || Frame(c)!=area || Frame(b)!=area || Frame(d)!=area)return 73;
        Console.WriteLine("Stack floats, neighbors expand immediately, cancel restores frames, edge to center merges after capture loss OK");
        var mergedTab=bars.Values.Single().row.Items.Cast<System.Windows.Controls.TabItem>().Single(t=>(nint)t.Tag==a);
        if((string)mergedTab.Header!="Work")return 115;
        if(desktop.FitAndPlace(saved,null)==null)return 74;
        docks.Set(screen,null);
        RefreshBars();
        Detect([screen]);
        if(Group(a)?.Find(c)?.HasTabs!=true || Group(b)?.Find(d)?.HasTabs!=true ||
           Frame(a)!=left || Frame(b)!=right)return 62;
        Console.WriteLine("Detected existing stacks without moving windows OK");
        CloseSample(d);
        if(bars.Count!=1 || Frame(b)!=right)return 23;
        CloseSample(c);
        if(bars.Count!=0 || Frame(a)!=left)return 24;
        var survivor=Group(a)!.Find(a)!.Id;
        var reopened=Sample("E   •   Reopened","Reopened tab",100,100,480,320);
        // About 74% of the pane, below the stricter initial detection threshold.
        var reopenedBounds=Rectangle.Inflate(left,-left.Width*7/100,-left.Height*7/100);
        if(desktop.FitAndPlace(new Pane(reopenedBounds,[reopened],reopened),null)==null ||
           Frame(reopened)==left)return 97;
        desktop.WindowOpened(reopened,Environment.TickCount64-500);
        CheckWindowChanges();
        if(Group(reopened)?.Find(reopened)?.Id!=survivor || bars.Count!=1 ||
           Frame(a)!=left || Frame(b)!=right || Frame(reopened)!=left)return 98;
        CloseSample(reopened);
        Console.WriteLine("Reopened window joins the surviving tab without resizing neighbors OK");
        demo!.Clear();
        // Keep the HWND alive, as apps that close to the tray do.
        ((System.Windows.Window)System.Windows.Interop.HwndSource.FromHwnd(a)!.RootVisual).Hide();
        var deadline=Environment.TickCount64+2000;
        while(Group(a)!=null && Environment.TickCount64<deadline)
        {
            app.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ContextIdle);
            CheckWindowChanges();
            System.Threading.Thread.Sleep(10);
        }
        if(!IsWindow(a) || Group(a)!=null || Frame(b)!=area)return 117;
        CloseSample(a);
        if(tabNames.Get(a)!=null)return 116;
        if(Frame(b)!=area || Group(b)?.Find(b)==null)return 12;
        docks.Set(screen,null);
        docks.Reconcile([],desktop.RestoreLayout);
        ReconcileDisplays(physical,true);
        if(docks.Active.Any())return 105;
        demo.Add(b);
        var stripBounds=area with {Height=area.Height*2/5};
        if(!Place(b,stripBounds))return 99;
        FlushFrame();
        ReconcileDisplays(physical,false);
        if(Group(b)?.Find(b)?.Area!=stripBounds || Frame(b)!=stripBounds)return 100;
        var late=Sample("Late restore","Delayed placement",100,100,480,320);
        var manual=Sample("Manual move","Keep floating",120,120,480,320);
        desktop.BeforeDisplayChange(0);
        OnEvent(0,10,manual,0,0,0,0);
        Stop();
        var nearStrip=Rectangle.Inflate(stripBounds,-20,-12);
        if(!Place(late,nearStrip) || !Place(manual,nearStrip))return 106;
        FlushFrame();
        ReconcileDisplays(physical,false);
        if(Group(late)?.Find(late)?.Id!=Group(b)?.Find(b)?.Id || Frame(late)!=stripBounds ||
           Frame(b)!=stripBounds || Group(manual)!=null || Frame(manual)!=nearStrip)return 107;
        CloseSample(late);
        CloseSample(manual);
        Console.WriteLine("Late restore joins existing strip and manual drag stays floating OK");
        var globalSample=Sample("F   •   Global","Global dock",100,100,480,320);
        if(!Place(globalSample,area))return 101;
        ShowWindow(globalSample,3);
        FlushFrame();
        Detect([screen]);
        if(Group(globalSample)!=null || Group(b)?.Find(b)?.Area!=stripBounds)return 102;
        CloseSample(b);
        Detect([screen]);
        if(Group(globalSample) is not Pane || !IsZoomed(globalSample))return 103;
        var splitSample=Sample("G   •   Split","Split global dock",100,100,480,320);
        if(!Dock(splitSample,leftPoint,half) || IsZoomed(globalSample) ||
           Frame(globalSample)!=Group(globalSample)?.Find(globalSample)?.Area)return 104;
        CloseSample(splitSample);
        CloseSample(globalSample);
        Console.WriteLine("Top strip, existing dock protection and maximized global dock split OK");
        if(docks.Active.Any())return 33;
        Console.WriteLine("Window closure OK");
        return 0;
    }
}

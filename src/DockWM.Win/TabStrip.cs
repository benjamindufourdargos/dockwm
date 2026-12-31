using System.Windows;
using System.Windows.Controls;
using System.Collections.ObjectModel;
using System.Windows.Interop;
using System.Windows.Media;
using DockWM.Core;
using static DockWM.Win.Native;

namespace DockWM.Win;

internal sealed partial class TabStrip : Window
{
    // Keep the native Fluent tab template and follow live Windows accent/theme changes.
    static readonly DependencyProperty AccentBrushProperty=HeaderBrush("AccentBrush","TabViewItemHeaderBackgroundSelected");
    static readonly DependencyProperty InactiveBrushProperty=HeaderBrush("InactiveBrush","TabViewItemHeaderBackground");

    static DependencyProperty HeaderBrush(string name,string key)=>DependencyProperty.Register(
        name,typeof(Brush),typeof(TabStrip),new PropertyMetadata(null, (owner,args)=>{
            var strip=(TabStrip)owner;
            if(args.NewValue is Brush brush)strip.row.Resources[key]=brush;
            else strip.row.Resources.Remove(key);
        }));

    // Fluent draws the outline inside the tab. On the active tab, transfer
    // its thickness to padding so the fill reaches the same outer edge.
    sealed class StackTab : TabItem
    {
        Border? frame;

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            frame=GetTemplateChild("Border") as Border;
            if(IsSelected)UpdateFrame();
        }

        protected override void OnSelected(RoutedEventArgs e)
        {
            UpdateFrame();
            base.OnSelected(e);
        }

        protected override void OnUnselected(RoutedEventArgs e)
        {
            frame?.ClearValue(Border.BorderThicknessProperty);
            frame?.ClearValue(Border.PaddingProperty);
            base.OnUnselected(e);
        }

        void UpdateFrame()
        {
            if(frame==null)return;
            var p=frame.Padding;
            var b=frame.BorderThickness;
            // The template can still have its initial top placement on first
            // application. Our strip always has its open edge at the top.
            frame.Padding=new Thickness(p.Left+b.Left,p.Top,p.Right+b.Right,p.Bottom+b.Top+b.Bottom);
            frame.BorderThickness=new Thickness(0);
        }
    }

    readonly ObservableCollection<TabItem> items=[];
    readonly TabNames names;
    TabItem? editing;
    readonly Action<nint> select;
    readonly nint handle;
    nint active;
    Pane? suspended;
    bool checkAfterShow;
    System.Drawing.Rectangle paneArea;
    long revealAt,hideAt;
    internal const int HintPixels=5;
    const int TransparentStyle=0x20; // WS_EX_TRANSPARENT on the layered strip
    internal bool Folded { get; private set; }
    readonly Action<nint,int> move;
    int originalIndex;
    double grabOffset;
    readonly TranslateTransform dragOffset=new();
    double[] slots=[];
    TabItem? lifted;
    nint pressed;
    Point start;
    bool dragging;
    readonly Action<nint,System.Drawing.Point?,bool> movePane;
    nint grabbed;
    System.Drawing.Point anchor;
    System.Drawing.Point? lastPointer;
    internal bool MovingPane=>grabbed!=0;

    public TabStrip(TabNames names,Action<nint> onSelect,Action<nint,int> onMove,
        Action<nint,System.Drawing.Point?,bool> onMovePane)
    {
        this.names=names;
        select=onSelect;
        move=onMove;
        movePane=onMovePane;
        InitializeComponent();
        row.SizeChanged+=(_,_)=>{if(Folded)PositionHint();};
        DpiChanged+=(_,e)=>{if(Folded)PositionHint(e.NewDpi.DpiScaleY);};
        SetResourceReference(AccentBrushProperty,"AccentFillColorDefaultBrush");
        SetResourceReference(InactiveBrushProperty,"SolidBackgroundFillColorQuarternaryBrush");
        row.ItemsSource=items;
        row.SelectionChanged+=(_,_)=>{
            if(row.SelectedItem is TabItem { Tag: nint h } && active!=0 && h!=active && pressed==0)select(h);
        };
        grip.PreviewMouseLeftButtonDown+=(_,e)=>{e.Handled=true;BeginPaneDrag(e.GetPosition(this));};
        MouseMove+=(_,e)=>{
            if(pressed!=0)Track(e.GetPosition(row));
        };
        MouseLeftButtonUp+=(_,e)=>{
            if(pressed!=0)EndGesture(e.GetPosition(row));
        };
        LostMouseCapture+=(_,_)=>{if(!MovingPane)CancelGesture();};
        PreviewKeyDown+=(_,e)=>{
            if(editing!=null && e.Key is System.Windows.Input.Key.Enter or System.Windows.Input.Key.Escape)
            {
                e.Handled=true;
                EndRename(e.Key==System.Windows.Input.Key.Enter);
                if(active!=0)SetForegroundWindow(active);
            }
            else if(e.Key==System.Windows.Input.Key.Escape)CancelGesture();
        };
        Deactivated+=(_,_)=>{EndRename(false);if(!MovingPane)CancelGesture();};
        handle=new WindowInteropHelper(this).EnsureHandle();
        HwndSource.FromHwnd(handle)!.AddHook(GripMessage);
        SetStyle(handle,-20,Style(handle,-20)|0x80);
        var hover=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(50) };
        hover.Tick+=(_,_)=>{
            if(MovingPane && Down(0x1b)){CancelGesture();return;}
            CheckPresentation();
            if(active==0 || !GetCursorPos(out var cursor))return;
            UpdateHover(cursor,Down(1),Environment.TickCount64,Down(0x10));
        };
        Closed+=(_,_)=>{hover.Stop();CancelGesture();};
        hover.Start();
    }

    internal static bool CanShow(Pane pane)=>!IsIconic(pane.Active) &&
        (!IsZoomed(pane.Active) || WindowFit.Close(Frame(pane.Active),pane.Area));

    public void Suspend(Pane pane)
    {
        suspended=pane;
        EndRename(false);
        CancelGesture();
        active=0;
        revealAt=0;
        Hide();
    }

    internal void CheckPresentation()
    {
        if(suspended is {} pane && IsWindowVisible(pane.Active) && CanShow(pane))
            ShowPane(pane);
        if(active==0 || !IsVisible || MovingPane)return;
        // A drop can finish before the browser and WPF finish positioning their
        // windows. Recheck once on the next tick without waiting for a focus event.
        if(checkAfterShow)
        {
            checkAfterShow=false;
            Present(true);
        }
        else SyncForeground(GetForegroundWindow());
    }

    // Slide the native tabs inside the transparent window. Its top edge clips
    // the rest, so nothing can spill into another pane or display.
    void PositionHint(double? scale=null)
    {
        double visible=HintPixels/(scale ?? VisualTreeHelper.GetDpi(this).DpiScaleY);
        row.RenderTransform=new TranslateTransform(0,visible-row.ActualHeight);
    }

    void Fold(bool folded)
    {
        if(Folded==folded)return;
        Folded=folded;
        var style=Style(handle,-20);
        SetStyle(handle,-20,folded ? style|TransparentStyle : style & ~TransparentStyle);
        if(folded)
        {
            grip.Visibility=Visibility.Collapsed;
            PositionHint();
        }
        else row.ClearValue(RenderTransformProperty);
    }

    // Use the physical coordinates and modifier state recorded for this
    // mouse message. Async polling can see Shift released *after* mouse-up.
    nint GripMessage(nint hwnd,int message,nint keys,nint position,ref bool handled)
    {
        const int MouseMove=0x200, ButtonUp=0x202, Shift=4;
        if(grabbed==0 || message is not (MouseMove or ButtonUp))return 0;
        handled=true;
        var rect=Native.Bounds(handle);
        var cursor=new System.Drawing.Point(rect.Left+(short)(long)position,
            rect.Top+(short)((long)position>>16));
        if((keys&Shift)==0)CancelGesture();
        else if(message==ButtonUp)EndPaneDrag(cursor);
        else TrackPane(cursor);
        return 0;
    }

    void BeginPaneDrag(Point local)
    {
        CancelGesture();
        if(active!=0 && grip.IsVisible && CaptureMouse())
        {
            grabbed=active;
            var origin=Native.Bounds(handle).Location;
            if(InputHitTest(local)!=grip)local=grip.TranslatePoint(new Point(grip.ActualWidth/2,grip.ActualHeight/2),this);
            var pos=PointToScreen(local);
            anchor=new((int)pos.X-origin.X,(int)pos.Y-origin.Y);
            lastPointer=null;
            ToolTipService.SetIsEnabled(grip,false);
        }
    }

    void TrackPane(System.Drawing.Point cursor)
    {
        if(cursor==lastPointer)return;
        bool first=lastPointer==null;
        var floating=paneArea with {X=cursor.X-anchor.X,Y=cursor.Y-anchor.Y};
        if(first)
        {
            var dpi=VisualTreeHelper.GetDpi(this);
            if(Math.Abs(floating.X-paneArea.X)<SystemParameters.MinimumHorizontalDragDistance*dpi.DpiScaleX &&
               Math.Abs(floating.Y-paneArea.Y)<SystemParameters.MinimumVerticalDragDistance*dpi.DpiScaleY)return;
        }
        lastPointer=cursor;
        foreach(var item in items)
        {
            var h=(nint)item.Tag;
            if(!IsIconic(h) && !IsZoomed(h))Place(h,floating);
        }
        if(first)
        {
            // Never insert an app relative to a topmost strip. That would
            // promote the app itself into the topmost band.
            SetWindowPos(grabbed,0,0,0,0,0,0x213);
            foreach(var item in items)
                if((nint)item.Tag!=grabbed && !IsIconic((nint)item.Tag))
                    SetWindowPos((nint)item.Tag,grabbed,0,0,0,0,0x213);
        }
        SetWindowPos(handle,0,floating.Left,floating.Top,0,0,0x211);
        Width=floating.Width/VisualTreeHelper.GetDpi(this).DpiScaleX;
        movePane(grabbed,cursor,false);
    }

    void EndPaneDrag(System.Drawing.Point? cursor)
    {
        var h=grabbed;
        if(h==0)return;
        grabbed=0;
        lastPointer=null;
        ToolTipService.SetIsEnabled(grip,true);
        if(IsMouseCaptured)ReleaseMouseCapture();
        movePane(h,cursor,true);
    }

    internal void UpdateHover(System.Drawing.Point cursor,bool buttonDown,long now,bool shift=false)
    {
        if(editing!=null)return;
        // Crossing displays can break WPF capture. Continue tracking the
        // physical button until release, even when the pointer leaves the HWND.
        if(MovingPane)
        {
            if(!shift)CancelGesture();
            else if(!buttonDown)EndPaneDrag(cursor);
            else if(!IsMouseCaptured)TrackPane(cursor);
            return;
        }
        if(pressed==0 && !Folded)grip.Visibility=shift && (!buttonDown || grip.IsMouseOver)
            ? Visibility.Visible : Visibility.Collapsed;
        bool shortcut=shift && !buttonDown;
        int height=Folded ? 6 : Native.Bounds(handle).Height;
        if(shortcut)height=Math.Max(height,120);
        bool inside=paneArea.Contains(cursor) && cursor.Y<paneArea.Top+height;
        var root=inside ? GetAncestor(WindowFromPoint(cursor),2) : 0;
        bool over=root==handle || root==active;
        if(IsMouseCaptured || (!Folded && over))
        {
            hideAt=now+300;
            return;
        }
        if(!over || buttonDown)
        {
            revealAt=0;
            if(now>=hideAt)Fold(true);
            return;
        }
        if(revealAt==0)revealAt=now+150;
        if((!shortcut && now<revealAt) || IsIconic(active) ||
           (IsZoomed(active) && !WindowFit.Close(Frame(active),paneArea)))return;
        revealAt=0;
        hideAt=now+300;
        Fold(false);
        grip.Visibility=shortcut ? Visibility.Visible : Visibility.Collapsed;
        Present(true);
    }

    int IndexOf(nint window)
    {
        for(int i=0;i<items.Count;i++)
            if((nint)items[i].Tag==window)return i;
        return -1;
    }

    internal void BeginGesture(nint h,Point point)
    {
        CancelGesture();
        originalIndex=IndexOf(h);
        if(originalIndex<0 || !CaptureMouse())return;
        start=point;
        pressed=h;
        grabOffset=point.X-items[originalIndex].TranslatePoint(default,row).X;
    }

    // Dropping in the unused part of the strip places the tab last.
    bool Inside(Point point) => point.X>=0 && point.X<row.ActualWidth &&
        point.Y>=0 && point.Y<row.ActualHeight;

    internal void Track(Point point)
    {
        if(pressed==0 || row.ActualWidth<=0)return;
        if(!dragging)
        {
            if(Math.Abs(point.X-start.X)<SystemParameters.MinimumHorizontalDragDistance &&
               Math.Abs(point.Y-start.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            dragging=true;
            lifted=items[originalIndex];
            // Snapshot insertion positions with the dragged tab removed. Reordering cannot
            // shift the thresholds under a stationary pointer.
            slots=new double[items.Count];
            int slot=0;
            foreach(var item in items)
            {
                if(item==lifted)continue;
                slots[slot+1]=slots[slot]+item.ActualWidth;
                slot++;
            }
            lifted.RenderTransform=dragOffset;
            Panel.SetZIndex(lifted,int.MaxValue);
            ToolTipService.SetIsEnabled(lifted,false);
        }

        var tab=lifted!;
        var panel=(FrameworkElement)VisualTreeHelper.GetParent(tab);
        var pointer=row.TranslatePoint(point,panel);
        double left=Math.Clamp(pointer.X-grabOffset,0,slots[^1]);
        int source=items.IndexOf(tab);
        int target=source;
        // A small dead zone avoids swapping back on the next jittery mouse event.
        while(target+1<slots.Length && left>(slots[target]+slots[target+1])/2+2)target++;
        while(target>0 && left<(slots[target-1]+slots[target])/2-2)target--;
        if(target!=source)
        {
            ShiftTo(target);
            row.UpdateLayout();
        }
        // Visual offset excludes the transform applied on the previous mouse event.
        dragOffset.X=left-VisualTreeHelper.GetOffset(tab).X;
    }

    void ShiftTo(int target)
    {
        int source=items.IndexOf(lifted!);
        if(source<0 || source==target)return;
        items.Move(source,target);
        move(pressed,target);
    }

    internal void EndGesture(Point point)
    {
        var h=pressed;
        if(h==0)return;
        if(!Inside(point)){CancelGesture();return;}
        Track(point);
        bool click=!dragging;
        ResetGesture();
        if(click)select(h);
    }

    void CancelGesture()
    {
        if(dragging)ShiftTo(originalIndex);
        ResetGesture();
    }

    void ResetGesture()
    {
        EndPaneDrag(null);
        pressed=0;
        dragging=false;
        if(lifted!=null)
        {
            dragOffset.X=0;
            lifted.ClearValue(RenderTransformProperty);
            lifted.ClearValue(Panel.ZIndexProperty);
            ToolTipService.SetIsEnabled(lifted,true);
            lifted=null;
        }
        if(IsMouseCaptured)ReleaseMouseCapture();
    }

    void BeginRename(TabItem tab)
    {
        CancelGesture();
        EndRename(false);
        var h=(nint)tab.Tag;
        var editor=new TextBox {
            Text=names.Get(h) ?? Native.Title(h),
            Width=Math.Clamp(row.ActualWidth-90,60,320),
            Padding=new Thickness(3,0,3,0),MinHeight=0,
            VerticalContentAlignment=VerticalAlignment.Center
        };
        editing=tab;
        grip.Visibility=Visibility.Collapsed;
        ToolTipService.SetIsEnabled(tab,false);
        tab.HeaderTemplate=null;
        tab.Header=editor;
        UpdateLayout();
        editor.BringIntoView();
        Activate();
        editor.Focus();
        editor.SelectAll();
        editor.LostKeyboardFocus+=(_,_)=>{if(tab.Header==editor)EndRename(false);};
    }

    void EndRename(bool save)
    {
        if(editing is not { Header:TextBox editor } tab)return;
        editing=null;
        var h=(nint)tab.Tag;
        if(save)names.Set(h,editor.Text);
        tab.Header=names.Get(h) ?? Native.AppName(h);
        tab.HeaderTemplate=(DataTemplate)Resources["TabLabel"];
        ToolTipService.SetIsEnabled(tab,true);
        hideAt=Environment.TickCount64+1200;
    }

    public void ShowPane(Pane pane)
    {
        suspended=null;
        bool changed=!items.Select(tab=>(nint)tab.Tag).SequenceEqual(pane.Tabs);
        if(changed || active!=pane.Active)EndRename(false);
        if(changed)
        {
            Fold(false);
            hideAt=Environment.TickCount64+1200;
            revealAt=0;
            ResetGesture();
            active=0;
            items.Clear();
            foreach(var h in pane.Tabs)
            {
                var tab=new StackTab {
                    Header=names.Get(h) ?? Native.AppName(h),HeaderTemplate=(DataTemplate)Resources["TabLabel"],
                    Tag=h,ToolTip=Native.Title(h),Padding=new Thickness(0),
                    MinWidth=0,MinHeight=0,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch,
                    Cursor=System.Windows.Input.Cursors.Hand
                };
                tab.SetResourceReference(StyleProperty,typeof(TabItem));
                tab.SetResourceReference(BorderBrushProperty,"AccentFillColorDefaultBrush");
                tab.ToolTipOpening+=(_,_)=>tab.ToolTip=Native.Title(h);
                tab.PreviewMouseDoubleClick+=(_,e)=>{
                    if(editing==tab || e.ChangedButton!=System.Windows.Input.MouseButton.Left)return;
                    e.Handled=true;
                    BeginRename(tab);
                };
                // Delay selection until mouse-up so dragging an inactive tab never activates it.
                tab.PreviewMouseLeftButtonDown+=(_,e)=>{
                    if(editing==tab)return;
                    e.Handled=true;
                    EndRename(false);
                    BeginGesture(h,e.GetPosition(row));
                };
                items.Add(tab);
            }
        }
        bool refresh=active!=pane.Active || !IsVisible;
        if(refresh || paneArea!=pane.Area)checkAfterShow=true;
        if(active!=pane.Active)
        {
            active=pane.Active;
            row.SelectedIndex=IndexOf(active);
        }
        paneArea=pane.Area;
        Present(refresh);
    }

    // Keep only the foreground stack pinned. Repeated clicks in the same
    // application do not require any further z-order changes.
    internal void SyncForeground(nint foreground)
    {
        if(!IsVisible || active==0 || MovingPane)return;
        bool pin=foreground==active || foreground==handle;
        // Windows can change the HWND's actual band independently of WPF.
        if(((Style(handle,-20)&8)!=0)==pin)return;
        SetWindowPos(handle,pin ? -1 : -2,0,0,0,0,0x213);
        if(!pin)PositionAbovePane();
    }

    void PositionAbovePane()
    {
        var above=Native.GetWindow(active,3); // GW_HWNDPREV
        if(above!=0 && (Style(above,-20)&8)!=0)above=0;
        if(above!=handle)SetWindowPos(handle,above,0,0,0,0,0x213);
    }

    void Present(bool refresh)
    {
        if(!IsVisible)
        {
            Width=paneArea.Width/VisualTreeHelper.GetDpi(this).DpiScaleX;
            Show();
        }
        SyncForeground(GetForegroundWindow());
        if((Style(handle,-20)&8)==0)PositionAbovePane();
        SetWindowPos(handle,0,paneArea.X,paneArea.Y,0,0,0x215);
        Width=paneArea.Width/VisualTreeHelper.GetDpi(this).DpiScaleX;
        if(refresh)
        {
            // Complete the layout after native positioning, even when the HWND size did not change.
            row.InvalidateVisual();
            UpdateLayout();
            if(row.SelectedItem is TabItem selected)selected.BringIntoView();
        }
    }
}

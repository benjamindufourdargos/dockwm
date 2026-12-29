using System.Windows;
using System.Windows.Controls;
using System.Collections.ObjectModel;
using System.Windows.Interop;
using System.Windows.Media;
using DockWM.Core;
using static DockWM.App.Native;

namespace DockWM.App;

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

    readonly ObservableCollection<TabItem> items=[];
    readonly TabNames names;
    TabItem? editing;
    readonly Action<nint> select;
    readonly nint handle;
    nint active;
    System.Drawing.Rectangle paneArea;
    long revealAt,hideAt;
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
            if(active==0 || !GetCursorPos(out var cursor))return;
            UpdateHover(cursor,Down(1),Environment.TickCount64,Down(0x10));
        };
        Closed+=(_,_)=>{hover.Stop();CancelGesture();};
        hover.Start();
    }

    public void Suspend()
    {
        EndRename(false);
        CancelGesture();
        active=0;
        revealAt=0;
        Hide();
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
        SetWindowPos(handle,0,floating.Left,floating.Top,0,0,0x211);
        if(first)
        {
            // Keep the selected app visible over the destination without
            // taking keyboard focus from the captured strip.
            SetWindowPos(grabbed,handle,0,0,0,0,0x213);
            foreach(var item in items)
                if((nint)item.Tag!=grabbed && !IsIconic((nint)item.Tag))
                    SetWindowPos((nint)item.Tag,grabbed,0,0,0,0,0x213);
        }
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
        if(pressed==0)grip.Visibility=shift && (!buttonDown || grip.IsMouseOver)
            ? Visibility.Visible : Visibility.Collapsed;
        bool shortcut=shift && !buttonDown;
        int height=IsVisible ? Native.Bounds(handle).Height : 6;
        if(shortcut)height=Math.Max(height,120);
        bool inside=paneArea.Contains(cursor) && cursor.Y<paneArea.Top+height;
        var root=inside ? GetAncestor(WindowFromPoint(cursor),2) : 0;
        bool over=root==handle || root==active;
        if(IsMouseCaptured || (IsVisible && over))
        {
            hideAt=now+300;
            return;
        }
        if(!over || buttonDown)
        {
            revealAt=0;
            if(IsVisible && now>=hideAt)Hide();
            return;
        }
        if(revealAt==0)revealAt=now+150;
        if((!shortcut && now<revealAt) || IsIconic(active) ||
           (IsZoomed(active) && !WindowFit.Close(Frame(active),paneArea)))return;
        revealAt=0;
        hideAt=now+300;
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
        editor.LostKeyboardFocus+=(_,_)=>{if(editing==tab)EndRename(false);};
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
        bool changed=!items.Select(tab=>(nint)tab.Tag).SequenceEqual(pane.Tabs);
        if(changed || active!=pane.Active)EndRename(false);
        if(changed)
        {
            hideAt=Environment.TickCount64+1200;
            revealAt=0;
            ResetGesture();
            active=0;
            items.Clear();
            foreach(var h in pane.Tabs)
            {
                var tab=new TabItem {
                    Header=names.Get(h) ?? Native.AppName(h),HeaderTemplate=(DataTemplate)Resources["TabLabel"],
                    Tag=h,ToolTip=Native.Title(h),Padding=new Thickness(0),
                    MinWidth=0,MinHeight=0,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch,
                    Cursor=System.Windows.Input.Cursors.Hand
                };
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
        if(active!=pane.Active)
        {
            active=pane.Active;
            row.SelectedIndex=IndexOf(active);
        }
        paneArea=pane.Area;
        if(changed || IsVisible)Present(refresh);
    }

    void Present(bool refresh)
    {
        if(!IsVisible)
        {
            Width=paneArea.Width/VisualTreeHelper.GetDpi(this).DpiScaleX;
            Show();
        }
        // Sit immediately above this application, below unrelated foreground windows.
        var above=Native.GetWindow(active,3); // GW_HWNDPREV
        if(above!=0 && (Style(above,-20)&8)!=0)above=0; // Stay out of the topmost band.
        // Move without sizing. WPF measures the themed headers on the target monitor.
        SetWindowPos(handle,above,paneArea.X,paneArea.Y,0,0,above==handle ? 0x215u : 0x211u);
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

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

    public TabStrip(Action<nint> onSelect,Action<nint,int> onMove)
    {
        select=onSelect;
        move=onMove;
        InitializeComponent();
        SetResourceReference(AccentBrushProperty,"AccentFillColorDefaultBrush");
        SetResourceReference(InactiveBrushProperty,"SolidBackgroundFillColorQuarternaryBrush");
        row.ItemsSource=items;
        row.SelectionChanged+=(_,_)=>{
            if(row.SelectedItem is TabItem { Tag: nint h } && active!=0 && h!=active && pressed==0)select(h);
        };
        MouseMove+=(_,e)=>{if(pressed!=0)Track(e.GetPosition(row));};
        MouseLeftButtonUp+=(_,e)=>{if(pressed!=0)EndGesture(e.GetPosition(row));};
        LostMouseCapture+=(_,_)=>CancelGesture();
        PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Escape)CancelGesture();};
        Deactivated+=(_,_)=>CancelGesture();
        handle=new WindowInteropHelper(this).EnsureHandle();
        SetStyle(handle,-20,Style(handle,-20)|0x80);
        var hover=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(50) };
        hover.Tick+=(_,_)=>{
            if(active==0 || !GetCursorPos(out var cursor))return;
            UpdateHover(cursor,Down(1),Environment.TickCount64,Down(0x10));
        };
        Closed+=(_,_)=>hover.Stop();
        hover.Start();
    }

    public void Suspend()
    {
        active=0;
        revealAt=0;
        Hide();
    }

    internal void UpdateHover(System.Drawing.Point cursor,bool buttonDown,long now,bool shift=false)
    {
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
        if((!shortcut && now<revealAt) || IsIconic(active) || IsZoomed(active))return;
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

    public void ShowPane(Pane pane)
    {
        bool changed=!items.Select(tab=>(nint)tab.Tag).SequenceEqual(pane.Tabs);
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
                    Header=Native.AppName(h),HeaderTemplate=(DataTemplate)Resources["TabLabel"],
                    Tag=h,ToolTip=Native.Title(h),Padding=new Thickness(0),
                    MinWidth=0,MinHeight=0,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch,
                    Cursor=System.Windows.Input.Cursors.Hand
                };
                // Delay selection until mouse-up so dragging an inactive tab never activates it.
                tab.PreviewMouseLeftButtonDown+=(_,e)=>{e.Handled=true;BeginGesture(h,e.GetPosition(row));};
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

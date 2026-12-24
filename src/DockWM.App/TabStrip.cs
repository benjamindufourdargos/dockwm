using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using DockWM.Core;
using static DockWM.App.Native;

namespace DockWM.App;

internal sealed class TabStrip : Window
{
    readonly UniformGrid row = new(){Rows=1};
    readonly Action<nint> select;
    readonly nint handle;
    nint active;
    nint[] tabs=[];
    readonly Action<nint,int> move;
    int originalIndex;
    double grabOffset;
    Border? lifted;
    nint pressed;
    Point start;
    bool dragging;

    public TabStrip(Action<nint> onSelect,Action<nint,int> onMove)
    {
        select=onSelect;
        move=onMove;
        WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.NoResize;
        ShowInTaskbar=false;
        ShowActivated=false;
        Width=1; Height=1;
        Background=new SolidColorBrush(Color.FromRgb(26,32,44));
        Content=row;
        MouseMove+=(_,e)=>{if(pressed!=0)Track(e.GetPosition(row));};
        MouseLeftButtonUp+=(_,e)=>{if(pressed!=0)EndGesture(e.GetPosition(row));};
        LostMouseCapture+=(_,_)=>CancelGesture();
        PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Escape)CancelGesture();};
        Deactivated+=(_,_)=>CancelGesture();
        handle=new WindowInteropHelper(this).EnsureHandle();
        SetStyle(handle,-20,Style(handle,-20)|0x80);
    }

    internal void BeginGesture(nint h,Point point)
    {
        CancelGesture();
        originalIndex=Array.IndexOf(tabs,h);
        if(originalIndex<0 || !CaptureMouse())return;
        start=point;
        pressed=h;
        grabOffset=point.X-originalIndex*row.ActualWidth/tabs.Length;
    }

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
            lifted=(Border)row.Children[originalIndex];
            Panel.SetZIndex(lifted,1);
            ToolTipService.SetIsEnabled(lifted,false);
        }

        double width=row.ActualWidth/tabs.Length;
        double left=Math.Clamp(point.X-grabOffset,0,Math.Max(0,row.ActualWidth-width));
        int target=Math.Clamp((int)(left/width+0.5),0,tabs.Length-1);
        ShiftTo(target);
        lifted!.RenderTransform=new TranslateTransform(left-target*width,0);
    }

    void ShiftTo(int target)
    {
        int source=Array.IndexOf(tabs,pressed);
        if(source<0 || source==target)return;
        var order=tabs.ToList();
        order.RemoveAt(source);
        order.Insert(target,pressed);
        tabs=order.ToArray();
        row.Children.RemoveAt(source);
        row.Children.Insert(target,lifted!);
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
            lifted.RenderTransform=Transform.Identity;
            Panel.SetZIndex(lifted,0);
            ToolTipService.SetIsEnabled(lifted,true);
            lifted=null;
        }
        if(IsMouseCaptured)ReleaseMouseCapture();
    }

    public void ShowPane(Pane pane)
    {
        if(active!=pane.Active || !tabs.SequenceEqual(pane.Tabs))
        {
            ResetGesture();
            tabs=pane.Tabs;
            active=pane.Active;
            row.Children.Clear();
            foreach(var h in tabs)
            {
                bool current=h==active;
                var title=Native.AppName(h);
                var label=new TextBlock{Text=title,VerticalAlignment=VerticalAlignment.Center,
                    FontWeight=current ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground=Brushes.White,TextTrimming=TextTrimming.CharacterEllipsis};
                var tab=new Border{Child=label,ToolTip=Native.Title(h),Padding=new Thickness(9,0,6,0),
                    Background=current ? new SolidColorBrush(Color.FromRgb(36,80,138)) : Background,
                    BorderBrush=current ? Brushes.DeepSkyBlue : Brushes.SlateGray,
                    BorderThickness=new Thickness(0,0,1,current ? 3 : 1),
                    Cursor=System.Windows.Input.Cursors.Hand};
                tab.MouseLeftButtonDown+=(_,e)=>{e.Handled=true;BeginGesture(h,e.GetPosition(row));};
                row.Children.Add(tab);
            }
        }
        if(!IsVisible)Show();
        var r=pane.Area;
        // The strip follows its application in the normal desktop z-order.
        SetWindowPos(handle,active,r.X,r.Y,r.Width,pane.Header,0x210);
    }
}




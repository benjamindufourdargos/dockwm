using System.Drawing;

namespace DockWM.Core;

// Use only dimensions actually enforced by applications during this operation.
// A stack shares the largest requirement of its tabs, plus one header.
public static class WindowFit
{
    public static bool Close(Rectangle actual,Rectangle wanted) =>
        Math.Abs(actual.Left-wanted.Left)<=2 && Math.Abs(actual.Top-wanted.Top)<=2 &&
        Math.Abs(actual.Right-wanted.Right)<=2 && Math.Abs(actual.Bottom-wanted.Bottom)<=2;

    public static PanelNode? Resolve(PanelNode tree,IReadOnlyDictionary<nint,Size> limits)
    {
        Size Minimum(PanelNode node)
        {
            if(node is Pane p)
            {
                int w=1,h=1;
                foreach(var id in p.Tabs)
                    if(limits.TryGetValue(id,out var size))
                    {
                        w=Math.Max(w,size.Width);
                        h=Math.Max(h,size.Height);
                    }
                return new(w,h+p.Header);
            }
            var b=(Branch)node;
            var a=Minimum(b.A);
            var c=Minimum(b.B);
            return b.Across ? new(a.Width+c.Width,Math.Max(a.Height,c.Height))
                            : new(Math.Max(a.Width,c.Width),a.Height+c.Height);
        }
        PanelNode Fit(PanelNode node)
        {
            if(node is not Branch b)return node;
            var a=Minimum(b.A);
            var c=Minimum(b.B);
            int cut=b.Across ? Math.Clamp(b.A.Area.Width,a.Width,b.Area.Width-c.Width)
                             : Math.Clamp(b.A.Area.Height,a.Height,b.Area.Height-c.Height);
            var split=b.Divide(b.Area,cut);
            return new Branch(b.Area,b.Across,Fit(split.A),Fit(split.B));
        }
        var min=Minimum(tree);
        return min.Width>tree.Area.Width || min.Height>tree.Area.Height ? null : Fit(tree);
    }
}

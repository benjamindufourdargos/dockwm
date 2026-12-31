using System.Drawing;

namespace DockWM.Core;

// Use only dimensions actually enforced by applications during this operation.
// A stack shares the largest requirement of its tabs, plus one header.
public static class WindowFit
{
    public static bool Close(Rectangle actual,Rectangle wanted) =>
        Math.Abs(actual.Left-wanted.Left)<=2 && Math.Abs(actual.Top-wanted.Top)<=2 &&
        Math.Abs(actual.Right-wanted.Right)<=2 && Math.Abs(actual.Bottom-wanted.Bottom)<=2;

    // Retry only affected windows. A size enforced by one application can
    // change the targets of its neighbors on the next pass.
    public static PanelNode? Place(PanelNode tree, PanelNode? previous, nint skip,
        PanelNode? resizeOrigin, Func<nint, Rectangle, bool, Rectangle?> measure)
    {
        var limits = new Dictionary<nint,Size>();
        var touched = new HashSet<nint>();
        var next = tree;
        for (int pass = 0; pass < 4; pass++)
        {
            bool complete = true;
            foreach (var pane in next.Leaves)
            foreach (var id in pane.Tabs)
            {
                var wanted = pane.Content;
                if (id == skip || (!touched.Contains(id) && previous?.Find(id)?.Content == wanted)) continue;
                touched.Add(id);
                if (measure(id,wanted,pass == 0 && skip == 0) is not {} actual) return null;
                if (Close(actual,wanted)) continue;
                complete = false;
                var min = limits.GetValueOrDefault(id);
                if (actual.Width > wanted.Width) min.Width = Math.Max(min.Width,actual.Width);
                if (actual.Height > wanted.Height) min.Height = Math.Max(min.Height,actual.Height);
                limits[id] = min;
            }
            if (complete) return next;
            var adjusted = resizeOrigin == null ? Resolve(tree,limits) : ResolveResize(resizeOrigin,tree,limits);
            if (adjusted == null) return null;
            next = adjusted;
        }
        return null;
    }

    // During a drag, give a constrained pane space back only on the edge
    // that moved. Replaying that edge also updates every pane along it.
    public static PanelNode? ResolveResize(PanelNode before,PanelNode next,IReadOnlyDictionary<nint,Size> limits)
    {
        foreach(var (id,min) in limits)
        {
            var old=before.Find(id)!.Content;
            var current=next.Find(id)!.Content;
            int left=current.Left,top=current.Top,right=current.Right,bottom=current.Bottom;
            if(current.Width<min.Width)
            {
                if(old.Width<min.Width)return null;
                if(left>old.Left)left=right-min.Width;
                else right=left+min.Width;
            }
            if(current.Height<min.Height)
            {
                if(old.Height<min.Height)return null;
                if(top>old.Top)top=bottom-min.Height;
                else bottom=top+min.Height;
            }
            var corrected=Rectangle.FromLTRB(left,top,right,bottom);
            if(corrected!=current)next=ScreenDock.Resize(next,id,corrected);
        }
        return next;
    }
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
                return new(w,h);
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

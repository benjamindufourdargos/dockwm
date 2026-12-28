using System.Drawing;

namespace DockWM.Core;

public static class LayoutDetection
{
    // Input is in foreground-first order. Never infer tabs from overlapping
    // rectangles unless their visible frames are identical.
    public static PanelNode? Detect(Rectangle work,IEnumerable<(nint Handle,Rectangle Frame)> windows,
        int outerMargin=0)
    {
        // Only relax edges against the work area. Interior dividers still
        // require a match and tabs are grouped by their original frames.
        Rectangle Align(Rectangle r)=>Rectangle.FromLTRB(
            r.Left-work.Left<=outerMargin ? work.Left : r.Left,
            r.Top-work.Top<=outerMargin ? work.Top : r.Top,
            work.Right-r.Right<=outerMargin ? work.Right : r.Right,
            work.Bottom-r.Bottom<=outerMargin ? work.Bottom : r.Bottom);

        bool Inside(Rectangle r,Rectangle area)=>r.Left>=area.Left-2 && r.Top>=area.Top-2 &&
            r.Right<=area.Right+2 && r.Bottom<=area.Bottom+2;

        var panes=windows.Where(w=>w.Handle!=0 && w.Frame.Width>4 && w.Frame.Height>4 &&
                Inside(w.Frame,work) && !WindowFit.Close(Align(w.Frame),work))
            .DistinctBy(w=>w.Handle).GroupBy(w=>w.Frame)
            .Select(g=>new Pane(Align(g.Key),g.Select(w=>w.Handle).ToArray(),g.First().Handle)).ToArray();
        var cache=new Dictionary<Rectangle,PanelNode?>();
        bool ambiguous=false;

        PanelNode? Cover(Rectangle area)
        {
            if(cache.TryGetValue(area,out var known))return known;
            if(ambiguous || cache.Count>=2048)return null;
            cache[area]=null;
            var candidates=panes.Where(p=>Inside(p.Area,area)).ToArray();
            var matches=candidates.Where(p=>WindowFit.Close(p.Area,area)).ToArray();
            if(matches.Length>1)ambiguous=true;
            PanelNode? result=matches.FirstOrDefault()?.Arrange(area);
            foreach(bool across in new[]{true,false})
            {
                int Start(Rectangle r)=>across ? r.Left : r.Top;
                int End(Rectangle r)=>across ? r.Right : r.Bottom;
                foreach(int edge in candidates.Select(p=>End(p.Area)).Distinct())
                {
                    if(edge<=Start(area)+2 || edge>=End(area)-2 ||
                        !candidates.Any(p=>Math.Abs(Start(p.Area)-edge)<=2))continue;
                    var first=across ? area with { Width=edge-area.Left } : area with { Height=edge-area.Top };
                    var second=across ? area with { X=edge,Width=area.Right-edge } :
                        area with { Y=edge,Height=area.Bottom-edge };
                    if(Cover(first) is not {} a || Cover(second) is not {} b)continue;
                    // A grid can have several equivalent split orders.
                    var branch=new Branch(area,across,a,b);
                    if(result!=null && !result.Leaves.Select(p=>p.Id).ToHashSet().SetEquals(branch.Leaves.Select(p=>p.Id)))
                        ambiguous=true;
                    result??=branch;
                }
            }
            return cache[area]=result;
        }

        var full=Cover(work);
        if(ambiguous || cache.Count>=2048)return null;
        if(full!=null)return full;

        // Only infer a vacancy for an unambiguous half-screen snap.
        PanelNode? single=null;
        foreach(bool across in new[]{true,false})
        foreach(bool first in new[]{true,false})
        {
            var empty=new Pane(work,[],0);
            var pair=new Branch(work,across,empty,empty).Divide(work,(across ? work.Width : work.Height)/2);
            var half=first ? pair.A : pair.B;
            foreach(var pane in panes.Where(p=>WindowFit.Close(p.Area,half.Area)))
            {
                if(single!=null || panes.Any(p=>p!=pane && p.Area.IntersectsWith(half.Area) &&
                    !half.Area.Contains(p.Area)))return null;
                var occupied=pane.Arrange(half.Area);
                single=new Branch(work,across,first ? occupied : pair.A,first ? pair.B : occupied);
            }
        }
        return single;
    }
}

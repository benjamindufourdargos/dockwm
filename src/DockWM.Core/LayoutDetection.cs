using System.Drawing;

namespace DockWM.Core;

public static class LayoutDetection
{
    const decimal OpeningCoverage=0.70m;
    const decimal DetectionCoverage=0.80m;

    // Reopening an app must never split or resize an existing pane.
    public static PanelNode? Attach(PanelNode tree,nint window,Rectangle frame,bool foreground,Guid? presenting)
        =>Attach(tree,window,frame,foreground,presenting,OpeningCoverage);

    static PanelNode? Attach(PanelNode tree,nint window,Rectangle frame,bool foreground,Guid? presenting,decimal coverage)
    {
        if(window==0 || tree.Find(window)!=null)return null;
        // Both thresholds exceed half, so at most one pane can match.
        var target=tree.Leaves.FirstOrDefault(p=>Matches(frame,p.Area,coverage));
        if(target==null || target.Id==presenting)return null;
        return tree.Edit(target.Active,p=>p.Id!=target.Id ? p : p with {
            Tabs=[..p.Tabs,window],
            Active=foreground || p.Active==0 ? window : p.Active
        });
    }

    static bool Matches(Rectangle frame,Rectangle pane,decimal coverage)
    {
        var overlap=Rectangle.Intersect(frame,pane);
        if(overlap.Width<=0 || overlap.Height<=0)return false;
        long shared=(long)overlap.Width*overlap.Height;
        return shared>=coverage*frame.Width*frame.Height &&
               shared>=coverage*pane.Width*pane.Height;
    }

    // Input is in foreground-first order.
    public static PanelNode? Detect(Rectangle work,IEnumerable<(nint Handle,Rectangle Frame)> windows,
        int outerMargin=0)
    {
        outerMargin=Math.Max(2,outerMargin);
        // Only relax edges against the work area. Interior dividers still
        // require a match and tabs are grouped by their original frames.
        Rectangle Align(Rectangle r)=>Rectangle.FromLTRB(
            r.Left-work.Left<=outerMargin ? work.Left : r.Left,
            r.Top-work.Top<=outerMargin ? work.Top : r.Top,
            work.Right-r.Right<=outerMargin ? work.Right : r.Right,
            work.Bottom-r.Bottom<=outerMargin ? work.Bottom : r.Bottom);

        bool Inside(Rectangle r,Rectangle area)=>r.Left>=area.Left-2 && r.Top>=area.Top-2 &&
            r.Right<=area.Right+2 && r.Bottom<=area.Bottom+2;

        var all=windows.Where(w=>w.Handle!=0 && w.Frame.Width>4 && w.Frame.Height>4 &&
                Inside(w.Frame,work))
            .DistinctBy(w=>w.Handle).GroupBy(w=>w.Frame)
            .Select(g=>new Pane(Align(g.Key),g.Select(w=>w.Handle).ToArray(),g.First().Handle)).ToArray();
        var panes=all.Where(p=>!WindowFit.Close(p.Area,work)).ToArray();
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
        int Edges(Rectangle r)=>(r.Left==work.Left ? 1 : 0)+(r.Right==work.Right ? 1 : 0)+
            (r.Top==work.Top ? 1 : 0)+(r.Bottom==work.Bottom ? 1 : 0);

        var anchored=panes.Where(p=>Edges(p.Area)>0).OrderByDescending(p=>Edges(p.Area));
        if(full==null)
        {
            var accepted=new List<Pane>();
            foreach(var pane in anchored)
            {
                var conflicts=accepted.Where(p=>p.Area.IntersectsWith(pane.Area)).ToArray();
                if(conflicts.Any(p=>Edges(p.Area)==Edges(pane.Area)))return null;
                if(conflicts.Length!=0)continue;
                if(Partition(work,[..accepted,pane]) is not {} next)continue;
                accepted.Add(pane);
                full=next;
            }
            // A window covering the desktop must never mask a more specific dock.
            full??=all.FirstOrDefault(p=>WindowFit.Close(p.Area,work))?.Arrange(work);
        }

        foreach(var pane in panes.Where(p=>Edges(p.Area)==0))
        {
            if(full==null)
            {
                foreach(bool across in new[]{true,false})
                {
                    var halves=new Branch(work,across,new Pane(work,[],0),new Pane(work,[],0))
                        .Divide(work,(across ? work.Width : work.Height)/2);
                    if(!halves.Leaves.Any(p=>Matches(pane.Area,p.Area,DetectionCoverage)))continue;
                    full=halves;
                    break;
                }
            }
            if(full==null)continue;
            foreach(var h in pane.Tabs)full=Attach(full,h,pane.Area,false,null,DetectionCoverage) ?? full;
        }
        return full;
    }

    // Split only along unobstructed edges. Prefer separating occupied panes
    // before carving out the remaining empty strips.
    static PanelNode? Partition(Rectangle area,Pane[] panes)
    {
        if(panes.Length==0)return new Pane(area,[],0);
        if(panes.Length==1 && panes[0].Area==area)return panes[0];
        foreach(bool separate in new[]{true,false})
        foreach(bool across in new[]{true,false})
        {
            int Start(Rectangle r)=>across ? r.Left : r.Top;
            int End(Rectangle r)=>across ? r.Right : r.Bottom;
            foreach(int cut in panes.SelectMany(p=>new[]{Start(p.Area),End(p.Area)}).Distinct())
            {
                if(cut<=Start(area) || cut>=End(area) ||
                   panes.Any(p=>Start(p.Area)<cut && End(p.Area)>cut))continue;
                var before=panes.Where(p=>End(p.Area)<=cut).ToArray();
                if(separate!=(before.Length>0 && before.Length<panes.Length))continue;
                var after=panes.Where(p=>Start(p.Area)>=cut).ToArray();
                var a=across ? area with { Width=cut-area.Left } : area with { Height=cut-area.Top };
                var b=across ? area with { X=cut,Width=area.Right-cut } : area with { Y=cut,Height=area.Bottom-cut };
                if(Partition(a,before) is not {} left || Partition(b,after) is not {} right)return null;
                return new Branch(area,across,left,right);
            }
        }
        return null;
    }
}

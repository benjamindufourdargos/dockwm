using System.Drawing;

namespace DockWM.Core;

public sealed class PresentationLayout
{
    bool positioned;
    long hideCaptionAt;

    public void Reset() => positioned = false;

    public void Restore(long now)
    {
        Reset();
        hideCaptionAt = now + 1500;
    }

    public bool CaptionVisible(bool over, long now)
    {
        if (over) hideCaptionAt = now + 500;
        return over || now < hideCaptionAt;
    }

    public Point Position(Rectangle work, Point current, Size size, int captionHeight, bool behind, bool notice)
    {
        if (work.IsEmpty) return current;
        if (positioned && !behind)
            return new(Math.Clamp(current.X,work.Left,Math.Max(work.Left,work.Right-size.Width)),
                       Math.Clamp(current.Y,work.Top,Math.Max(work.Top,work.Bottom-captionHeight)));

        positioned = true;
        // Leave one row visible to pickers that filter out off-screen windows.
        int y = behind ? work.Bottom-1 : notice ? work.Top+Math.Max(0,(work.Height-size.Height)/2)
                                                : Math.Max(work.Top,work.Bottom-size.Height);
        return new(work.Left+Math.Max(0,(work.Width-size.Width)/2),y);
    }
}

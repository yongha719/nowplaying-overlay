using System.Windows;

namespace NowPlayingOverlay.Core;

public static class WindowPlacement
{
    public static Point TopCenter(Rect workArea, double width, double top)
    {
        return new Point(
            workArea.Left + (workArea.Width - width) / 2,
            workArea.Top + top);
    }
}

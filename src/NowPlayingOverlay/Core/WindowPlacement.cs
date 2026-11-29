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

    public static Point BottomRight(Rect workArea, Size size, double margin)
    {
        return new Point(
            workArea.Right - size.Width - margin,
            workArea.Bottom - size.Height - margin);
    }
}

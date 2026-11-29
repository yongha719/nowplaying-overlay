using System.Windows;

namespace NowPlayingOverlay.Core;

public static class WindowPlacement
{
    public static Point BottomRight(Rect workArea, Size size, double margin)
    {
        return new Point(
            workArea.Right - size.Width - margin,
            workArea.Bottom - size.Height - margin);
    }
}

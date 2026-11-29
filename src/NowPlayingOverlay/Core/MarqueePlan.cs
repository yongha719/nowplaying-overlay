using System;
using System.Collections.Generic;

namespace NowPlayingOverlay.Core;

public static class MarqueePlan
{
    public const double Speed = 30;
    public static readonly TimeSpan Hold = TimeSpan.FromSeconds(1.5);

    public static IReadOnlyList<(TimeSpan At, double X)>? Create(double textWidth, double viewportWidth)
    {
        if (textWidth <= viewportWidth)
        {
            return null;
        }

        var distance = textWidth - viewportWidth;
        var travel = TimeSpan.FromSeconds(distance / Speed);

        return new (TimeSpan At, double X)[]
        {
            (TimeSpan.Zero, 0),
            (Hold, 0),
            (Hold + travel, -distance),
            (Hold + travel + Hold, -distance),
            (Hold + travel + Hold + travel, 0)
        };
    }
}

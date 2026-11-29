using NowPlayingOverlay.Core;

namespace NowPlayingOverlay.Tests;

public sealed class MarqueePlanTests
{
    [Theory]
    [InlineData(200, 224)]
    [InlineData(224, 224)]
    public void Create_returns_null_when_text_fits(double textWidth, double viewportWidth)
    {
        Assert.Null(MarqueePlan.Create(textWidth, viewportWidth));
    }

    [Fact]
    public void Create_builds_ping_pong_keyframes()
    {
        var frames = MarqueePlan.Create(284, 224);

        Assert.NotNull(frames);
        Assert.Equal(
            new[] { 0.0, 1.5, 3.5, 5.0, 7.0 },
            frames.Select(frame => frame.At.TotalSeconds));
        Assert.Equal(new[] { 0.0, 0.0, -60.0, -60.0, 0.0 }, frames.Select(frame => frame.X));
    }
}

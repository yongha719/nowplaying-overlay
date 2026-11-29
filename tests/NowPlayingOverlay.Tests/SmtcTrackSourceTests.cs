using NowPlayingOverlay.Core;

namespace NowPlayingOverlay.Tests;

public sealed class SmtcTrackSourceTests
{
    [Fact]
    public void Dispose_before_start_is_safe_and_repeatable()
    {
        ITrackSource source = new SmtcTrackSource();
        var notifications = 0;

        source.TrackChanged += _ => notifications++;
        source.Dispose();
        source.Dispose();

        Assert.Equal(0, notifications);
    }

    [Fact]
    public async Task Start_after_disposal_does_not_restart_or_publish()
    {
        using var source = new SmtcTrackSource();
        var notifications = 0;

        source.Dispose();
        source.TrackChanged += _ => notifications++;

        await source.StartAsync();
        await source.StartAsync();

        Assert.Equal(0, notifications);
    }
}

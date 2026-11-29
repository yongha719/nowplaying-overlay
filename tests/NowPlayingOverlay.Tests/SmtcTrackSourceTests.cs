using NowPlayingOverlay.Core;
using System.Runtime.InteropServices;

namespace NowPlayingOverlay.Tests;

public sealed class SmtcTrackSourceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Session_switch_attaches_new_player_even_when_old_player_disconnects(bool disconnects)
    {
        var transitions = new List<string>();

        await SmtcTrackSource.ReplaceSessionAsync(
            unsubscribe: () =>
            {
                transitions.Add("unsubscribe old player");

                if (disconnects)
                {
                    throw new COMException("The old player disconnected.");
                }
            },
            attachAndPublish: () =>
            {
                transitions.Add("publish new player");

                return Task.CompletedTask;
            });

        Assert.Equal(new[] { "unsubscribe old player", "publish new player" }, transitions);
    }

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

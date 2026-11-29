using NowPlayingOverlay.Core;

namespace NowPlayingOverlay.Tests;

internal sealed class FakeTrackSource : ITrackSource
{
    public event Action<TrackInfo?>? TrackChanged;

    public Task StartAsync()
    {
        return Task.CompletedTask;
    }

    public void Raise(TrackInfo? track)
    {
        TrackChanged?.Invoke(track);
    }

    public void Dispose()
    {
        TrackChanged = null;
    }
}

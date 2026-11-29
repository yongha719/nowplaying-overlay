using System;
using System.Threading.Tasks;

namespace NowPlayingOverlay.Core;

public interface ITrackSource : IDisposable
{
    event Action<TrackInfo?>? TrackChanged;

    Task StartAsync();
}

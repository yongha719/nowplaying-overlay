using System;
using System.IO;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using SessionManager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;

namespace NowPlayingOverlay.Core;

public sealed class SmtcTrackSource : ITrackSource
{
    private readonly object gate = new();
    private SessionManager? manager;
    private Session? session;
    private TypedEventHandler<Session, MediaPropertiesChangedEventArgs>? sessionHandler;
    private Task? startTask;
    private long sessionGeneration;
    private long refreshRevision;
    private bool disposed;

    public event Action<TrackInfo?>? TrackChanged;

    public Task StartAsync()
    {
        lock (gate)
        {
            if (disposed)
            {
                return Task.CompletedTask;
            }

            startTask ??= InitializeAsync();

            return startTask;
        }
    }

    private async Task InitializeAsync()
    {
        try
        {
            var requestedManager = await SessionManager.RequestAsync().AsTask().ConfigureAwait(false);

            lock (gate)
            {
                if (disposed)
                {
                    return;
                }

                manager = requestedManager;
                manager.CurrentSessionChanged += OnCurrentSessionChanged;
            }

            await RefreshCurrentSessionAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            lock (gate)
            {
                PublishLocked(null, ++refreshRevision);
            }
        }
    }

    private void OnCurrentSessionChanged(SessionManager sender, CurrentSessionChangedEventArgs args)
    {
        // Refresh catches synchronous OS failures; PublishAsync catches asynchronous reads.
        _ = RefreshCurrentSessionAsync();
    }

    private Task RefreshCurrentSessionAsync()
    {
        lock (gate)
        {
            if (disposed)
            {
                return Task.CompletedTask;
            }

            var revision = ++refreshRevision;
            var generation = ++sessionGeneration;

            try
            {
                return ReplaceSessionAsync(
                    DetachSession,
                    () => AttachCurrentSessionAsync(generation, revision));
            }
            catch (Exception)
            {
                // A player can disappear while querying or attaching to its session.
            }

            PublishLocked(null, revision);

            return Task.CompletedTask;
        }
    }

    internal static Task ReplaceSessionAsync(Action unsubscribe, Func<Task> attachAndPublish)
    {
        try
        {
            unsubscribe();
        }
        catch (Exception)
        {
            // A disconnected old player must not prevent attaching to the new one.
        }

        return attachAndPublish();
    }

    private Task AttachCurrentSessionAsync(long generation, long revision)
    {
        session = manager?.GetCurrentSession();

        if (session is null)
        {
            PublishLocked(null, revision);

            return Task.CompletedTask;
        }

        sessionHandler = (_, _) => OnMediaPropertiesChanged(generation);
        session.MediaPropertiesChanged += sessionHandler;

        return PublishAsync(session, revision);
    }

    private void OnMediaPropertiesChanged(long generation)
    {
        lock (gate)
        {
            if (disposed || generation != sessionGeneration || session is null)
            {
                return;
            }

            _ = PublishAsync(session, ++refreshRevision);
        }
    }

    private async Task PublishAsync(Session currentSession, long revision)
    {
        TrackInfo? track = null;

        try
        {
            var properties = await currentSession.TryGetMediaPropertiesAsync()
                .AsTask().ConfigureAwait(false);

            track = new TrackInfo(properties.Title ?? "", properties.Artist ?? "", null);

            if (properties.Thumbnail is not null)
            {
                using var input = await properties.Thumbnail.OpenReadAsync()
                    .AsTask().ConfigureAwait(false);
                using var stream = input.AsStreamForRead();
                using var buffer = new MemoryStream();

                await stream.CopyToAsync(buffer).ConfigureAwait(false);

                track = track with { Thumbnail = buffer.ToArray() };
            }
        }
        catch (Exception)
        {
            // Keep known metadata when artwork fails; otherwise publish no track.
        }

        lock (gate)
        {
            PublishLocked(track, revision);
        }
    }

    private void PublishLocked(TrackInfo? track, long revision)
    {
        if (disposed || revision != refreshRevision)
        {
            return;
        }

        try
        {
            // The lock preserves posting order when the subscriber queues UI updates.
            TrackChanged?.Invoke(track);
        }
        catch (Exception)
        {
            // A subscriber must not let an exception escape a WinRT event callback.
        }
    }

    private void DetachSession()
    {
        try
        {
            if (session is not null && sessionHandler is not null)
            {
                session.MediaPropertiesChanged -= sessionHandler;
            }
        }
        finally
        {
            session = null;
            sessionHandler = null;
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            sessionGeneration++;
            refreshRevision++;

            try
            {
                DetachSession();
            }
            catch (Exception)
            {
                // Shutdown must still release the manager if the player already exited.
            }

            try
            {
                if (manager is not null)
                {
                    manager.CurrentSessionChanged -= OnCurrentSessionChanged;
                }
            }
            catch (Exception)
            {
                // The OS service may already be unavailable during shutdown.
            }
            finally
            {
                manager = null;
                TrackChanged = null;
            }
        }
    }
}

using System;
using System.ComponentModel;
using System.Windows.Media.Imaging;
using NowPlayingOverlay.Core;

namespace NowPlayingOverlay;

public sealed class OverlayViewModel : INotifyPropertyChanged
{
    private readonly Action<Action> dispatch;

    public OverlayViewModel(ITrackSource source, Action<Action> dispatch)
    {
        this.dispatch = dispatch;
        source.TrackChanged += OnTrackChanged;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Title { get; private set; } = "";
    public string Artist { get; private set; } = "";
    public bool HasArtist { get; private set; }
    public BitmapSource? AlbumArt { get; private set; }
    public bool IsVisible { get; private set; }

    private void OnTrackChanged(TrackInfo? track)
    {
        var albumArt = ThumbnailDecoder.TryDecode(track?.Thumbnail);

        dispatch(() =>
        {
            Title = track?.Title ?? "";
            Artist = track?.Artist ?? "";
            HasArtist = !string.IsNullOrWhiteSpace(Artist);
            AlbumArt = albumArt;
            IsVisible = !string.IsNullOrWhiteSpace(Title);

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Artist)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasArtist)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AlbumArt)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsVisible)));
        });
    }
}

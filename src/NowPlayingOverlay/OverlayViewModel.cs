using System;
using System.ComponentModel;
using System.Windows.Media;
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
    public Color Accent { get; private set; } = DominantColor.ToBackground(DominantColor.Fallback);
    public Color ArtistTint { get; private set; } = DominantColor.ToTint(DominantColor.Fallback);
    public string ArtistText { get; private set; } = "";

    private void OnTrackChanged(TrackInfo? track)
    {
        var albumArt = ThumbnailDecoder.TryDecode(track?.Thumbnail);
        var rawColor = DominantColor.Extract(albumArt);
        var accent = DominantColor.ToBackground(rawColor);
        var artistTint = DominantColor.ToTint(rawColor);
        var title = track?.Title ?? "";
        var artist = track?.Artist ?? "";
        var hasArtist = !string.IsNullOrWhiteSpace(artist);
        var artistText = hasArtist ? "· " + artist : "";

        dispatch(() =>
        {
            Title = title;
            Artist = artist;
            HasArtist = hasArtist;
            ArtistText = artistText;
            AlbumArt = albumArt;
            IsVisible = !string.IsNullOrWhiteSpace(Title);

            if (track is not null)
            {
                Accent = accent;
                ArtistTint = artistTint;
            }

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Artist)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasArtist)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AlbumArt)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsVisible)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ArtistText)));

            if (track is not null)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Accent)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ArtistTint)));
            }
        });
    }
}

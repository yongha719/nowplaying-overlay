using System.Collections.Concurrent;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NowPlayingOverlay.Core;

namespace NowPlayingOverlay.Tests;

public sealed class OverlayViewModelTests
{
    [Fact]
    public void Starts_hidden()
    {
        using var source = new FakeTrackSource();
        var viewModel = new OverlayViewModel(source, action => action());

        Assert.False(viewModel.IsVisible);
    }

    [Fact]
    public void Track_with_title_shows_overlay()
    {
        using var source = new FakeTrackSource();
        var viewModel = new OverlayViewModel(source, action => action());

        source.Raise(new TrackInfo("Song", "Band", null));

        Assert.True(viewModel.IsVisible);
        Assert.Equal("Song", viewModel.Title);
        Assert.Equal("Band", viewModel.Artist);
        Assert.True(viewModel.HasArtist);
    }

    [Fact]
    public void Null_track_hides_overlay()
    {
        using var source = new FakeTrackSource();
        var viewModel = new OverlayViewModel(source, action => action());

        source.Raise(new TrackInfo("Song", "Band", null));
        source.Raise(null);

        Assert.False(viewModel.IsVisible);
        Assert.Empty(viewModel.Title);
        Assert.Empty(viewModel.Artist);
        Assert.False(viewModel.HasArtist);
        Assert.Null(viewModel.AlbumArt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("\t\r\n")]
    public void Whitespace_title_hides_overlay(string title)
    {
        using var source = new FakeTrackSource();
        var viewModel = new OverlayViewModel(source, action => action());

        source.Raise(new TrackInfo("Song", "Band", null));
        source.Raise(new TrackInfo(title, "Band", null));

        Assert.False(viewModel.IsVisible);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Empty_artist_sets_HasArtist_false(string artist)
    {
        using var source = new FakeTrackSource();
        var viewModel = new OverlayViewModel(source, action => action());

        source.Raise(new TrackInfo("Song", artist, null));

        Assert.True(viewModel.IsVisible);
        Assert.False(viewModel.HasArtist);
        Assert.Equal("Song", viewModel.Title);
    }

    [Fact]
    public void Invalid_thumbnail_gives_null_art_but_visible()
    {
        using var source = new FakeTrackSource();
        var viewModel = new OverlayViewModel(source, action => action());

        source.Raise(new TrackInfo("Song", "Band", new byte[] { 1, 2, 3 }));

        Assert.Null(viewModel.AlbumArt);
        Assert.True(viewModel.IsVisible);
    }

    [Fact]
    public void Updates_go_through_dispatcher()
    {
        using var source = new FakeTrackSource();
        var dispatchCalls = 0;
        var insideDispatch = false;
        var changedProperties = new List<string?>();
        var viewModel = new OverlayViewModel(source, action =>
        {
            dispatchCalls++;
            insideDispatch = true;

            try
            {
                action();
            }
            finally
            {
                insideDispatch = false;
            }
        });

        viewModel.PropertyChanged += (_, args) =>
        {
            Assert.True(insideDispatch);
            changedProperties.Add(args.PropertyName);
        };

        source.Raise(new TrackInfo("Song", "Band", null));

        Assert.True(dispatchCalls >= 1);
        Assert.Contains(nameof(OverlayViewModel.Title), changedProperties);
        Assert.Contains(nameof(OverlayViewModel.Artist), changedProperties);
        Assert.Contains(nameof(OverlayViewModel.HasArtist), changedProperties);
        Assert.Contains(nameof(OverlayViewModel.IsVisible), changedProperties);
        Assert.Contains(nameof(OverlayViewModel.Accent), changedProperties);
        Assert.Contains(nameof(OverlayViewModel.ArtistTint), changedProperties);
        Assert.Contains(nameof(OverlayViewModel.ArtistText), changedProperties);
    }

    [Fact]
    public void Dropped_dispatch_does_not_change_properties()
    {
        using var source = new FakeTrackSource();
        var changes = 0;
        var viewModel = new OverlayViewModel(source, _ => { });

        viewModel.PropertyChanged += (_, _) => changes++;
        source.Raise(new TrackInfo("Song", "Band", null));

        Assert.Equal(0, changes);
        Assert.False(viewModel.IsVisible);
        Assert.Empty(viewModel.Title);
        Assert.Empty(viewModel.Artist);
        Assert.False(viewModel.HasArtist);
        Assert.Null(viewModel.AlbumArt);
    }

    [Fact]
    public async Task Background_event_waits_for_dispatch_before_updating()
    {
        using var source = new FakeTrackSource();
        var pending = new ConcurrentQueue<Action>();
        var viewModel = new OverlayViewModel(source, pending.Enqueue);

        await Task.Run(() => source.Raise(new TrackInfo("Song", "Band", null)));

        Assert.False(viewModel.IsVisible);
        Assert.Empty(viewModel.Title);
        Assert.True(pending.TryDequeue(out var update));

        update();

        Assert.True(viewModel.IsVisible);
        Assert.Equal("Song", viewModel.Title);
    }

    [Fact]
    public void Track_without_art_uses_fallback_colors()
    {
        using var source = new FakeTrackSource();
        var viewModel = new OverlayViewModel(source, action => action());

        source.Raise(new TrackInfo("Song", "Band", null));

        Assert.Equal(Color.FromRgb(0x28, 0x28, 0x28), viewModel.Accent);
        Assert.Equal(Color.FromRgb(0xD9, 0xD9, 0xD9), viewModel.ArtistTint);
    }

    [Fact]
    public void Track_with_red_art_sets_red_accent()
    {
        using var source = new FakeTrackSource();
        var viewModel = new OverlayViewModel(source, action => action());

        source.Raise(new TrackInfo("Song", "Band", CreateRedPng()));

        Assert.Equal(Color.FromRgb(89, 23, 23), viewModel.Accent);
        Assert.NotNull(viewModel.AlbumArt);
        Assert.True(viewModel.AlbumArt.IsFrozen);
    }

    [Theory]
    [InlineData("Band", "· Band")]
    [InlineData("", "")]
    [InlineData("  ", "")]
    public void ArtistText_has_separator_or_is_empty(string artist, string expected)
    {
        using var source = new FakeTrackSource();
        var viewModel = new OverlayViewModel(source, action => action());

        source.Raise(new TrackInfo("Song", artist, null));

        Assert.Equal(expected, viewModel.ArtistText);
    }

    [Fact]
    public void Queued_null_track_preserves_last_colors()
    {
        using var source = new FakeTrackSource();
        var pending = new Queue<Action>();
        var viewModel = new OverlayViewModel(source, pending.Enqueue);

        source.Raise(new TrackInfo("Song", "Band", CreateRedPng()));
        source.Raise(null);

        Assert.Equal(Color.FromRgb(0x28, 0x28, 0x28), viewModel.Accent);
        Assert.Empty(viewModel.ArtistText);

        pending.Dequeue()();

        var accent = viewModel.Accent;
        var tint = viewModel.ArtistTint;

        pending.Dequeue()();

        Assert.False(viewModel.IsVisible);
        Assert.Empty(viewModel.ArtistText);
        Assert.Equal(accent, viewModel.Accent);
        Assert.Equal(tint, viewModel.ArtistTint);
    }

    private static byte[] CreateRedPng()
    {
        var bitmap = BitmapSource.Create(
            1, 1, 96, 96, PixelFormats.Bgra32, null,
            new byte[] { 0x30, 0x30, 0xE0, 255 }, 4);
        var encoder = new PngBitmapEncoder();
        using var stream = new MemoryStream();

        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        encoder.Save(stream);

        return stream.ToArray();
    }
}

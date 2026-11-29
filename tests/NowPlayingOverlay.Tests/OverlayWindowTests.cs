using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using NowPlayingOverlay.Core;

namespace NowPlayingOverlay.Tests;

public sealed class OverlayWindowTests
{
    [Fact]
    public void Window_visibility_follows_tracks_without_losing_binding()
    {
        WithWindow((window, source) =>
        {
            Assert.Equal(Visibility.Collapsed, window.Visibility);

            source.Raise(new TrackInfo("Song", "Band", null));
            FlushDispatcher();

            Assert.True(window.IsVisible);
            Assert.Equal("Song", FindText(window, "Title").Text);

            source.Raise(null);
            FlushDispatcher();

            Assert.False(window.IsVisible);

            source.Raise(new TrackInfo("Next song", "Next band", null));
            FlushDispatcher();

            Assert.True(window.IsVisible);
            Assert.Equal("Next song", FindText(window, "Title").Text);
        });
    }

    [Fact]
    public void Pill_has_spec_shape_and_colors()
    {
        WithWindow((window, source) =>
        {
            source.Raise(new TrackInfo("Song", "Band", null));
            FlushDispatcher();

            var pill = Assert.IsType<Border>(window.FindName("Pill"));
            var background = Assert.IsType<SolidColorBrush>(pill.Background);
            var border = Assert.IsType<SolidColorBrush>(pill.BorderBrush);
            var title = FindText(window, "Title");
            var artist = FindText(window, "ArtistText");

            Assert.Equal(36, window.ActualHeight);
            Assert.Equal(SizeToContent.Width, window.SizeToContent);
            Assert.InRange(window.ActualWidth, 57, 280);
            Assert.Equal(new CornerRadius(18), pill.CornerRadius);
            Assert.Equal(new Thickness(1), pill.BorderThickness);
            Assert.Equal(new Thickness(4, 0, 14, 0), pill.Padding);
            Assert.Equal(Color.FromArgb(0x24, 255, 255, 255), border.Color);
            Assert.Equal(0.82, background.Opacity);
            Assert.Equal(Color.FromRgb(0x28, 0x28, 0x28), background.Color);
            Assert.Equal(13, title.FontSize);
            Assert.Equal(FontWeights.SemiBold, title.FontWeight);
            Assert.Equal(Colors.White, Assert.IsType<SolidColorBrush>(title.Foreground).Color);
            Assert.Equal(12, artist.FontSize);
            Assert.Equal("· Band", artist.Text);
            Assert.Equal(Color.FromRgb(0xD9, 0xD9, 0xD9), Assert.IsType<SolidColorBrush>(artist.Foreground).Color);
        });
    }

    [Fact]
    public void Native_window_keeps_click_through_and_top_center_placement()
    {
        WithWindow((window, source) =>
        {
            source.Raise(new TrackInfo("Song", "Band", null));
            FlushDispatcher();

            var handle = new WindowInteropHelper(window).EnsureHandle();
            var styles = GetWindowLong(handle, -20);

            Assert.Equal(0x080800A0, styles & 0x080800A0);
            AssertCentered(window, SystemParameters.WorkArea);
            Assert.Equal(WindowStyle.None, window.WindowStyle);
            Assert.True(window.AllowsTransparency);
            Assert.True(window.Topmost);
            Assert.False(window.ShowInTaskbar);
            Assert.False(window.ShowActivated);
            Assert.Equal(1, window.Opacity);
        });
    }

    [Fact]
    public void Window_recenters_when_track_changes_width()
    {
        var workArea = new Rect(100, 50, 1820, 1030);

        WithWindow((window, source) =>
        {
            source.Raise(new TrackInfo("Hi", "", null));
            FlushDispatcher();
            window.UpdateLayout();

            var shortWidth = window.ActualWidth;
            var shortLeft = window.Left;

            Assert.InRange(shortWidth, 57, 279);
            AssertCentered(window, workArea);

            source.Raise(new TrackInfo(new string('가', 200), "Band", null));
            FlushDispatcher();
            window.UpdateLayout();

            Assert.Equal(280, window.ActualWidth);
            Assert.NotEqual(shortLeft, window.Left);
            AssertCentered(window, workArea);

            source.Raise(new TrackInfo("Hi", "", null));
            FlushDispatcher();
            window.UpdateLayout();

            Assert.Equal(shortWidth, window.ActualWidth);
            AssertCentered(window, workArea);
        }, () => workArea);
    }

    [Fact]
    public void Long_text_runs_marquee_and_short_text_stops_it()
    {
        WithWindow((window, source) =>
        {
            source.Raise(new TrackInfo(new string('가', 200), new string('ア', 200), null));
            FlushDispatcher();

            var text = Assert.IsType<StackPanel>(window.FindName("MarqueeText"));
            var viewport = Assert.IsAssignableFrom<FrameworkElement>(window.FindName("MarqueeViewport"));
            var title = FindText(window, "Title");
            var artist = FindText(window, "ArtistText");

            Assert.True(window.IsMarqueeRunning);
            Assert.Equal(TextTrimming.None, title.TextTrimming);
            Assert.Equal(TextTrimming.None, artist.TextTrimming);
            Assert.Equal(TextWrapping.NoWrap, title.TextWrapping);
            Assert.Equal(TextWrapping.NoWrap, artist.TextWrapping);
            Assert.Equal(224, viewport.ActualWidth);
            Assert.True(viewport.ClipToBounds);
            Assert.True(text.ActualWidth > viewport.ActualWidth);
            Assert.Null(VisualTreeHelper.GetClip(text));

            source.Raise(new TrackInfo("Hi", "", null));
            FlushDispatcher();

            Assert.False(window.IsMarqueeRunning);
            Assert.Equal(0, Assert.IsType<TranslateTransform>(text.RenderTransform).X);
        });
    }

    [Fact]
    public void Track_change_restarts_marquee_from_zero()
    {
        WithWindow((window, source) =>
        {
            source.Raise(new TrackInfo(new string('가', 200), "Band", null));
            FlushDispatcher();

            var text = Assert.IsType<StackPanel>(window.FindName("MarqueeText"));
            var transform = Assert.IsType<TranslateTransform>(text.RenderTransform);
            var storyboard = GetStoryboard(window, "marqueeStoryboard");

            Assert.True(transform.HasAnimatedProperties,
                $"Marquee animation missing; state={storyboard.GetCurrentState(window)}, time={storyboard.GetCurrentTime(window)}");
            storyboard.SeekAlignedToLastTick(window, TimeSpan.FromSeconds(2.5), TimeSeekOrigin.BeginTime);

            Assert.Equal(TimeSpan.FromSeconds(2.5), storyboard.GetCurrentTime(window));
            Assert.Equal(-30, transform.X, 3);

            source.Raise(new TrackInfo(new string('나', 200), "Band", null));

            Assert.Equal(0, transform.X);

            FlushDispatcher();

            Assert.True(window.IsMarqueeRunning);
            Assert.Equal(0, transform.X);
        });
    }

    [Fact]
    public void Empty_artist_collapses_and_invalid_art_shows_placeholder()
    {
        WithWindow((window, source) =>
        {
            source.Raise(new TrackInfo("Video", "", new byte[] { 1, 2, 3 }));
            FlushDispatcher();

            var artist = FindText(window, "ArtistText");
            var art = Assert.IsType<Ellipse>(window.FindName("Art"));
            var placeholder = Assert.IsType<Ellipse>(window.FindName("ArtPlaceholder"));

            Assert.True(window.IsVisible);
            Assert.Equal("Video", FindText(window, "Title").Text);
            Assert.Equal(Visibility.Collapsed, artist.Visibility);
            Assert.Equal(0, artist.ActualHeight);
            Assert.Null(Assert.IsType<ImageBrush>(art.Fill).ImageSource);
            Assert.True(placeholder.IsVisible);
            Assert.Equal(Color.FromRgb(0x3A, 0x3A, 0x3A), Assert.IsType<SolidColorBrush>(placeholder.Fill).Color);
            Assert.Equal(28, placeholder.ActualWidth);
            Assert.Equal(28, placeholder.ActualHeight);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Same_track_metadata_or_art_refresh_keeps_marquee_progress(bool replaceArt)
    {
        WithWindow((window, source) =>
        {
            var title = new string('가', 200);
            var redArt = CreateSolidPng(Colors.Red);

            source.Raise(new TrackInfo(title, "Band", redArt));
            FlushDispatcher();

            var text = Assert.IsType<StackPanel>(window.FindName("MarqueeText"));
            var transform = Assert.IsType<TranslateTransform>(text.RenderTransform);
            var storyboard = GetStoryboard(window, "marqueeStoryboard");

            storyboard.SeekAlignedToLastTick(window, TimeSpan.FromSeconds(2.5), TimeSeekOrigin.BeginTime);

            Assert.Equal(-30, transform.X, 3);

            var nextArt = replaceArt ? CreateSolidPng(Colors.Blue) : redArt;

            source.Raise(new TrackInfo(title, "Band", nextArt));

            Assert.Equal(-30, transform.X, 3);

            FlushDispatcher();

            Assert.Same(storyboard, GetStoryboard(window, "marqueeStoryboard"));
            Assert.True(transform.X < -29.9);

            if (replaceArt)
            {
                var colorStoryboard = GetStoryboard(window, "colorStoryboard");
                var pill = Assert.IsType<Border>(window.FindName("Pill"));
                var brush = Assert.IsType<SolidColorBrush>(pill.Background);

                colorStoryboard.SeekAlignedToLastTick(window, TimeSpan.FromMilliseconds(300), TimeSeekOrigin.BeginTime);

                Assert.Equal(Color.FromRgb(23, 23, 89), brush.Color);
            }
        });
    }

    [Fact]
    public void Work_area_change_repositions_on_the_window_dispatcher()
    {
        var workArea = new Rect(0, 0, 1920, 1040);

        WithWindow((window, source) =>
        {
            source.Raise(new TrackInfo("Song", "Band", null));
            FlushDispatcher();

            var oldLeft = window.Left;

            AssertCentered(window, workArea);

            workArea = new Rect(100, 50, 1280, 720);

            Task.Run(() => window.OnSystemParametersChanged(
                null,
                new PropertyChangedEventArgs(nameof(SystemParameters.WorkArea))))
                .GetAwaiter().GetResult();

            Assert.Equal(oldLeft, window.Left);
            Assert.Equal(12, window.Top);

            FlushDispatcher();

            AssertCentered(window, workArea);
        }, () => workArea);
    }

    [Fact]
    public void Background_sets_first_color_then_fades_to_the_next_color()
    {
        WithWindow((window, source) =>
        {
            source.Raise(new TrackInfo("Red", "", CreateSolidPng(Colors.Red)));
            FlushDispatcher();

            var pill = Assert.IsType<Border>(window.FindName("Pill"));
            var brush = Assert.IsType<SolidColorBrush>(pill.Background);
            var first = brush.Color;

            Assert.Equal(Color.FromRgb(89, 23, 23), first);
            Assert.False(brush.HasAnimatedProperties);

            source.Raise(new TrackInfo("Blue", "", CreateSolidPng(Colors.Blue)));
            FlushDispatcher();

            var animation = GetStoryboard(window, "colorStoryboard");

            Assert.True(brush.HasAnimatedProperties,
                $"Color animation missing; state={animation.GetCurrentState(window)}, time={animation.GetCurrentTime(window)}");
            animation.SeekAlignedToLastTick(window, TimeSpan.FromMilliseconds(150), TimeSeekOrigin.BeginTime);

            Assert.Equal(TimeSpan.FromMilliseconds(150), animation.GetCurrentTime(window));
            Assert.InRange(brush.Color.R, (byte)24, (byte)88);
            Assert.InRange(brush.Color.B, (byte)24, (byte)88);

            animation.SeekAlignedToLastTick(window, TimeSpan.FromMilliseconds(300), TimeSeekOrigin.BeginTime);

            Assert.Equal(Color.FromRgb(23, 23, 89), brush.Color);
        });
    }

    private static void AssertCentered(OverlayWindow window, Rect workArea)
    {
        var expectedLeft = workArea.Left + (workArea.Width - window.ActualWidth) / 2;

        Assert.InRange(window.Left, expectedLeft - 0.5, expectedLeft + 0.5);
        Assert.Equal(workArea.Top + 12, window.Top);
    }

    private static Storyboard GetStoryboard(OverlayWindow window, string name)
    {
        var field = typeof(OverlayWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.NotNull(field);

        return Assert.IsType<Storyboard>(field.GetValue(window));
    }

    private static byte[] CreateSolidPng(Color color)
    {
        var bitmap = BitmapSource.Create(
            1, 1, 96, 96, PixelFormats.Bgra32, null,
            new byte[] { color.B, color.G, color.R, color.A }, 4);
        var encoder = new PngBitmapEncoder();
        using var stream = new MemoryStream();

        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        encoder.Save(stream);

        return stream.ToArray();
    }

    private static void WithWindow(
        Action<OverlayWindow, FakeTrackSource> check,
        Func<Rect>? getWorkArea = null)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            using var source = new FakeTrackSource();
            OverlayWindow? window = null;

            try
            {
                window = getWorkArea is null
                    ? new OverlayWindow()
                    : new OverlayWindow(getWorkArea);
                window.DataContext = new OverlayViewModel(source, action => action());

                check(window, source);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
            finally
            {
                window?.Close();
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    private static void FlushDispatcher()
    {
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static TextBlock FindText(DependencyObject root, string propertyName)
    {
        return Descendants<TextBlock>(root).Single(
            text => text.GetBindingExpression(TextBlock.TextProperty)?.ParentBinding.Path.Path == propertyName);
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);

            if (child is T match)
            {
                yield return match;
            }

            foreach (var descendant in Descendants<T>(child))
            {
                yield return descendant;
            }
        }
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr window, int index);
}

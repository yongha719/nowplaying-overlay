using System.Runtime.ExceptionServices;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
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
    public void Long_title_and_artist_stay_single_line_inside_fixed_window()
    {
        WithWindow((window, source) =>
        {
            source.Raise(new TrackInfo(new string('가', 200), new string('ア', 200), null));
            FlushDispatcher();
            window.UpdateLayout();

            var title = FindText(window, "Title");
            var artist = FindText(window, "Artist");

            Assert.Equal(340, window.ActualWidth);
            Assert.Equal(96, window.ActualHeight);
            Assert.Equal(TextTrimming.CharacterEllipsis, title.TextTrimming);
            Assert.Equal(TextTrimming.CharacterEllipsis, artist.TextTrimming);
            Assert.Equal(TextWrapping.NoWrap, title.TextWrapping);
            Assert.Equal(TextWrapping.NoWrap, artist.TextWrapping);
            Assert.InRange(title.ActualWidth, 1, 232);
            Assert.InRange(artist.ActualWidth, 1, 232);
        });
    }

    [Fact]
    public void Empty_artist_collapses_its_line_and_invalid_art_keeps_placeholder()
    {
        WithWindow((window, source) =>
        {
            source.Raise(new TrackInfo("Video", "", new byte[] { 1, 2, 3 }));
            FlushDispatcher();
            window.UpdateLayout();

            var artist = FindText(window, "Artist");
            var art = Descendants<Image>(window).Single();
            var placeholder = Assert.IsType<Border>(art.Parent);

            Assert.True(window.IsVisible);
            Assert.Equal("Video", FindText(window, "Title").Text);
            Assert.Equal(Visibility.Collapsed, artist.Visibility);
            Assert.Equal(0, artist.ActualHeight);
            Assert.Null(art.Source);
            Assert.NotNull(placeholder.Background);
            Assert.Equal(76, placeholder.ActualWidth);
            Assert.Equal(76, placeholder.ActualHeight);
        });
    }

    [Fact]
    public void Native_window_keeps_click_through_styles_and_primary_work_area_placement()
    {
        WithWindow((window, _) =>
        {
            var handle = new WindowInteropHelper(window).EnsureHandle();
            var styles = GetWindowLong(handle, -20);
            var workArea = SystemParameters.WorkArea;
            var background = Assert.IsType<Border>(window.Content);
            var brush = Assert.IsType<SolidColorBrush>(background.Background);

            Assert.Equal(0x080800A0, styles & 0x080800A0);
            Assert.Equal(workArea.Right - 356, window.Left);
            Assert.Equal(workArea.Bottom - 112, window.Top);
            Assert.Equal(WindowStyle.None, window.WindowStyle);
            Assert.True(window.AllowsTransparency);
            Assert.True(window.Topmost);
            Assert.False(window.ShowInTaskbar);
            Assert.False(window.ShowActivated);
            Assert.Equal(1, window.Opacity);
            Assert.Equal(Colors.Black, brush.Color);
            Assert.Equal(0.70, brush.Opacity);
            Assert.Equal(new CornerRadius(12), background.CornerRadius);
        });
    }

    [Fact]
    public void Work_area_change_repositions_on_the_window_dispatcher()
    {
        var workArea = new Rect(0, 0, 1920, 1040);

        WithWindow((window, _) =>
        {
            new WindowInteropHelper(window).EnsureHandle();

            Assert.Equal(1564, window.Left);
            Assert.Equal(928, window.Top);

            workArea = new Rect(0, 0, 1280, 720);

            Task.Run(() => window.OnSystemParametersChanged(
                null,
                new PropertyChangedEventArgs(nameof(SystemParameters.WorkArea))))
                .GetAwaiter().GetResult();

            Assert.Equal(1564, window.Left);
            Assert.Equal(928, window.Top);

            FlushDispatcher();

            Assert.Equal(924, window.Left);
            Assert.Equal(608, window.Top);
        }, () => workArea);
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

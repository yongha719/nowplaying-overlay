using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using NowPlayingOverlay.Core;

namespace NowPlayingOverlay;

public partial class OverlayWindow : Window
{
    private const double TextViewportWidth = 224;
    private readonly Func<Rect> getWorkArea;
    private readonly SolidColorBrush background;
    private OverlayViewModel? viewModel;
    private DispatcherOperation? pendingRefresh;
    private Storyboard? marqueeStoryboard;
    private Storyboard? colorStoryboard;
    private Color? lastAccent;
    private (string? Title, string? ArtistText, bool IsVisible) marqueeContent;
    private bool marqueeRefreshPending;
    private bool closed;

    internal bool IsMarqueeRunning => marqueeStoryboard is not null;

    public OverlayWindow() : this(() => SystemParameters.WorkArea)
    {
    }

    internal OverlayWindow(Func<Rect> getWorkArea)
    {
        this.getWorkArea = getWorkArea;

        InitializeComponent();

        background = ((SolidColorBrush)Pill.Background).Clone();
        Pill.Background = background;
        DataContextChanged += OnDataContextChanged;
        SizeChanged += (_, _) => UpdatePlacement();
        SourceInitialized += (_, _) =>
        {
            ClickThrough.Apply(this);
            UpdatePlacement();
            SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;
        };
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (viewModel is not null)
        {
            viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        viewModel = e.NewValue as OverlayViewModel;

        if (viewModel is not null)
        {
            viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        QueueVisualRefresh();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(OverlayViewModel.Title)
            or nameof(OverlayViewModel.ArtistText)
            or nameof(OverlayViewModel.Accent)
            or nameof(OverlayViewModel.IsVisible))
        {
            QueueVisualRefresh();
        }
    }

    private void QueueVisualRefresh()
    {
        var content = (viewModel?.Title, viewModel?.ArtistText, viewModel?.IsVisible == true);

        if (marqueeContent != content)
        {
            StopMarquee();
            marqueeContent = content;
            marqueeRefreshPending = true;
        }

        if (closed || pendingRefresh?.Status == DispatcherOperationStatus.Pending)
        {
            return;
        }

        // Loaded priority runs after data binding and coalesces the track's notifications.
        pendingRefresh = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            pendingRefresh = null;

            if (!closed && viewModel?.IsVisible == true)
            {
                if (marqueeRefreshPending)
                {
                    StartMarquee();
                }

                UpdateAccent(viewModel.Accent);
            }

            marqueeRefreshPending = false;
        }));
    }

    private void StartMarquee()
    {
        MarqueeText.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        var frames = MarqueePlan.Create(MarqueeText.DesiredSize.Width, TextViewportWidth);

        if (frames is null)
        {
            return;
        }

        var animation = new DoubleAnimationUsingKeyFrames
        {
            RepeatBehavior = RepeatBehavior.Forever
        };

        foreach (var frame in frames)
        {
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(frame.X, KeyTime.FromTimeSpan(frame.At)));
        }

        Storyboard.SetTarget(animation, MarqueeText);
        Storyboard.SetTargetProperty(animation, new PropertyPath(
            "(0).(1)",
            UIElement.RenderTransformProperty,
            TranslateTransform.XProperty));

        marqueeStoryboard = new Storyboard();
        marqueeStoryboard.Children.Add(animation);
        marqueeStoryboard.Begin(this, HandoffBehavior.SnapshotAndReplace, true);
    }

    private void StopMarquee()
    {
        marqueeStoryboard?.Remove(this);
        marqueeStoryboard = null;
        MarqueeOffset.BeginAnimation(TranslateTransform.XProperty, null);
        MarqueeOffset.X = 0;
    }

    private void UpdateAccent(Color accent)
    {
        if (lastAccent == accent)
        {
            return;
        }

        var from = background.Color;
        var isFirstColor = lastAccent is null;

        colorStoryboard?.Remove(this);
        background.BeginAnimation(SolidColorBrush.ColorProperty, null);
        background.Color = accent;
        lastAccent = accent;

        if (isFirstColor)
        {
            return;
        }

        var animation = new ColorAnimation(from, accent, TimeSpan.FromMilliseconds(300))
        {
            FillBehavior = FillBehavior.Stop
        };

        Storyboard.SetTarget(animation, Pill);
        Storyboard.SetTargetProperty(animation, new PropertyPath(
            "(0).(1)",
            Border.BackgroundProperty,
            SolidColorBrush.ColorProperty));

        colorStoryboard = new Storyboard();
        colorStoryboard.Children.Add(animation);
        colorStoryboard.Begin(this, HandoffBehavior.SnapshotAndReplace, true);
    }

    internal void OnSystemParametersChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SystemParameters.WorkArea))
        {
            return;
        }

        Dispatcher.BeginInvoke(() =>
        {
            if (!closed)
            {
                UpdatePlacement();
            }
        });
    }

    private void UpdatePlacement()
    {
        var position = WindowPlacement.TopCenter(getWorkArea(), ActualWidth, 12);

        Left = position.X;
        Top = position.Y;
    }

    protected override void OnClosed(EventArgs e)
    {
        closed = true;
        pendingRefresh?.Abort();
        SystemParameters.StaticPropertyChanged -= OnSystemParametersChanged;

        if (viewModel is not null)
        {
            viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        StopMarquee();
        colorStoryboard?.Remove(this);
        base.OnClosed(e);
    }
}

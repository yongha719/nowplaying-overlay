using System;
using System.ComponentModel;
using System.Windows;
using NowPlayingOverlay.Core;

namespace NowPlayingOverlay;

public partial class OverlayWindow : Window
{
    private readonly Func<Rect> getWorkArea;
    private bool closed;

    public OverlayWindow() : this(() => SystemParameters.WorkArea)
    {
    }

    internal OverlayWindow(Func<Rect> getWorkArea)
    {
        this.getWorkArea = getWorkArea;

        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            ClickThrough.Apply(this);
            UpdatePlacement();
            SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;
        };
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
        var position = WindowPlacement.BottomRight(
            getWorkArea(),
            new Size(340, 96),
            16);

        Left = position.X;
        Top = position.Y;
    }

    protected override void OnClosed(EventArgs e)
    {
        closed = true;
        SystemParameters.StaticPropertyChanged -= OnSystemParametersChanged;
        base.OnClosed(e);
    }
}

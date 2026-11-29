using System.Threading;
using System.Windows;
using System.Windows.Interop;
using NowPlayingOverlay.Core;

namespace NowPlayingOverlay;

public partial class App : Application
{
    private Mutex? instanceMutex;
    private bool ownsMutex;
    private SmtcTrackSource? source;
    private TrayIcon? trayIcon;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        instanceMutex = new Mutex(true, "NowPlayingOverlay.SingleInstance", out ownsMutex);

        if (!ownsMutex)
        {
            Shutdown();

            return;
        }

        source = new SmtcTrackSource();

        var viewModel = new OverlayViewModel(source, action => Dispatcher.BeginInvoke(action));
        var window = new OverlayWindow { DataContext = viewModel };

        MainWindow = window;
        new WindowInteropHelper(window).EnsureHandle();

        trayIcon = new TrayIcon(onExit: () =>
        {
            DisposeResources();
            Shutdown();
        });

        // Visibility is controlled by the binding; Show() would replace that binding.
        await source.StartAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        DisposeResources();
        base.OnExit(e);
    }

    private void DisposeResources()
    {
        source?.Dispose();
        source = null;

        trayIcon?.Dispose();
        trayIcon = null;

        if (ownsMutex)
        {
            instanceMutex?.ReleaseMutex();
            ownsMutex = false;
        }

        instanceMutex?.Dispose();
        instanceMutex = null;
    }
}

using System;
using System.Drawing;
using System.Windows.Forms;

namespace NowPlayingOverlay;

public sealed class TrayIcon : IDisposable
{
    private readonly ContextMenuStrip menu;
    private readonly NotifyIcon icon;
    private bool disposed;

    public TrayIcon(Action onExit)
    {
        menu = new ContextMenuStrip();
        menu.Items.Add("종료", null, (_, _) => onExit());

        icon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "Now Playing Overlay",
            ContextMenuStrip = menu,
            Visible = true
        };
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        icon.Visible = false;
        icon.Dispose();
        menu.Dispose();
    }
}

using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace NowPlayingOverlay.Core;

public static class ClickThrough
{
    public const int ExtraStyles = 0x20 | 0x80000 | 0x80 | 0x8000000;
    private const int GwlExStyle = -20;

    public static int ComputeExStyle(int current)
    {
        return current | ExtraStyles;
    }

    public static void Apply(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var current = GetWindowLong(handle, GwlExStyle);

        SetWindowLong(handle, GwlExStyle, ComputeExStyle(current));
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr window, int index, int value);
}

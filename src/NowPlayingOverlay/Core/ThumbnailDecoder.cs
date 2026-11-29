using System;
using System.IO;
using System.Windows.Media.Imaging;

namespace NowPlayingOverlay.Core;

public static class ThumbnailDecoder
{
    private const int MaximumPixelSize = 256;

    public static BitmapSource? TryDecode(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0)
        {
            return null;
        }

        try
        {
            using var stream = new MemoryStream(bytes);
            var frame = BitmapFrame.Create(
                stream,
                BitmapCreateOptions.DelayCreation,
                BitmapCacheOption.None);
            var bitmap = new BitmapImage();

            stream.Position = 0;

            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;

            // Limit the larger edge, preserve aspect ratio, and never upscale small art.
            if (frame.PixelWidth >= frame.PixelHeight && frame.PixelWidth > MaximumPixelSize)
            {
                bitmap.DecodePixelWidth = MaximumPixelSize;
            }
            else if (frame.PixelHeight > MaximumPixelSize)
            {
                bitmap.DecodePixelHeight = MaximumPixelSize;
            }

            bitmap.EndInit();
            bitmap.Freeze();

            return bitmap;
        }
        catch (Exception)
        {
            return null;
        }
    }
}

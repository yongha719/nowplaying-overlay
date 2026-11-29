using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NowPlayingOverlay.Core;

namespace NowPlayingOverlay.Tests;

public sealed class HelperTests
{
    [Fact]
    public void BottomRight_places_window_inside_work_area_with_margin()
    {
        var point = WindowPlacement.BottomRight(
            new Rect(0, 0, 1920, 1040),
            new Size(340, 96),
            16);

        Assert.Equal(1564, point.X);
        Assert.Equal(928, point.Y);
    }

    [Fact]
    public void BottomRight_respects_offset_work_area()
    {
        var point = WindowPlacement.BottomRight(
            new Rect(100, 50, 1820, 1030),
            new Size(340, 96),
            16);

        Assert.Equal(1564, point.X);
        Assert.Equal(968, point.Y);
    }

    [Fact]
    public void ComputeExStyle_adds_flags_and_keeps_existing()
    {
        Assert.Equal(0x080801A0, ClickThrough.ComputeExStyle(0x100));
        Assert.Equal(0x080800A0, ClickThrough.ExtraStyles);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 1, 2, 3, 4 })]
    public void TryDecode_returns_null_for_invalid(byte[]? bytes)
    {
        Assert.Null(ThumbnailDecoder.TryDecode(bytes));
    }

    [Fact]
    public void TryDecode_decodes_png()
    {
        var pixels = new byte[]
        {
            255, 0, 0, 255, 0, 255, 0, 255,
            0, 0, 255, 255, 255, 255, 255, 255
        };
        var source = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, pixels, 8);
        var encoder = new PngBitmapEncoder();
        using var stream = new MemoryStream();

        encoder.Frames.Add(BitmapFrame.Create(source));
        encoder.Save(stream);

        var bitmap = ThumbnailDecoder.TryDecode(stream.ToArray());

        Assert.NotNull(bitmap);
        Assert.True(bitmap.IsFrozen);
        Assert.Equal(2, bitmap.PixelWidth);
        Assert.Equal(2, bitmap.PixelHeight);
    }

    [Theory]
    [InlineData(3000, 1500, 256, 128)]
    [InlineData(1500, 3000, 128, 256)]
    public void TryDecode_bounds_large_artwork_and_preserves_aspect_ratio(
        int width,
        int height,
        int expectedWidth,
        int expectedHeight)
    {
        var pixels = new byte[width * height * 4];
        var source = BitmapSource.Create(
            width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        var encoder = new PngBitmapEncoder();
        using var stream = new MemoryStream();

        encoder.Frames.Add(BitmapFrame.Create(source));
        encoder.Save(stream);

        var bitmap = ThumbnailDecoder.TryDecode(stream.ToArray());

        Assert.NotNull(bitmap);
        Assert.Equal(expectedWidth, bitmap.PixelWidth);
        Assert.Equal(expectedHeight, bitmap.PixelHeight);
        Assert.True(bitmap.IsFrozen);
    }
}

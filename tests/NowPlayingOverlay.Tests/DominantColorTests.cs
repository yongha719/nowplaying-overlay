using System.Windows.Media;
using System.Windows.Media.Imaging;
using NowPlayingOverlay.Core;

namespace NowPlayingOverlay.Tests;

public sealed class DominantColorTests
{
    [Fact]
    public void Extract_null_returns_fallback()
    {
        Assert.Equal(Color.FromRgb(0x28, 0x28, 0x28), DominantColor.Extract(null));
    }

    [Fact]
    public void Extract_solid_red_is_red()
    {
        var bitmap = CreateBitmap(64, 64, (_, _) => Color.FromRgb(0xE0, 0x30, 0x30));
        var color = DominantColor.Extract(bitmap);
        var hsl = DominantColor.ToHsl(color);

        Assert.InRange(hsl.H, 0, 10);
        Assert.True(hsl.S > 0.5);
    }

    [Fact]
    public void Extract_majority_saturated_beats_gray()
    {
        var bitmap = CreateBitmap(32, 32, (x, _) => x < 24
            ? Color.FromRgb(0x20, 0x60, 0xE0)
            : Colors.Gray);
        var color = DominantColor.Extract(bitmap);

        Assert.InRange(DominantColor.ToHsl(color).H, 205, 235);
    }

    [Fact]
    public void Extract_grayscale_returns_fallback()
    {
        var bitmap = CreateBitmap(32, 32, (x, _) =>
        {
            var gray = (byte)(x * 8);

            return Color.FromRgb(gray, gray, gray);
        });

        Assert.Equal(DominantColor.Fallback, DominantColor.Extract(bitmap));
    }

    [Fact]
    public void Extract_ignores_transparent_pixels()
    {
        var bitmap = CreateBitmap(32, 32, (x, _) => x < 16
            ? Color.FromArgb(127, 255, 0, 0)
            : Color.FromArgb(128, 0, 0, 255));

        Assert.Equal(Colors.Blue, DominantColor.Extract(bitmap));
    }

    [Fact]
    public void Extract_fully_transparent_returns_fallback()
    {
        var bitmap = CreateBitmap(32, 32, (_, _) => Color.FromArgb(0, 255, 0, 0));

        Assert.Equal(DominantColor.Fallback, DominantColor.Extract(bitmap));
    }

    [Theory]
    [InlineData("tiny")]
    [InlineData("wide")]
    [InlineData("gray")]
    [InlineData("indexed")]
    public void Extract_handles_odd_formats_and_sizes(string fixture)
    {
        var bitmap = fixture switch
        {
            "tiny" => CreateBitmap(1, 1, (_, _) => Colors.Red),
            "wide" => CreateBitmap(300, 40, (_, _) => Colors.Red),
            "gray" => BitmapSource.Create(
                32, 32, 96, 96, PixelFormats.Gray8, null,
                Enumerable.Repeat((byte)128, 1024).ToArray(), 32),
            _ => BitmapSource.Create(
                32, 32, 96, 96, PixelFormats.Indexed8,
                new BitmapPalette(new[] { Colors.Red }), new byte[1024], 32)
        };

        bitmap.Freeze();

        var expected = fixture == "gray" ? DominantColor.Fallback : Colors.Red;

        Assert.Equal(expected, DominantColor.Extract(bitmap));
    }

    [Fact]
    public async Task Extract_works_off_ui_thread()
    {
        var bitmap = CreateBitmap(64, 64, (_, _) => Color.FromRgb(0xE0, 0x30, 0x30));
        var color = await Task.Run(() => DominantColor.Extract(bitmap));

        Assert.Equal(Color.FromRgb(0xE0, 0x30, 0x30), color);
    }

    [Theory]
    [InlineData(0xF2, 0xC2, 0x30)]
    [InlineData(0x08, 0x02, 0x01)]
    [InlineData(0xFF, 0xFF, 0xFF)]
    [InlineData(0, 0, 0)]
    public void ToBackground_and_ToTint_keep_bright_and_dark_art_readable(
        byte red,
        byte green,
        byte blue)
    {
        var raw = Color.FromRgb(red, green, blue);
        var background = DominantColor.ToBackground(raw);
        var backgroundHsl = DominantColor.ToHsl(background);
        var tintHsl = DominantColor.ToHsl(DominantColor.ToTint(raw));

        Assert.InRange(backgroundHsl.L, 0, 0.221);
        Assert.InRange(backgroundHsl.S, 0, 0.601);
        Assert.InRange(tintHsl.L, 0.84, 0.86);
    }

    [Fact]
    public void ToBackground_darkens_bright_yellow()
    {
        var color = DominantColor.ToBackground(Color.FromRgb(0xF2, 0xC2, 0x30));
        var hsl = DominantColor.ToHsl(color);

        Assert.InRange(hsl.H, 35, 55);
        Assert.InRange(hsl.L, 0, 0.221);
        Assert.InRange(hsl.S, 0, 0.601);
    }

    [Fact]
    public void ToBackground_keeps_already_dark_color()
    {
        var color = Color.FromRgb(0x28, 0x28, 0x28);

        Assert.Equal(color, DominantColor.ToBackground(color));
    }

    [Fact]
    public void ToTint_is_light_same_hue()
    {
        var tint = DominantColor.ToTint(Color.FromRgb(0xC9, 0x6A, 0x3B));
        var hsl = DominantColor.ToHsl(tint);

        Assert.InRange(hsl.L, 0.84, 0.86);
        Assert.InRange(hsl.H, 17.4, 21.5);
        Assert.InRange(hsl.S, 0.55, 0.59);
    }

    [Theory]
    [InlineData(255, 0, 0, 0, 1, 0.5)]
    [InlineData(0, 255, 0, 120, 1, 0.5)]
    [InlineData(0, 0, 255, 240, 1, 0.5)]
    [InlineData(0, 0, 0, 0, 0, 0)]
    [InlineData(255, 255, 255, 0, 0, 1)]
    public void ToHsl_matches_known_colors(
        byte red,
        byte green,
        byte blue,
        double hue,
        double saturation,
        double lightness)
    {
        var hsl = DominantColor.ToHsl(Color.FromRgb(red, green, blue));

        Assert.Equal(hue, hsl.H, 6);
        Assert.Equal(saturation, hsl.S, 6);
        Assert.Equal(lightness, hsl.L, 6);
    }

    private static BitmapSource CreateBitmap(int width, int height, Func<int, int, Color> colorAt)
    {
        var pixels = new byte[width * height * 4];

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var color = colorAt(x, y);
                var offset = (y * width + x) * 4;

                pixels[offset] = color.B;
                pixels[offset + 1] = color.G;
                pixels[offset + 2] = color.R;
                pixels[offset + 3] = color.A;
            }
        }

        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);

        bitmap.Freeze();

        return bitmap;
    }
}

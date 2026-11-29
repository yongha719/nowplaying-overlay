using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NowPlayingOverlay.Core;

public static class DominantColor
{
    public static readonly Color Fallback = Color.FromRgb(0x28, 0x28, 0x28);

    public static Color Extract(BitmapSource? bitmap)
    {
        if (bitmap is null)
        {
            return Fallback;
        }

        try
        {
            BitmapSource sample = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);

            if (sample.PixelWidth > 32 || sample.PixelHeight > 32)
            {
                sample = new TransformedBitmap(
                    sample,
                    new ScaleTransform(32.0 / sample.PixelWidth, 32.0 / sample.PixelHeight));
            }

            var stride = sample.PixelWidth * 4;
            var pixels = new byte[stride * sample.PixelHeight];

            sample.CopyPixels(pixels, stride, 0);

            return SelectBucket(pixels);
        }
        catch (Exception)
        {
            return Fallback;
        }
    }

    private static Color SelectBucket(byte[] pixels)
    {
        var buckets = new (double Weight, int Count, int Red, int Green, int Blue)[12];
        var saturationSum = 0.0;
        var countedPixels = 0;

        for (var offset = 0; offset < pixels.Length; offset += 4)
        {
            if (pixels[offset + 3] < 128)
            {
                continue;
            }

            var red = pixels[offset + 2] / 255.0;
            var green = pixels[offset + 1] / 255.0;
            var blue = pixels[offset] / 255.0;
            var maximum = Math.Max(red, Math.Max(green, blue));
            var minimum = Math.Min(red, Math.Min(green, blue));
            var chroma = maximum - minimum;
            var saturation = maximum == 0 ? 0 : chroma / maximum;
            var hue = Hue(red, green, blue, maximum, chroma);
            var bucketIndex = Math.Min(11, (int)(hue / 30));
            ref var bucket = ref buckets[bucketIndex];

            saturationSum += saturation;
            countedPixels++;
            bucket.Weight += saturation * maximum;
            bucket.Count++;
            bucket.Red += pixels[offset + 2];
            bucket.Green += pixels[offset + 1];
            bucket.Blue += pixels[offset];
        }

        if (countedPixels == 0 || saturationSum / countedPixels < 0.15)
        {
            return Fallback;
        }

        var winner = buckets[0];

        foreach (var bucket in buckets)
        {
            if (bucket.Weight > winner.Weight)
            {
                winner = bucket;
            }
        }

        return Color.FromRgb(
            (byte)(winner.Red / winner.Count),
            (byte)(winner.Green / winner.Count),
            (byte)(winner.Blue / winner.Count));
    }

    public static Color ToBackground(Color raw)
    {
        var (hue, saturation, lightness) = ToHsl(raw);

        if (lightness <= 0.22 && saturation <= 0.60)
        {
            return Color.FromRgb(raw.R, raw.G, raw.B);
        }

        lightness = Math.Min(lightness, 0.22);
        saturation = Math.Min(saturation, 0.60);

        // Round the RGB range inward so 8-bit quantization cannot exceed the HSL caps.
        var minimum = Math.Ceiling(lightness * (1 - saturation) * 255);
        var maximum = Math.Floor(lightness * (1 + saturation) * 255);

        maximum = Math.Min(maximum, Math.Floor(2 * 0.22 * 255) - minimum);
        minimum = Math.Min(minimum, maximum);

        return FromHueRange(hue, minimum, maximum);
    }

    public static Color ToTint(Color raw)
    {
        var (hue, saturation, _) = ToHsl(raw);
        var chroma = (1 - Math.Abs(2 * 0.85 - 1)) * saturation;
        var minimum = (0.85 - chroma / 2) * 255;
        var maximum = (0.85 + chroma / 2) * 255;

        return FromHueRange(hue, minimum, maximum);
    }

    internal static (double H, double S, double L) ToHsl(Color color)
    {
        var red = color.R / 255.0;
        var green = color.G / 255.0;
        var blue = color.B / 255.0;
        var maximum = Math.Max(red, Math.Max(green, blue));
        var minimum = Math.Min(red, Math.Min(green, blue));
        var chroma = maximum - minimum;
        var lightness = (maximum + minimum) / 2;
        var saturation = chroma == 0 ? 0 : chroma / (1 - Math.Abs(2 * lightness - 1));

        return (Hue(red, green, blue, maximum, chroma), saturation, lightness);
    }

    private static double Hue(double red, double green, double blue, double maximum, double chroma)
    {
        if (chroma == 0)
        {
            return 0;
        }

        double segment;

        if (maximum == red)
        {
            segment = (green - blue) / chroma;
        }
        else if (maximum == green)
        {
            segment = (blue - red) / chroma + 2;
        }
        else
        {
            segment = (red - green) / chroma + 4;
        }

        return (segment * 60 + 360) % 360;
    }

    private static Color FromHueRange(double hue, double minimum, double maximum)
    {
        var chroma = maximum - minimum;
        var secondary = chroma * (1 - Math.Abs(hue / 60 % 2 - 1));
        var (red, green, blue) = hue switch
        {
            < 60 => (chroma, secondary, 0.0),
            < 120 => (secondary, chroma, 0.0),
            < 180 => (0.0, chroma, secondary),
            < 240 => (0.0, secondary, chroma),
            < 300 => (secondary, 0.0, chroma),
            _ => (chroma, 0.0, secondary)
        };

        return Color.FromRgb(
            (byte)Math.Round(red + minimum),
            (byte)Math.Round(green + minimum),
            (byte)Math.Round(blue + minimum));
    }
}

using XTools.Core.Settings;
using System.Drawing;
using System.Globalization;

namespace XTools.Platform;

internal static class ColorMath
{
    internal static Color Parse(string value)
    {
        var normalized = AccentColors.TryNormalizeHex(value, out var hex) ? hex : "#0067C0";
        return Color.FromArgb(
            int.Parse(normalized[1..3], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            int.Parse(normalized[3..5], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            int.Parse(normalized[5..7], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    internal static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    internal static string RgbaHex(Color color, byte alpha) => $"#{color.R:X2}{color.G:X2}{color.B:X2}{alpha:X2}";

    internal static double Luminance(Color color)
    {
        static double Linear(byte channel)
        {
            var value = channel / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }

    internal static Color Blend(Color a, Color b, double ratio)
    {
        ratio = Math.Clamp(ratio, 0, 1);
        static byte L(byte x, byte y, double r) => (byte)Math.Round(x * (1 - r) + y * r);
        return Color.FromArgb(L(a.R, b.R, ratio), L(a.G, b.G, ratio), L(a.B, b.B, ratio));
    }

    internal static Color Scale(Color color, double factor) => Color.FromArgb(
        (byte)Math.Clamp((int)Math.Round(color.R * factor), 0, 255),
        (byte)Math.Clamp((int)Math.Round(color.G * factor), 0, 255),
        (byte)Math.Clamp((int)Math.Round(color.B * factor), 0, 255));

    internal static Color FromHsv(double hue, double saturation, double value)
    {
        hue = ((hue % 1) + 1) % 1;
        saturation = Math.Clamp(saturation, 0, 1);
        value = Math.Clamp(value, 0, 1);
        var chroma = value * saturation;
        var sector = hue * 6;
        var x = chroma * (1 - Math.Abs((sector % 2) - 1));
        var m = value - chroma;
        double r, g, b;
        switch ((int)Math.Floor(sector) % 6)
        {
            case 0: (r, g, b) = (chroma, x, 0); break;
            case 1: (r, g, b) = (x, chroma, 0); break;
            case 2: (r, g, b) = (0, chroma, x); break;
            case 3: (r, g, b) = (0, x, chroma); break;
            case 4: (r, g, b) = (x, 0, chroma); break;
            default: (r, g, b) = (chroma, 0, x); break;
        }
        static byte ToByte(double channel) => (byte)Math.Round(Math.Clamp(channel, 0, 1) * 255);
        return Color.FromArgb(ToByte(r + m), ToByte(g + m), ToByte(b + m));
    }

    internal static (double Hue, double Saturation, double Value) ToHsv(Color color)
    {
        var r = color.R / 255.0;
        var g = color.G / 255.0;
        var b = color.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        var saturation = max <= 0 ? 0 : delta / max;
        double hue;
        if (delta <= 0) hue = 0;
        else if (max == r) hue = ((g - b) / delta) % 6;
        else if (max == g) hue = ((b - r) / delta) + 2;
        else hue = ((r - g) / delta) + 4;
        hue /= 6;
        if (hue < 0) hue += 1;
        return (hue, saturation, max);
    }
}

internal static class AccentMath
{
    internal static (double Hue, double Saturation, double Value) ToHsv(Color color) => ColorMath.ToHsv(color);
    internal static Color FromHsv(double hue, double saturation, double value) => ColorMath.FromHsv(hue, saturation, value);
}

using System.Drawing;
using Microsoft.Win32;
using XTools.Core.Settings;

namespace XTools.Platform;

/// <summary>
/// 解析系统主题、强调色及深色模式下的颜色调整。
/// Resolves the system theme and accent, including dark-mode adjustments.
/// </summary>
public static class ThemeService
{
    private const double DarkAccentLightness = 0.65;
    private const double DarkAccentMinLightness = 0.48;

    public static bool ResolveIsDark(AppThemeMode mode) =>
        mode == AppThemeMode.Dark || (mode == AppThemeMode.System && !SystemUsesLightTheme());

    public static Color ResolveAccent(string? key, bool dark)
    {
        var normalized = AccentColors.Normalize(key);
        var source = AccentColors.IsFollowSystem(normalized) ? ResolveSystemAccent() : ColorMath.Parse(normalized);
        return ResolveThemeAccent(source, dark);
    }

    internal static Color ResolveSystemAccent()
    {
        if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null) is int abgr)
            return Color.FromArgb(abgr & 255, (abgr >> 8) & 255, (abgr >> 16) & 255);
        return ColorMath.Parse(AccentColors.DefaultSystemHex);
    }

    private static bool SystemUsesLightTheme() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is not 0;

    internal static Color ResolveThemeAccent(Color source, bool dark)
    {
        if (!dark)
        {
            return source;
        }

        var (hue, saturation, lightness) = ToHsl(source);
        return lightness >= DarkAccentMinLightness
            ? source
            : FromHsl(hue, saturation, DarkAccentLightness);
    }

    private static (double Hue, double Saturation, double Lightness) ToHsl(Color color)
    {
        var r = color.R / 255.0;
        var g = color.G / 255.0;
        var b = color.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2;
        if (Math.Abs(max - min) < 1e-6)
        {
            return (0, 0, l);
        }

        var d = max - min;
        var s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        double h;
        if (max == r)
        {
            h = (g - b) / d + (g < b ? 6 : 0);
        }
        else if (max == g)
        {
            h = (b - r) / d + 2;
        }
        else
        {
            h = (r - g) / d + 4;
        }

        return (h / 6, s, l);
    }

    private static Color FromHsl(double hue, double saturation, double lightness)
    {
        static double HueToRgb(double p, double q, double t)
        {
            if (t < 0)
            {
                t += 1;
            }
            else if (t > 1)
            {
                t -= 1;
            }

            if (t < 1.0 / 6.0)
            {
                return p + ((q - p) * 6 * t);
            }

            if (t < 0.5)
            {
                return q;
            }

            if (t < 2.0 / 3.0)
            {
                return p + ((q - p) * (2.0 / 3.0 - t) * 6);
            }

            return p;
        }

        static byte ToByte(double value) => (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);

        if (saturation <= 0)
        {
            var gray = ToByte(lightness);
            return Color.FromArgb(gray, gray, gray);
        }

        var q = lightness < 0.5 ? lightness * (1 + saturation) : lightness + saturation - (lightness * saturation);
        var p = (2 * lightness) - q;
        return Color.FromArgb(
            ToByte(HueToRgb(p, q, hue + (1.0 / 3.0))),
            ToByte(HueToRgb(p, q, hue)),
            ToByte(HueToRgb(p, q, hue - (1.0 / 3.0))));
    }

}

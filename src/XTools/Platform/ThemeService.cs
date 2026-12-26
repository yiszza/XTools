using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using FluentAvalonia.Styling;
using XTools.Core.Settings;

namespace XTools.Platform;

/// <summary>
/// 把设置里的主题与主题色应用到 Avalonia 应用。设置窗口与主窗口都通过主题字典/动态资源跟随它。
/// <c>system</c> 读取 Windows 强调色，调色板与自定义色使用 <c>#RRGGBB</c>；深色主题下偏暗的颜色会提亮成
/// Windows 11 深色模式里的浅色强调色，旧版偏亮的色值保持不变。
/// Applies the theme preference and accent color from settings to the Avalonia application. Both the settings
/// window and the main window follow it through theme dictionaries and dynamic resources. <c>system</c> reads the
/// Windows accent color; palette and custom colors are <c>#RRGGBB</c>. In the dark theme a dark color is raised to
/// the lighter Windows 11 dark-mode accent, while already-light colors stay unchanged.
/// </summary>
public static class ThemeService
{
    private const double DarkAccentLightness = 0.65;
    private const double DarkAccentMinLightness = 0.48;

    private static bool _hooked;
    private static string _accentKey = AccentColors.DefaultKey;

    /// <summary>
    /// 主题色变化时触发，供自行缓存画刷的视图模型刷新。
    /// Raised when the accent color changes so view models that cache brushes can refresh.
    /// </summary>
    public static event EventHandler? AccentChanged;

    /// <summary>
    /// 当前浅色/深色解析后的主题色。
    /// The accent color resolved for the current light or dark theme.
    /// </summary>
    public static Color CurrentAccent { get; private set; } = Color.Parse(AccentColors.DefaultSystemHex);

    /// <summary>
    /// 当前是否为深色主题；视图模型据此选择选中/悬停叠加的不透明度。
    /// Whether the current theme is dark; view models use it to pick selection and hover overlay opacity.
    /// </summary>
    public static bool IsDark { get; private set; }

    /// <summary>
    /// 把主题偏好转换为 Avalonia 主题变体。
    /// Converts a theme preference to an Avalonia theme variant.
    /// </summary>
    /// <param name="mode">
    /// 主题偏好。
    /// The theme preference.
    /// </param>
    /// <returns>
    /// 主题变体。
    /// The theme variant.
    /// </returns>
    public static ThemeVariant ToVariant(AppThemeMode mode) => mode switch
    {
        AppThemeMode.Light => ThemeVariant.Light,
        AppThemeMode.Dark => ThemeVariant.Dark,
        _ => ThemeVariant.Default,
    };

    /// <summary>
    /// 应用主题偏好。
    /// Applies the theme preference.
    /// </summary>
    /// <param name="mode">
    /// 主题偏好。
    /// The theme preference.
    /// </param>
    public static void Apply(AppThemeMode mode)
    {
        EnsureHooked();
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = ToVariant(mode);
        }

        // 主题变体切换后 ActualThemeVariantChanged 也会重算主题色；这里再算一次保证启动时立即生效。
        // ActualThemeVariantChanged also recalculates the accent, but applying here makes startup immediate.
        ApplyAccent(_accentKey);
    }

    /// <summary>
    /// 应用主题色设置。
    /// Applies the accent color setting.
    /// </summary>
    /// <param name="key">
    /// 主题色键：<c>system</c>、调色板 <c>#RRGGBB</c> 或自定义 <c>#RRGGBB</c>。
    /// The accent key: <c>system</c>, a palette <c>#RRGGBB</c>, or a custom <c>#RRGGBB</c>.
    /// </param>
    public static void ApplyAccent(string? key)
    {
        EnsureHooked();
        _accentKey = AccentColors.Normalize(key);
        if (Application.Current is not { } app)
        {
            return;
        }

        var dark = app.ActualThemeVariant == ThemeVariant.Dark;
        var source = AccentColors.IsFollowSystem(_accentKey)
            ? ResolveSystemAccent(app)
            : Color.Parse(_accentKey);
        var accent = ResolveThemeAccent(source, dark);
        var card = dark ? Color.Parse("#2B2B2B") : Color.Parse("#FBFBFB");
        var soft = Mix(accent, card, dark ? 0.22 : 0.14);
        var text = dark ? Mix(accent, Colors.White, 0.70) : Mix(accent, Colors.Black, 0.78);

        // FluentAvalonia 的控件（焦点描边、链接、选择条、开关、下拉高亮）统一读 CustomAccentColor，
        // 由它按主题生成浅/深色变体；宿主自己的强调色令牌保持同色系。
        // FluentAvalonia controls (focus border, links, selection, switches, combo highlight) read
        // CustomAccentColor and derive their light/dark shades; the host's own accent tokens match that family.
        if (app.Styles.OfType<FluentAvaloniaTheme>().FirstOrDefault() is { } faTheme)
        {
            faTheme.PreferUserAccentColor = false;
            faTheme.CustomAccentColor = source;
        }

        SetBrush(app, "XToolsAccentBrush", accent);
        SetBrush(app, "XToolsAccentSoftBrush", soft);
        SetBrush(app, "XToolsAccentTextBrush", text);

        IsDark = dark;
        CurrentAccent = accent;
        AccentChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// 重新应用当前主题色；供主题切换或系统强调色变化后刷新。
    /// Re-applies the current accent after a theme switch or a system accent change.
    /// </summary>
    public static void RefreshAccent() => ApplyAccent(_accentKey);

    private static void EnsureHooked()
    {
        if (_hooked || Application.Current is not { } app)
        {
            return;
        }

        _hooked = true;
        app.ActualThemeVariantChanged += (_, _) => ApplyAccent(_accentKey);
        if (app.PlatformSettings is { } platformSettings)
        {
            platformSettings.ColorValuesChanged += (_, _) =>
            {
                if (!AccentColors.IsFollowSystem(_accentKey))
                {
                    return;
                }

                // 系统强调色事件可能来自后台线程，切回 UI 线程刷新资源。
                // The system accent event may come from a background thread, so refresh resources on the UI thread.
                Dispatcher.UIThread.Post(() =>
                {
                    if (AccentColors.IsFollowSystem(_accentKey))
                    {
                        ApplyAccent(_accentKey);
                    }
                });
            };
        }
    }

    private static Color ResolveSystemAccent(Application app)
    {
        try
        {
            if (app.PlatformSettings?.GetColorValues() is { } values && values.AccentColor1.A > 0)
            {
                return values.AccentColor1;
            }
        }
        catch (Exception)
        {
            // 平台不提供强调色时退回 Windows 11 默认蓝。
            // Fall back to the Windows 11 default blue when the platform exposes no accent color.
        }

        return Color.Parse(AccentColors.DefaultSystemHex);
    }

    private static Color ResolveThemeAccent(Color source, bool dark)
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
            return Color.FromRgb(gray, gray, gray);
        }

        var q = lightness < 0.5 ? lightness * (1 + saturation) : lightness + saturation - (lightness * saturation);
        var p = (2 * lightness) - q;
        return Color.FromRgb(
            ToByte(HueToRgb(p, q, hue + (1.0 / 3.0))),
            ToByte(HueToRgb(p, q, hue)),
            ToByte(HueToRgb(p, q, hue - (1.0 / 3.0))));
    }

    private static void SetBrush(Application app, string key, Color color)
    {
        // ThemeDictionaries 的每一项都是可变的 ResourceDictionary；替换画刷会触发 ResourcesChanged，
        // 使用 DynamicResource 的控件随即重新求值。
        // Every entry in ThemeDictionaries is a mutable ResourceDictionary; replacing the brush raises
        // ResourcesChanged, so controls that use DynamicResource re-evaluate immediately.
        foreach (var provider in app.Resources.ThemeDictionaries.Values)
        {
            if (provider is IDictionary<object, object> dictionary)
            {
                dictionary[key] = new SolidColorBrush(color);
            }
        }
    }

    private static Color Mix(Color color, Color other, double colorRatio)
    {
        var ratio = Math.Clamp(colorRatio, 0, 1);
        static byte Lerp(byte a, byte b, double ratio) => (byte)Math.Round(a * ratio + b * (1 - ratio));
        return Color.FromArgb(
            Lerp(color.A, other.A, ratio),
            Lerp(color.R, other.R, ratio),
            Lerp(color.G, other.G, ratio),
            Lerp(color.B, other.B, ratio));
    }
}

using System.Drawing;
using AwA.Arc;
using AwAUI.Platform;
using AwAUI.Themes.Fluent;
using AwAUI.UI;
using XTools.Core.Settings;
using XTools.Platform;

namespace XTools.Desktop;

internal readonly record struct AccentPalette(string Foreground, string Hover, string Pressed);

internal sealed record DesktopThemeSnapshot(
    bool Dark, Color AccentColor, AccentPalette Label, AccentPalette Toggle,
    string Bg, string Card, string Surface, string Well, string Control, string Ink,
    string Secondary, string Tertiary, string Line, string Selection, string Hover, string Divider)
{
    public string Accent => ColorMath.Hex(AccentColor);
}

/// <summary>把设置中的主题与强调色应用到窗口根节点的 CSS 变量与 Fluent/Arc 主题。</summary>
internal static class DesktopTheme
{
    internal static DesktopThemeSnapshot Current { get; private set; } = CreateSnapshot(false, ColorMath.Parse("#0067c0"));

    internal static void Apply(Window window, AppSettings options)
    {
        var mode = AppThemeModes.Parse(options.Theme);
        var dark = ThemeService.ResolveIsDark(mode);
        var accent = ThemeService.ResolveAccent(options.ThemeColor, dark);
        var snapshot = CreateSnapshot(dark, accent);
        Current = snapshot;

        window.Theme = dark ? WindowTheme.Dark : WindowTheme.Light;
        if (window.Host is not { } host) return;

        host.UseFluentTheme();
        FluentTheme.SetVariant(host.Root, dark ? FluentThemeVariant.Dark : FluentThemeVariant.Light);
        FluentTheme.SetCompact(host.Root, false);
        ArcTheme.Attach(host.Root);
        ArcTheme.Apply(theme => theme.Dark(dark).Accent(snapshot.Accent).Compact());

        ApplyVariables(host.Root.RootElement, snapshot);
    }

    internal static void ApplyVariables(Element rootElement, DesktopThemeSnapshot snapshot)
    {
        var dark = snapshot.Dark;
        var accent = snapshot.AccentColor;
        rootElement.SetAttributeOverride("data-aw-fluent", "");
        var vars = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["--xt-bg"] = snapshot.Bg,
            ["--xt-card"] = snapshot.Card,
            ["--xt-surface"] = snapshot.Surface,
            ["--xt-well"] = snapshot.Well,
            ["--xt-control"] = snapshot.Control,
            ["--xt-ink"] = snapshot.Ink,
            ["--xt-secondary"] = snapshot.Secondary,
            ["--xt-tertiary"] = snapshot.Tertiary,
            ["--xt-line"] = snapshot.Line,
            ["--xt-divider"] = snapshot.Divider,
            ["--xt-selection"] = snapshot.Selection,
            ["--xt-hover"] = snapshot.Hover,
            ["--xt-subtle-fill"] = dark ? "#FFFFFF14" : "#0000000D",
            ["--xt-success"] = dark ? "#6ccb5f" : "#0f7b0f",
            ["--xt-warning-soft"] = dark ? "#433822" : "#fff4ce",
            ["--xt-error-soft"] = dark ? "#472b30" : "#fde7e9",
            ["--xt-warning"] = dark ? "#fce100" : "#9d5d00",
            ["--xt-error"] = dark ? "#ff99a4" : "#c42b1c",
            ["--xt-accent"] = snapshot.Accent,
            ["--xt-accent-hover"] = snapshot.Label.Hover,
            ["--xt-accent-pressed"] = snapshot.Label.Pressed,
            ["--xt-accent-text"] = snapshot.Label.Foreground,
            ["--xt-switch-thumb"] = snapshot.Toggle.Foreground,
            ["--xt-switch-hover"] = snapshot.Toggle.Hover,
            ["--xt-switch-pressed"] = snapshot.Toggle.Pressed,
            ["--xt-accent-soft"] = ColorMath.Hex(ColorMath.Blend(ColorMath.Parse(snapshot.Card), accent, dark ? 0.22 : 0.14)),
            ["--xt-accent-ink"] = ColorMath.Hex(AccentInk(accent, dark)),
            ["--xt-accent-border"] = ColorMath.RgbaHex(accent, dark ? (byte)120 : (byte)112),
            ["--xt-seg-hover"] = dark ? "#28516D" : "#BFE2FA",
            ["--xt-seg-pressed"] = dark ? "#17384D" : "#A5D1F4",
            ["--aw-bg"] = snapshot.Bg,
            ["--aw-surface"] = snapshot.Card,
            ["--aw-text"] = snapshot.Ink,
            ["--aw-text-muted"] = snapshot.Secondary,
            ["--aw-border"] = snapshot.Line,
            ["--aw-control"] = snapshot.Control,
            ["--aw-control-hover"] = snapshot.Hover,
            ["--aw-control-pressed"] = snapshot.Selection,
            ["--aw-control-edge"] = snapshot.Line,
            ["--aw-input-edge"] = dark ? "#8f8f8f" : "#8a8a8a",
            ["--aw-accent"] = snapshot.Accent,
            ["--aw-accent-text"] = snapshot.Label.Foreground,
            ["--aw-accent-hover"] = snapshot.Label.Hover,
            ["--aw-accent-pressed"] = snapshot.Label.Pressed,
            ["--aw-focus"] = snapshot.Accent,
            ["--aw-font-family"] = "'Microsoft YaHei UI', 'Segoe UI', sans-serif",
            ["--aw-font-size"] = "14px",
            ["--aw-line-height"] = "20px",
            ["--aw-radius"] = "4px",
            ["--aw-control-height"] = "32px",
        };
        rootElement.SetStyleOverrides(vars.ToArray());
    }

    internal static Color AccentInk(Color accent, bool dark)
    {
        var ink = dark ? Color.White : Color.Black;
        for (var step = 8; step > 0; step--)
        {
            var color = ColorMath.Blend(ink, accent, step / 10.0);
            var luminance = ColorMath.Luminance(color);
            if (dark ? luminance >= 0.45 : luminance <= 0.11) return color;
        }
        return ink;
    }

    internal static DesktopThemeSnapshot CreateSnapshot(bool dark, Color accent)
    {
        // Keep the foreground stable as hover and press increase its contrast with the fill.
        var whiteContrast = 1.05 / (ColorMath.Luminance(accent) + 0.05);
        AccentPalette Palette(double minimumContrast)
        {
            var useBlack = whiteContrast < minimumContrast;
            var hover = useBlack ? ColorMath.Blend(accent, Color.White, 0.12) : ColorMath.Scale(accent, 0.90);
            var pressed = useBlack ? ColorMath.Blend(accent, Color.White, 0.22) : ColorMath.Scale(accent, 0.80);
            return new AccentPalette(useBlack ? "#000000" : "#ffffff", ColorMath.Hex(hover), ColorMath.Hex(pressed));
        }

        return new DesktopThemeSnapshot(
            dark, accent, Palette(4.5), Palette(3.0),
            dark ? "#202020" : "#f3f3f3",
            dark ? "#303030" : "#ffffff",
            dark ? "#262626" : "#f8f8f8",
            dark ? "#333333" : "#f3f3f3",
            dark ? "#383838" : "#ffffff",
            dark ? "#ffffff" : "#1a1a1a",
            dark ? "#bdbdbd" : "#5f5f5f",
            dark ? "#9a9a9a" : "#8a8a8a",
            dark ? "#414141" : "#e3e3e3",
            dark ? "#ffffff12" : "#0000000a",
            dark ? "#ffffff09" : "#00000006",
            dark ? "#3a3a3a" : "#ebebeb");
    }
}

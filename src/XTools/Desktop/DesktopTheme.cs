using System.Drawing;
using AwA.Arc;
using AwAUI.Platform;
using AwAUI.Themes.Fluent;
using AwAUI.UI;
using XTools.Core.Settings;
using XTools.Platform;

namespace XTools.Desktop;

internal sealed record DesktopThemeSnapshot(
    bool Dark, string Accent, string AccentHover, string AccentPressed, string AccentText,
    string Bg, string Card, string Surface, string Well, string Control, string Ink,
    string Secondary, string Tertiary, string Line, string Selection, string Hover, string Divider);

/// <summary>把设置中的主题、强调色与不透明度应用到窗口根节点的 CSS 变量与 Fluent/Arc 主题。</summary>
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

        var rootElement = host.Root.RootElement;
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
            ["--xt-accent"] = snapshot.Accent,
            ["--xt-accent-hover"] = snapshot.AccentHover,
            ["--xt-accent-pressed"] = snapshot.AccentPressed,
            ["--xt-accent-text"] = snapshot.AccentText,
            ["--xt-accent-soft"] = ColorMath.Hex(ColorMath.Blend(ColorMath.Parse(snapshot.Card), accent, dark ? 0.22 : 0.14)),
            ["--xt-accent-ink"] = ColorMath.Hex(dark
                ? ColorMath.Blend(Color.White, accent, 0.70)
                : ColorMath.Blend(Color.Black, accent, 0.78)),
            ["--xt-accent-border"] = ColorMath.RgbaHex(accent, dark ? (byte)120 : (byte)112),
            ["--xt-seg-hover"] = dark ? "#28516D" : "#BFE2FA",
            ["--xt-seg-pressed"] = dark ? "#17384D" : "#A5D1F4",
            ["--xt-launcher-bg"] = LauncherBackground(snapshot, options.LauncherOpacity),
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
            ["--aw-accent-text"] = snapshot.AccentText,
            ["--aw-accent-hover"] = snapshot.AccentHover,
            ["--aw-accent-pressed"] = snapshot.AccentPressed,
            ["--aw-focus"] = snapshot.Accent,
            ["--aw-font-family"] = "'Microsoft YaHei UI', 'Segoe UI', sans-serif",
            ["--aw-font-size"] = "14px",
            ["--aw-line-height"] = "20px",
            ["--aw-radius"] = "4px",
            ["--aw-control-height"] = "32px",
        };
        rootElement.SetStyleOverrides(vars.ToArray());
    }

    private static string LauncherBackground(DesktopThemeSnapshot snapshot, double opacity)
    {
        var color = ColorMath.Parse(snapshot.Dark ? "#202020" : "#f3f3f3");
        var alpha = (byte)Math.Clamp((int)Math.Round(opacity * 255), 0, 255);
        return ColorMath.RgbaHex(color, alpha);
    }

    private static DesktopThemeSnapshot CreateSnapshot(bool dark, Color accent)
    {
        var hover = dark ? ColorMath.Blend(accent, Color.White, 0.12) : ColorMath.Scale(accent, 0.90);
        var pressed = dark ? ColorMath.Blend(accent, Color.Black, 0.12) : ColorMath.Scale(accent, 0.80);
        var hex = ColorMath.Hex(accent);
        var luminance = accent.R * 0.299 + accent.G * 0.587 + accent.B * 0.114;
        var accentText = luminance > 160 ? "#082739" : "#ffffff";
        return new DesktopThemeSnapshot(
            dark, hex, ColorMath.Hex(hover), ColorMath.Hex(pressed), accentText,
            dark ? "#202020" : "#f3f3f3",
            dark ? "#2b2b2b" : "#fbfbfb",
            dark ? "#202020" : "#f3f3f3",
            dark ? "#333333" : "#f3f3f3",
            dark ? "#383838" : "#ffffff",
            dark ? "#ffffff" : "#1a1a1a",
            dark ? "#bdbdbd" : "#5f5f5f",
            dark ? "#9a9a9a" : "#8a8a8a",
            dark ? "#373737" : "#e5e5e5",
            dark ? "#ffffff12" : "#0000000a",
            dark ? "#ffffff09" : "#00000006",
            dark ? "#3a3a3a" : "#ebebeb");
    }
}

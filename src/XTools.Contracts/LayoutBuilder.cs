using System.Globalization;
using AwAUI.UI;

namespace XTools.Contracts;

/// <summary>使用 AwAUI 节点与宿主共享 CSS 类构建插件布局的常用工厂方法。</summary>
public static class LayoutBuilder
{
    public static Div CreatePanel(double spacing = 12, string? padding = null)
    {
        var style = string.Empty;
        if (Math.Abs(spacing - 12) > 0.01)
            style = $"gap:{spacing.ToString("0.##", CultureInfo.InvariantCulture)}px;";
        if (!string.IsNullOrWhiteSpace(padding)) style += $"padding:{padding};";
        return new Div { Class = "xt-contract-panel", Style = style, };
    }

    public static Div CreateCard(Node content, string? padding = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        return new Div
        {
            Class = "xt-contract-card",
            Style = string.IsNullOrWhiteSpace(padding) ? "" : $"padding:{padding};",
            Children = [content],
        };
    }

    public static Text CreateTitle(string text, double fontSize = 24) => new(text)
    {
        Class = "xt-contract-title",
        Style = Math.Abs(fontSize - 24) > 0.01 ? $"font-size:{fontSize.ToString("0.##", CultureInfo.InvariantCulture)}px;" : "",
    };

    public static Text CreateBody(string text) => new(text) { Class = "xt-contract-body" };

    public static Button CreateButton(string text, Action onClick, bool accent = true)
    {
        ArgumentNullException.ThrowIfNull(onClick);
        return new Button
        {
            Class = accent ? "xt-contract-button xt-contract-button-accent" : "xt-contract-button",
            Children = [new Text(text)],
            OnClick = _ => onClick(),
        };
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace XTools.Contracts;

/// <summary>
/// 布局构建辅助类。插件布局使用 Avalonia 控件构建，这里提供一组常用方法，减少样板代码。
/// Helpers for building layouts. Plugin layouts are built from Avalonia controls; this class offers common factory methods to cut down on boilerplate.
/// </summary>
public static class LayoutBuilder
{
    /// <summary>
    /// 创建一个纵向面板。
    /// Creates a vertical panel.
    /// </summary>
    /// <param name="spacing">
    /// 子元素间距（DIP）。
    /// The spacing between child elements (DIP).
    /// </param>
    /// <param name="padding">
    /// 内边距；为 <see langword="null"/> 时不设置。
    /// The padding; not applied when <see langword="null"/>.
    /// </param>
    /// <returns>
    /// 面板。
    /// The panel.
    /// </returns>
    public static StackPanel CreatePanel(double spacing = 12, Thickness? padding = null)
    {
        var panel = new StackPanel { Spacing = spacing };
        if (padding is { } value)
        {
            panel.Margin = value;
        }

        return panel;
    }

    /// <summary>
    /// 创建一张卡片容器。
    /// Creates a card container.
    /// </summary>
    /// <param name="content">
    /// 卡片内容。
    /// The card content.
    /// </param>
    /// <param name="padding">
    /// 内边距，默认 16。
    /// The padding; defaults to 16.
    /// </param>
    /// <returns>
    /// 卡片边框。
    /// The card border.
    /// </returns>
    public static Border CreateCard(Control content, Thickness? padding = null)
    {
        return new Border
        {
            Background = FindBrush("CardBackgroundFillColorDefaultBrush") ?? new SolidColorBrush(Color.FromArgb(24, 128, 128, 128)),
            BorderBrush = FindBrush("CardStrokeColorDefaultBrush") ?? new SolidColorBrush(Color.FromArgb(48, 128, 128, 128)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = padding ?? new Thickness(16),
            Child = content,
        };
    }

    /// <summary>
    /// 创建标题文本。
    /// Creates a title text block.
    /// </summary>
    /// <param name="text">
    /// 文本。
    /// The text.
    /// </param>
    /// <param name="fontSize">
    /// 字号，默认 24。
    /// The font size; defaults to 24.
    /// </param>
    /// <returns>
    /// 文本块。
    /// The text block.
    /// </returns>
    public static TextBlock CreateTitle(string text, double fontSize = 24)
    {
        return new TextBlock
        {
            Text = text,
            FontSize = fontSize,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        };
    }

    /// <summary>
    /// 创建次要说明文本。
    /// Creates secondary explanatory text.
    /// </summary>
    /// <param name="text">
    /// 文本。
    /// The text.
    /// </param>
    /// <returns>
    /// 文本块。
    /// The text block.
    /// </returns>
    public static TextBlock CreateBody(string text)
    {
        return new TextBlock
        {
            Text = text,
            FontSize = 13,
            Foreground = FindBrush("TextFillColorSecondaryBrush") ?? new SolidColorBrush(Color.FromArgb(180, 128, 128, 128)),
            TextWrapping = TextWrapping.Wrap,
        };
    }

    /// <summary>
    /// 创建按钮。
    /// Creates a button.
    /// </summary>
    /// <param name="text">
    /// 按钮文字。
    /// The button caption.
    /// </param>
    /// <param name="onClick">
    /// 点击回调。
    /// The click callback.
    /// </param>
    /// <param name="accent">
    /// 是否使用强调样式。
    /// Whether to apply the accent style.
    /// </param>
    /// <returns>
    /// 按钮。
    /// The button.
    /// </returns>
    public static Button CreateButton(string text, Action onClick, bool accent = true)
    {
        ArgumentNullException.ThrowIfNull(onClick);

        var button = new Button
        {
            Content = text,
            HorizontalAlignment = HorizontalAlignment.Left,
        };

        if (accent)
        {
            button.Classes.Add("accent");
        }

        button.Click += (_, _) => onClick();
        return button;
    }

    private static IBrush? FindBrush(string key) =>
        Application.Current?.Resources.TryGetResource(key, null, out var value) == true && value is IBrush brush
            ? brush
            : null;
}

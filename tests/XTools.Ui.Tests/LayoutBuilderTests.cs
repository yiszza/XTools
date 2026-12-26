using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media;
using XTools.Contracts;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class LayoutBuilderTests
{
    [AvaloniaFact]
    public void PluginCardKeepsContentAndWrapsLongLocalizedText()
    {
        var title = LayoutBuilder.CreateTitle("扩展设置");
        var body = LayoutBuilder.CreateBody("A long description that should wrap inside a narrow panel.");
        var panel = LayoutBuilder.CreatePanel();
        panel.Children.Add(title);
        panel.Children.Add(body);
        var card = LayoutBuilder.CreateCard(panel);

        Assert.Same(panel, card.Child);
        Assert.Equal(new Thickness(16), card.Padding);
        Assert.NotNull(card.Background);
        Assert.NotNull(card.BorderBrush);
        Assert.Equal(12, panel.Spacing);
        Assert.Equal("扩展设置", title.Text);
        Assert.Equal(24, title.FontSize);
        Assert.Equal(TextWrapping.Wrap, title.TextWrapping);
        Assert.Equal(TextWrapping.Wrap, body.TextWrapping);
        Assert.NotNull(body.Foreground);
    }

    [AvaloniaFact]
    public void ExplicitSpacingInsetsAndTitleSizeOverrideDefaults()
    {
        var panel = LayoutBuilder.CreatePanel(4, new Thickness(1, 2, 3, 4));
        var title = LayoutBuilder.CreateTitle("Compact", 18);
        panel.Children.Add(title);
        var card = LayoutBuilder.CreateCard(panel, new Thickness(8));
        Assert.Equal(4, panel.Spacing);
        Assert.Equal(new Thickness(1, 2, 3, 4), panel.Margin);
        Assert.Equal(18, title.FontSize);
        Assert.Equal(new Thickness(8), card.Padding);
    }

    [AvaloniaFact]
    public void ButtonsDispatchOnlyTheirOwnCallbacksAndRespectAccentOptOut()
    {
        var clicks = new List<string>();
        var save = LayoutBuilder.CreateButton("Save", () => clicks.Add("save"));
        var cancel = LayoutBuilder.CreateButton("Cancel", () => clicks.Add("cancel"), accent: false);
        Assert.Equal("Save", save.Content);
        Assert.Contains("accent", save.Classes);
        Assert.DoesNotContain("accent", cancel.Classes);
        Assert.Empty(clicks);
        save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(["save", "cancel"], clicks);
        Assert.Throws<ArgumentNullException>(() => LayoutBuilder.CreateButton("Invalid", null!));
    }
}

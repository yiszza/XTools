using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAvalonia.Styling;
using FluentAvalonia.UI.Controls;
using Microsoft.Extensions.Logging.Abstractions;
using XTools.Contracts;
using XTools.Core.Plugins;
using XTools.Localization;
using XTools.Platform;
using XTools.ViewModels;
using XTools.Views.Settings;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class PluginDetailsWindowTests
{
    [AvaloniaFact]
    public async Task PluginDetailsRendersWinUiCardsCommandsAndDiagnostics()
    {
        var faTheme = Application.Current!.Styles.OfType<FluentAvaloniaTheme>().First();
        var previousAccent = faTheme.CustomAccentColor;
        faTheme.CustomAccentColor = Color.Parse("#0067C0");
        var themeResources = new App();
        themeResources.Initialize();
        var localResources = new ResourceDictionary();
        foreach (var (key, value) in themeResources.Resources)
        {
            localResources[key] = value;
        }
        foreach (var variant in themeResources.Resources.ThemeDictionaries.Keys)
        {
            if (themeResources.Resources.ThemeDictionaries[variant] is not IEnumerable<KeyValuePair<object, object>> entries)
            {
                continue;
            }
            var copy = new Avalonia.Controls.ResourceDictionary();
            foreach (var (key, value) in entries)
            {
                copy[key] = value;
            }
            localResources.ThemeDictionaries[variant] = copy;
        }

        var row = CreateRow();
        var window = new PluginDetailsWindow(row);
        window.Resources.MergedDictionaries.Add(localResources);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Assert.Contains(window.GetVisualDescendants().OfType<FAFontIcon>(), icon => icon.IsVisible);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "剪贴板增强工具");
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "剪贴板历史");
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "v2.4.1");

            var versionBadge = window.FindControl<Border>("VersionBadge")!;
            var nameText = window.FindControl<TextBlock>("PluginNameText")!;
            var statusBadge = window.GetVisualDescendants().OfType<Border>()
                .First(b => b.Classes.Contains("statusBadge"));
            var nameToVersionGap = versionBadge.Bounds.Left - nameText.Bounds.Right;
            Assert.InRange(nameToVersionGap, 9.5, 10.5);
            Assert.True(versionBadge.Bounds.Right < statusBadge.Bounds.Left - 24);

            var expander = Assert.IsType<FASettingsExpander>(
                window.GetVisualDescendants().OfType<FASettingsExpander>().FirstOrDefault());
            expander.IsExpanded = true;
            await Task.Delay(500);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var scroller = window.GetVisualDescendants().OfType<ScrollViewer>().First();
            Assert.True(scroller.Extent.Width <= scroller.Viewport.Width + 1);

            Capture(window, "plugin-details-light.png");
            window.RequestedThemeVariant = ThemeVariant.Dark;
            Dispatcher.UIThread.RunJobs();
            Capture(window, "plugin-details-dark.png");

            window.RequestedThemeVariant = ThemeVariant.Light;
            scroller.Offset = new Vector(0, Math.Max(0, scroller.Extent.Height - scroller.Viewport.Height));
            await Task.Delay(300);
            Dispatcher.UIThread.RunJobs();
            Capture(window, "plugin-details-diagnostics.png");

            window.Width = 600;
            window.Height = 560;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Assert.True(scroller.Extent.Width <= scroller.Viewport.Width + 1);

            window.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Escape,
                Source = window,
            });
            Assert.False(window.IsVisible);
        }
        finally
        {
            window.Close();
            faTheme.CustomAccentColor = previousAccent;
        }
    }

    [AvaloniaFact]
    public void PluginDetailsShowsErrorAndIntegrityInfoBarsWithoutCommands()
    {
        var row = new PluginRowViewModel(new PluginInfo
        {
            Id = "broken.sample",
            Name = "Broken sample",
            Version = "0.1.0",
            InstallDirectory = Path.GetTempPath(),
            Enabled = false,
            State = PluginState.LoadFailed,
            Error = "Entry assembly could not be loaded.",
            FailureCount = 2,
            IntegrityWarning = "Manifest signature changed.",
            Commands = [],
        }, new IconService(NullLogger<IconService>.Instance));

        var window = new PluginDetailsWindow(row);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var visibleBars = window.GetVisualDescendants().OfType<FAInfoBar>()
                .Where(bar => bar.IsVisible).ToArray();
            Assert.Equal(2, visibleBars.Length);
            Assert.Contains(visibleBars, bar => bar.Severity == FAInfoBarSeverity.Error);
            Assert.Contains(visibleBars, bar => bar.Severity == FAInfoBarSeverity.Warning);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(),
                text => text.IsVisible && text.Text == Strings.details_no_commands.CurrentValue);
        }
        finally
        {
            window.Close();
        }
    }

    private static PluginRowViewModel CreateRow() => new(new PluginInfo
    {
        Id = "xtools.clipboard-plus",
        Name = "剪贴板增强工具",
        Version = "2.4.1",
        Author = "XTools Community",
        OriginalDescription = "为启动器提供可搜索的剪贴板历史、图片预览和快速固定功能。",
        Tags = ["生产力", "剪贴板", "效率"],
        InstallDirectory = Path.GetTempPath(),
        Enabled = true,
        State = PluginState.Loaded,
        LoadDurationMs = 18.4,
        LastUnloadResult = "正常卸载",
        Commands =
        [
            new PluginCommandInfo
            {
                Id = "history",
                Name = "剪贴板历史",
                ReturnType = CommandReturnType.Ui,
                InputTypes = [InputType.Text],
                UsageCount = 128,
            },
            new PluginCommandInfo
            {
                Id = "pin-image",
                Name = "固定最近图片",
                ReturnType = CommandReturnType.Action,
                InputTypes = [InputType.Image, InputType.File],
                UsageCount = 16,
            },
        ],
    }, new IconService(NullLogger<IconService>.Instance));

    private static void Capture(Window window, string name)
    {
        window.UpdateLayout();
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame.Save(Path.Combine(UiTestEnvironment.ScreenshotDirectory, name), PngBitmapEncoderOptions.Default);
    }
}


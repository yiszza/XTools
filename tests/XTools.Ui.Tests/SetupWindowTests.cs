using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.Logging.Abstractions;
using XTools.Core.Plugins;
using XTools.Core.Settings;
using XTools.Core.Store;
using XTools.Localization;
using XTools.Platform;
using XTools.ViewModels;
using XTools.Views.Settings;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class SetupWindowTests
{
    [AvaloniaTheory]
    [InlineData(PhysicalKey.Enter, true)]
    [InlineData(PhysicalKey.Escape, false)]
    public async Task WelcomeKeepsNumpadKeyAndOpensLauncherOnlyOnRequest(PhysicalKey key, bool expected)
    {
        await using var env = new UiTestEnvironment();
        await using var settings = new SettingsService(env.Paths.SettingsFile);
        var opened = false;
        var window = new WelcomeWindow(settings, "Ctrl+Alt+Shift+Win+Num+", null, () => opened = true);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Num+");
            window.KeyPressQwerty(key, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.False(window.IsVisible);
            Assert.True(settings.Snapshot().WelcomeShown);
            Assert.Equal(expected, opened);
        }
        finally
        {
            if (window.IsVisible) window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ConfirmUsesSelectedReleaseAndEscapeCancels()
    {
        await using var env = new UiTestEnvironment();
        var item = new StoreItemViewModel(new StorePluginInfo
        {
            Id = "notes", Name = "Notes", FolderPath = env.Root, Version = "3.0.0", Tags = ["new"],
        }, new IconService(NullLogger<IconService>.Instance));
        item.SetInstalledVersion("2.0.0");
        var older = new StoreVersion
        {
            Id = "notes", Name = "Old Notes", Version = "1.0.0", Tags = ["old"], FilesSha256 = new string('a', 64),
        };
        var owner = new Window();
        owner.Show();
        try
        {
            var dialog = new PluginInstallWindow(item, older, env.Root);
            var result = dialog.ShowDialog<bool>(owner);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("2.0.0", dialog.DowngradeFrom);
            Assert.Equal("Old Notes", dialog.FindControl<TextBlock>("PluginName")!.Text);
            Assert.Equal("old", dialog.FindControl<TextBlock>("Tags")!.Text);
            Assert.Equal("v2.0.0  →  v1.0.0", dialog.FindControl<TextBlock>("VersionText")!.Text);
            Assert.Equal(Strings.store_downgrade.CurrentValue, dialog.FindControl<Button>("Confirm")!.Content);
            dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.False(dialog.IsVisible);
            Assert.False(await result);

            var update = new PluginInstallWindow(item, null, env.Root);
            var confirmed = update.ShowDialog<bool>(owner);
            Assert.Null(update.DowngradeFrom);
            Assert.Equal("v2.0.0  →  v3.0.0", update.FindControl<TextBlock>("VersionText")!.Text);
            var button = update.FindControl<Button>("Confirm")!;
            Assert.Equal(Strings.common_update.CurrentValue, button.Content);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(await confirmed);
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void LocalInstallKeepsActionsVisibleWithLongContent(bool valid)
    {
        var preview = new PluginInstallPreview
        {
            IsValid = valid, Name = new string('x', 1500), Version = "1.2.3",
            Errors = Enumerable.Repeat("Invalid manifest", 80).ToArray(),
        };
        var dialog = new PluginInstallWindow(preview, Path.GetTempPath());
        try
        {
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            dialog.UpdateLayout();
            var scroll = dialog.GetVisualDescendants().OfType<ScrollViewer>().First();
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            Assert.Equal(valid, dialog.FindControl<Button>("Confirm")!.IsEffectivelyVisible);
            Assert.Equal(valid, dialog.FindControl<Grid>("Warning")!.IsEffectivelyVisible);
            Assert.Equal(!valid, dialog.FindControl<Grid>("Errors")!.IsEffectivelyVisible);
            var cancel = dialog.FindControl<Button>("Cancel")!;
            Assert.True(cancel.IsEffectivelyVisible);
            Assert.True(cancel.Bounds.Height >= 32);
        }
        finally
        {
            dialog.Close();
        }
    }
}

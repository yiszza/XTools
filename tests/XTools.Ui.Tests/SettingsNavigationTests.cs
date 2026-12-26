using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAvalonia.UI.Controls;
using Microsoft.Extensions.Logging.Abstractions;
using XTools.Core.Plugins;
using XTools.Core.Store;
using XTools.Localization;
using XTools.Platform;
using XTools.ViewModels;
using XTools.Views.Settings;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class SettingsNavigationTests
{
    [AvaloniaFact]
    public async Task PluginTabsKeepScrollPositionsAndHideWhenSettingsAreAbsent()
    {
        await using var env = new UiTestEnvironment();
        var store = new InstalledPluginsStore(env.Paths.InstalledPluginsFile, env.Paths.PluginsDirectory, NullLogger.Instance);
        var record = new InstalledPluginRecord { Id = "demo", Version = "1.0.0", Directory = "demo/1.0.0" };
        store.AddOrUpdate(record);
        var plain = new InstalledPluginRecord { Id = "plain", Version = "1.0.0", Directory = "plain/1.0.0" };
        store.AddOrUpdate(plain);
        Directory.CreateDirectory(store.GetFullDirectory(plain));
        Directory.CreateDirectory(store.GetFullDirectory(record));
        File.WriteAllText(Path.Combine(store.GetFullDirectory(record), "README.md"), "# Demo");
        await store.SaveAsync();
        await env.Plugins.InitializeAsync();
        var window = env.CreateSettingsWindow();
        try
        {
            window.Show();
            var nav = window.FindControl<FANavigationView>("Nav")!;
            var parent = nav.MenuItems.OfType<FANavigationViewItem>().Single(item => item.Tag as string == "extensions");
            parent.IsExpanded = true;
            var child = Assert.Single(parent.MenuItems.OfType<FANavigationViewItem>());
            Assert.Equal("plugin/demo", child.Tag);
            nav.SelectedItem = child;
            Dispatcher.UIThread.RunJobs();
            var page = Assert.IsType<ExtensionsPage>(window.FindControl<ContentControl>("PageHost")!.Content);
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);


            Assert.True(page.FindControl<Panel>("Detail")!.IsVisible);
            var readme = page.FindControl<ReadmeView>("Readme")!;
            var detail = page.FindControl<Panel>("Detail")!;
            var title = window.FindControl<TextBlock>("PageTitle")!;
            Assert.True(window.CanResize);
            Assert.False(title.IsVisible);
            Assert.True(readme.IsVisible);
            var settings = page.FindControl<ScrollViewer>("SettingsSection")!;
            Assert.False(settings.IsVisible);
            var tabs = page.FindControl<Avalonia.Controls.Primitives.TabStrip>("DetailTabs")!;
            Assert.False(tabs.IsVisible);
            Assert.Empty(detail.GetVisualDescendants().OfType<ToggleSwitch>());
            Assert.Equal(detail.Bounds.Size, readme.Bounds.Size);
            window.Height = 540;
            var longText = string.Join("\n\n", Enumerable.Repeat("Long README", 80));
            readme.Load(longText, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(detail.Bounds.Size, readme.Bounds.Size);

            page.ShowPlugin(new PluginRowViewModel(new PluginInfo
            {
                Id = "demo", Name = "Demo", Version = "1.0.0", Enabled = true,
                InstallDirectory = store.GetFullDirectory(record), State = PluginState.Loaded, HasSettings = true,
            }, new IconService(NullLogger<IconService>.Instance)));
            Dispatcher.UIThread.RunJobs();
            var scroll = Assert.IsType<ScrollViewer>(readme.Content);
            Assert.True(double.IsPositiveInfinity(readme.MaxHeight));
            Assert.True(scroll.Extent.Height <= scroll.Viewport.Height);
            readme.Load(longText, null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(tabs.IsVisible);
            var indicator = tabs.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Rectangle>()
                .Single(r => r.Name == "PART_SelectedPipe" && r.IsVisible);
            Assert.Equal(20, indicator.Bounds.Width);
            Assert.Equal(0, tabs.SelectedIndex);
            Assert.False(settings.IsVisible);
            scroll.ScrollToEnd();
            Dispatcher.UIThread.RunJobs();
            Assert.True(scroll.Offset.Y > 0);
            tabs.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Assert.False(readme.IsEffectivelyVisible);
            Assert.True(settings.IsEffectivelyVisible);
            Assert.Same(detail, settings.Parent);
            Assert.True(settings.Bounds.Height > 0);
            Assert.Equal(Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden, settings.VerticalScrollBarVisibility);
            var inline = page.FindControl<ContentControl>("InlineSettings")!;
            inline.Content = new Border { Height = 1200 };
            inline.IsVisible = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(readme.Bounds.Height, settings.Bounds.Height);
            settings.ScrollToEnd();
            Dispatcher.UIThread.RunJobs();
            Assert.True(settings.Offset.Y > 0);
            tabs.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            Assert.True(readme.IsEffectivelyVisible);
            Assert.True(scroll.Offset.Y > 0);
            tabs.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Assert.True(settings.Offset.Y > 0);
            var arrow = parent.GetVisualDescendants().OfType<Panel>().First(p => p.Name == "ExpandCollapseChevron");
            Assert.True(arrow.Children.OfType<TextBlock>().Single().FontSize <= 12);
            window.SelectPage("extensions");
            Assert.True(page.FindControl<Grid>("Overview")!.IsVisible);
            await page.ViewModel.RefreshAsync();
            Assert.Contains(page.ViewModel.VisibleItems, row => row.Info.Id == plain.Id);
            Assert.True(title.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }
    [AvaloniaFact]
    public async Task 插件页组合筛选与清除()
    {
        await using var environment = new UiTestEnvironment();
        var window = environment.CreateSettingsWindow();
        var icons = new IconService(NullLogger<IconService>.Instance);
        try
        {
            var host = window.FindControl<ContentControl>("PageHost")!;
            window.SelectPage("extensions");
            var installed = Assert.IsType<ExtensionsPage>(host.Content).ViewModel;
            installed.Plugins.Add(new PluginRowViewModel(new PluginInfo
            {
                Id = "capture", Name = "截图", Version = "1.0.0", Tags = ["OCR"],
                InstallDirectory = environment.Root, Enabled = false, State = PluginState.Disabled,
            }, icons));
            installed.Query = " ocr ";
            installed.FilterIndex = 1;
            Assert.True(installed.NoMatches);
            installed.FilterIndex = 2;
            Assert.Equal("截图", Assert.Single(installed.VisibleItems).Name);
            installed.ClearFiltersCommand.Execute(null);
            Assert.Equal(string.Empty, installed.Query);
            Assert.Equal(0, installed.FilterIndex);

            window.SelectPage("store");
            var market = Assert.IsType<StorePage>(host.Content).ViewModel;
            var item = new StoreItemViewModel(new StorePluginInfo
            {
                Id = "capture", Name = "截图", Author = "XTools", Version = "1.1.0",
                FolderPath = environment.Root,
            }, icons);
            item.SetInstalledVersion("1.0.0");
            market.Items.Add(item);
            market.Query = "xtools";
            market.FilterIndex = 3;
            Assert.Same(item, Assert.Single(market.VisibleItems));
            market.FilterIndex = 1;
            Assert.True(market.NoMatches);
            market.ClearFiltersCommand.Execute(null);
            Assert.Same(item, Assert.Single(market.VisibleItems));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task 设置导航空列表可枚举且切页标题同步()
    {
        await using var environment = new UiTestEnvironment();
        var window = environment.CreateSettingsWindow();
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var title = window.FindControl<TextBlock>("PageTitle")!;
            Assert.Equal(Strings.settings_nav_general.CurrentValue, title.Text);
            var repeaters = window.GetVisualDescendants().OfType<FAItemsRepeater>().ToArray();
            Assert.Contains(repeaters, r => r.Children.Count == 0);
            var menu = Assert.Single(repeaters, r => r.Name == "MenuItemsHost");
            Assert.Equal(6, ControlAutomationPeer.CreatePeerForElement(menu).GetChildren().Count);
            foreach (var repeater in repeaters)
            {
                var children = ControlAutomationPeer.CreatePeerForElement(repeater).GetChildren();
                if (repeater.Children.Count == 0)
                {
                    Assert.Empty(children);
                }
            }

            window.SelectPage("commands");
            Assert.Equal(Strings.settings_nav_general.CurrentValue, title.Text);
            window.SelectPage("hotkey");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Strings.settings_nav_hotkey.CurrentValue, title.Text);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text == Strings.hotkey_commands.CurrentValue);

            window.SelectPage("about");
            Assert.Equal(Strings.settings_nav_about.CurrentValue, title.Text);
        }
        finally
        {
            window.Close();
        }
    }
}

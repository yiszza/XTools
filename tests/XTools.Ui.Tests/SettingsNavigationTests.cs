using Microsoft.Extensions.Logging.Abstractions;
using XTools.Core.Plugins;
using XTools.Core.Store;
using XTools.Localization;
using XTools.Platform;
using XTools.ViewModels;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class SettingsNavigationTests
{
    [Fact]
    public async Task 插件页组合筛选与清除()
    {
        await using var env = new UiTestEnvironment();
        var icons = new IconService(NullLogger<IconService>.Instance);
        var installed = new ExtensionsPageViewModel(env.Plugins, icons, NullLogger<ExtensionsPageViewModel>.Instance);
        installed.Plugins.Add(new PluginRowViewModel(new PluginInfo
        {
            Id = "capture", Name = "截图", Version = "1.0.0", Tags = ["OCR"],
            InstallDirectory = env.Root, Enabled = false, State = PluginState.Disabled,
        }, icons));

        installed.Query = " ocr ";
        installed.FilterIndex = 1;
        Assert.True(installed.NoMatches);
        installed.FilterIndex = 2;
        Assert.Equal("截图", Assert.Single(installed.VisibleItems).Name);
        installed.ClearFiltersCommand.Execute(null);
        Assert.Equal(string.Empty, installed.Query);
        Assert.Equal(0, installed.FilterIndex);

        var store = new StoreService(env.Paths, NullLogger<StoreService>.Instance);
        var market = new StorePageViewModel(store, env.Plugins, env.Settings, icons, NullLogger<StorePageViewModel>.Instance);
        var item = new StoreItemViewModel(new StorePluginInfo
        {
            Id = "capture", Name = "截图", Author = "XTools", Version = "1.1.0",
            FolderPath = env.Root,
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

    [Fact]
    public async Task 安装失败时保留错误并恢复操作状态()
    {
        await using var env = new UiTestEnvironment();
        var vm = new ExtensionsPageViewModel(env.Plugins, new IconService(NullLogger<IconService>.Instance),
            NullLogger<ExtensionsPageViewModel>.Instance);
        var missing = Path.Combine(env.Root, "missing");
        var busy = new List<bool>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.IsBusy)) busy.Add(vm.IsBusy);
        };

        await vm.InstallFromFolderAsync(missing);

        Assert.Equal([true, false], busy);
        Assert.Equal(Strings.install_folder_missing.CurrentValue, vm.StatusMessage);
        Assert.Empty(vm.Plugins);
    }
}

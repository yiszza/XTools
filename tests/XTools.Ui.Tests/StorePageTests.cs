using Microsoft.Extensions.Logging.Abstractions;
using XTools.Core;
using XTools.Core.Settings;
using XTools.Core.Store;
using XTools.Localization;
using XTools.Platform;
using XTools.ViewModels;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class StorePageTests
{
    [Fact]
    public async Task OnlyVisibleStoreRowsRefreshTheMountedPage()
    {
        await using var env = new UiTestEnvironment();
        var page = CreatePage(env, env.Settings);
        var item = new StoreItemViewModel(new StorePluginInfo
        {
            Id = "sample", Name = "Sample", Version = "1.0.0", FolderPath = env.Root,
        }, new IconService(NullLogger<IconService>.Instance));

        page.VisibleItems = [item];
        var refreshes = 0;
        using (page.Observe(() => refreshes++))
        {
            item.IsHovered = true;
            Assert.Equal(1, refreshes);
            page.VisibleItems = [];
            refreshes = 0;
            item.IsHovered = false;
            Assert.Equal(0, refreshes);
            page.VisibleItems = [item];
            refreshes = 0;
            item.IsHovered = true;
            Assert.Equal(1, refreshes);
        }
        item.IsHovered = false;
        page.VisibleItems = [];
        Assert.Equal(1, refreshes);
    }

    [Fact]
    public async Task HistoryOffersReinstallWhileTheStoreCardStillShowsInstalled()
    {
        await using var env = new UiTestEnvironment();
        var current = new StoreVersion { Id = "sample", Name = "Sample", Version = "2.0.0", FilesSha256 = new string('a', 64) };
        var older = current with { Version = "1.0.0", Changelog = "First version" };
        var future = current with { Version = "3.0.0", MinHostVersion = "99.0.0" };
        var item = new StoreItemViewModel(new StorePluginInfo
        {
            Id = current.Id, Name = current.Name, Version = current.Version, FolderPath = env.Root,
            Index = new IndexedPlugin(env.Root, new string('b', 64), current),
        }, new IconService(NullLogger<IconService>.Instance));
        item.SetInstalledVersion(current.Version);
        Assert.True(item.HasVersions);
        Assert.False(item.CanInstall);
        Assert.Equal(Strings.common_installed.CurrentValue, item.ButtonText);

        Assert.False(future.Compatible);
        Assert.Equal(Strings.store_incompatible.CurrentValue, item.VersionAction(future));
        Assert.Equal(Strings.store_reinstall.CurrentValue, item.VersionAction(current));
        Assert.Equal(Strings.store_downgrade.CurrentValue, item.VersionAction(older));
    }

    [Theory]
    [InlineData(null, "1.0.0", false, true)]
    [InlineData("1.0.0", "1.0.0", false, false)]
    [InlineData("1.0.0+local", "1.0.0+store", false, false)]
    [InlineData("1.0.0-rc.2", "1.0.0-rc.10", true, true)]
    [InlineData("1.0.0-rc.1", "1.0.0", true, true)]
    [InlineData("2.0.0", "1.9.0", false, false)]
    [InlineData("unknown", "1.0.0", false, false)]
    [InlineData("1.0.0", "invalid", false, false)]
    public async Task InstallButtonTracksVersionPrecedenceAndUninstall(
        string? installed, string available, bool update, bool canInstall)
    {
        await using var env = new UiTestEnvironment();
        var item = new StoreItemViewModel(new StorePluginInfo
        {
            Id = "plugin", Name = "Plugin", Version = available, FolderPath = env.Root,
        }, new IconService(NullLogger<IconService>.Instance));

        item.SetInstalledVersion(installed);
        Assert.Equal(installed is not null, item.IsInstalled);
        Assert.Equal(update, item.HasUpdate);
        Assert.Equal(canInstall, item.CanInstall);
        if (installed is not null)
            Assert.Contains(installed, item.InstallStateText);
        item.SetInstalledVersion(null);
        Assert.False(item.IsInstalled);
        Assert.False(item.HasUpdate);
        Assert.True(item.CanInstall);
        Assert.Equal(Strings.common_install.CurrentValue, item.ButtonText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CachedCatalogSupportsCombinedStatusAndMetadataFilters(bool showSource)
    {
        await using var env = new UiTestEnvironment();
        await using var settings = new SettingsService(env.Paths.SettingsFile);
        var page = CreatePage(env, settings);
        settings.Update(s => s.StoreRepositoryUrl = env.Root);
        JsonFiles.Write(env.Paths.StoreCatalogFile, new StoreCatalog
        {
            Location = env.Root, Commit = "abcdef1234567890",
            Plugins =
            [
                new StorePluginInfo
                {
                    Id = "first", Name = "Timer", Version = "2.0.0", FolderPath = env.Root,
                    Author = "Alice", Tags = ["productivity"], Description = "Countdown",
                },
                new StorePluginInfo { Id = "second", Name = "Notes", Version = "1.0.0", FolderPath = env.Root },
            ],
        });

        await page.InitializeAsync(showSource);
        Assert.True(page.HasItems);
        Assert.Equal(showSource, page.SourceExpanded);
        Assert.False(page.IsBusy);
        Assert.Contains("abcdef12", page.LastSyncText);
        Assert.Equal(2, page.VisibleItems.Count);
        var timer = page.Items[0];
        timer.SetInstalledVersion("1.0.0");
        page.FilterIndex = 3;
        foreach (var query in new[] { " ALICE ", "productivity", "countdown", "FIRST", "Timer" })
        {
            page.Query = query;
            Assert.Same(timer, Assert.Single(page.VisibleItems));
        }
        page.FilterIndex = 1;
        Assert.True(page.NoMatches);
        page.Query = "";
        Assert.Equal("second", Assert.Single(page.VisibleItems).Info.Id);
        page.FilterIndex = 2;
        Assert.Same(timer, Assert.Single(page.VisibleItems));
        page.ClearFiltersCommand.Execute(null);
        Assert.False(page.NoMatches);
        Assert.Equal(2, page.VisibleItems.Count);
    }

    [Fact]
    public async Task OnlySuccessfulRefreshPersistsTheTrimmedSource()
    {
        await using var env = new UiTestEnvironment();
        await using var settings = new SettingsService(env.Paths.SettingsFile);
        var page = CreatePage(env, settings);
        JsonFiles.Write(env.Paths.StoreCatalogFile, new StoreCatalog
        {
            Location = "https://github.com/yiszza/XTools.Store", IsIndexed = true,
        });
        await page.InitializeAsync();
        Assert.Equal("https://github.com/yiszza/XTools.Store", page.RepositoryUrl);
        Assert.False(page.SourceExpanded);
        page.RepositoryUrl = "  ";
        await page.RefreshCommand.ExecuteAsync(null);
        Assert.True(page.SourceExpanded);
        Assert.Equal(Strings.store_need_repo.CurrentValue, page.StatusMessage);
        Assert.Equal(ToastSeverity.Warning, page.Status?.Severity);

        var repo = Path.Combine(env.Root, "local");
        Directory.CreateDirectory(Path.Combine(repo, "plugins"));
        page.RepositoryUrl = $"  {repo}  ";
        await page.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(repo, settings.Snapshot().StoreRepositoryUrl);
        Assert.False(page.HasItems);
        Assert.False(page.IsBusy);
        var lastSync = page.LastSyncText;
        Assert.Equal(ToastSeverity.Success, page.Status?.Severity);

        page.SourceExpanded = false;
        page.RepositoryUrl = env.Paths.DataDirectory;
        await page.CheckUpdatesCommand.ExecuteAsync(null);
        Assert.True(page.SourceExpanded);
        Assert.Equal(repo, settings.Snapshot().StoreRepositoryUrl);
        Assert.Equal(lastSync, page.LastSyncText);
        Assert.Equal(repo, page.CatalogLocation);
        Assert.Equal(Strings.store_missing_plugins.CurrentValue, page.StatusMessage);
        Assert.Equal(ToastSeverity.Error, page.Status?.Severity);
        Assert.False(page.IsBusy);
    }

    [Fact]
    public async Task RefreshDisplaysSkippedPluginWarningAlongsideSummary()
    {
        await using var env = new UiTestEnvironment();
        await using var settings = new SettingsService(env.Paths.SettingsFile);
        var page = CreatePage(env, settings);
        var source = Path.Combine(env.Root, "catalog");
        Directory.CreateDirectory(Path.Combine(source, "plugins", "broken"));
        page.RepositoryUrl = source;
        await page.RefreshCommand.ExecuteAsync(null);
        Assert.Contains("broken", page.StatusMessage);
        Assert.Equal(ToastSeverity.Warning, page.Status?.Severity);
        Assert.Contains(string.Format(Strings.store_sync_done.CurrentValue, 0), page.StatusMessage);
    }

    private static StorePageViewModel CreatePage(UiTestEnvironment env, SettingsService settings) =>
        new(new StoreService(env.Paths, NullLogger<StoreService>.Instance), env.Plugins, settings,
            new IconService(NullLogger<IconService>.Instance), NullLogger<StorePageViewModel>.Instance);
}

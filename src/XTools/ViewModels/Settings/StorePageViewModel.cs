using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using XTools.Core;
using XTools.Core.Plugins;
using XTools.Core.Settings;
using XTools.Core.Store;
using XTools.Localization;
using XTools.Platform;

namespace XTools.ViewModels;

/// <summary>
/// 商店列表中的一项。
/// An item in the store list.
/// </summary>
public sealed class StoreItemViewModel : IconCarrierViewModel
{
    private string? _installedVersion;
    private StoreItemState _state = StoreItemState.NotInstalled;

    /// <summary>
    /// 创建商店项。
    /// Creates a store item.
    /// </summary>
    /// <param name="info">
    /// 商店信息。
    /// Store info.
    /// </param>
    /// <param name="icons">
    /// 图标服务。
    /// Icon service.
    /// </param>
    public StoreItemViewModel(StorePluginInfo info, IconService icons, StoreService? store = null)
    {
        Info = info;
        Glyph = "\uE719";
        _ = LoadStoreIconAsync(icons, store);
        HasReadme = info.Index is { } index ? index.Release.Readmes.Length > 0 : PluginReadme.Find(info.FolderPath) is not null;
    }

    public bool HasVersions => Info.Index is not null;
    public string? InstalledVersion => _installedVersion;

    private async Task LoadStoreIconAsync(IconService icons, StoreService? store)
    {
        var path = store is null ? Info.IconPath : await store.GetIconAsync(Info);
        if (!string.IsNullOrWhiteSpace(path)) await LoadIconAsync(icons, null, path, 40);
    }

    internal int? CompareToInstalled(StoreVersion release) =>
        SemVer.TryParse(_installedVersion, out var current) && SemVer.TryParse(release.Version, out var target)
            ? target.CompareTo(current) : null;

    public string VersionAction(StoreVersion release)
    {
        if (!release.Compatible)
            return Strings.store_incompatible.CurrentValue;
        return CompareToInstalled(release) switch
        {
            null => Strings.common_install.CurrentValue,
            < 0 => Strings.store_downgrade.CurrentValue,
            0 => Strings.store_reinstall.CurrentValue,
            _ => Strings.common_update.CurrentValue,
        };
    }

    /// <summary>
    /// 商店目录里是否有 README.md。
    /// Whether the store folder contains a README.md.
    /// </summary>
    public bool HasReadme { get; }

    /// <summary>
    /// 商店信息。
    /// Store info.
    /// </summary>
    public StorePluginInfo Info { get; }

    /// <summary>
    /// 名称。
    /// Name.
    /// </summary>
    public string Name => Info.GetName();

    /// <summary>
    /// 版本。
    /// Version.
    /// </summary>
    public string VersionText => "v" + Info.Version;

    /// <summary>
    /// 作者。
    /// Author.
    /// </summary>
    public string AuthorText => string.IsNullOrWhiteSpace(Info.Author) ? Strings.store_author_unknown.CurrentValue : Info.Author;

    /// <summary>
    /// 描述。
    /// Description.
    /// </summary>
    public string DescriptionText
    {
        get
        {
            var description = Info.GetDescription();
            return string.IsNullOrWhiteSpace(description) ? Strings.store_no_description.CurrentValue : description;
        }
    }

    /// <summary>
    /// 标签文字。
    /// Tags text.
    /// </summary>
    public string TagsText
    {
        get
        {
            var tags = Info.GetTags();
            return tags.Count == 0
                ? string.Empty
                : string.Format(Strings.store_tags.CurrentValue, string.Join(UiText.ListSeparator, tags));
        }
    }

    /// <summary>
    /// 是否有标签。
    /// Whether the plugin has tags.
    /// </summary>
    public bool HasTags => Info.GetTags().Count > 0;
    public string TagSummary => string.Join("  ·  ", Info.GetTags());

    /// <summary>
    /// 按钮文字。
    /// Button text.
    /// </summary>
    public string ButtonText => _state switch
    {
        StoreItemState.NotInstalled => Strings.common_install.CurrentValue,
        StoreItemState.UpdateAvailable => Strings.common_update.CurrentValue,
        _ => Strings.common_installed.CurrentValue,
    };

    /// <summary>
    /// 安装状态文字。
    /// Install state text.
    /// </summary>
    public string InstallStateText => _installedVersion is null
        ? Strings.store_not_installed.CurrentValue
        : string.Format(Strings.store_installed_version.CurrentValue, _installedVersion);

    /// <summary>
    /// 是否可以安装或更新。
    /// Whether the item can be installed or updated.
    /// </summary>
    public bool IsInstalled => _installedVersion is not null;
    public bool HasUpdate => _state == StoreItemState.UpdateAvailable;
    public bool CanInstall => _state is StoreItemState.NotInstalled or StoreItemState.UpdateAvailable;

    /// <summary>
    /// 设置已安装版本并重新计算按钮状态。
    /// Sets the installed version and recalculates the button state.
    /// </summary>
    /// <param name="version">
    /// 已安装版本。
    /// Installed version.
    /// </param>
    public void SetInstalledVersion(string? version)
    {
        _installedVersion = version;
        if (version is null)
        {
            _state = StoreItemState.NotInstalled;
        }
        else if (SemVer.TryParse(version, out var installed) && SemVer.TryParse(Info.Version, out var available))
        {
            _state = available > installed ? StoreItemState.UpdateAvailable : StoreItemState.Installed;
        }
        else
        {
            _state = StoreItemState.Installed;
        }

        OnPropertyChanged(nameof(ButtonText));
        OnPropertyChanged(nameof(InstallStateText));
        OnPropertyChanged(nameof(CanInstall));
        OnPropertyChanged(nameof(IsInstalled));
        OnPropertyChanged(nameof(HasUpdate));
    }

    /// <summary>
    /// 语言切换后刷新按钮与状态文字。
    /// Refreshes the button and state text after a language switch.
    /// </summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(AuthorText));
        OnPropertyChanged(nameof(DescriptionText));
        OnPropertyChanged(nameof(TagsText));
        OnPropertyChanged(nameof(TagSummary));
        OnPropertyChanged(nameof(HasTags));
        OnPropertyChanged(nameof(ButtonText));
        OnPropertyChanged(nameof(InstallStateText));
    }

    private enum StoreItemState
    {
        NotInstalled,
        UpdateAvailable,
        Installed,
    }
}

/// <summary>
/// 扩展商店页视图模型。
/// View model for the store page.
/// </summary>
public sealed partial class StorePageViewModel : PluginListViewModel<StoreItemViewModel>
{
    private readonly StoreService _store;
    private readonly PluginManager _plugins;
    private readonly SettingsService _settings;
    private readonly IconService _icons;
    private readonly ILogger<StorePageViewModel> _logger;

    [ObservableProperty]
    private string _repositoryUrl = string.Empty;

    [ObservableProperty]
    private bool _sourceExpanded;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _lastSyncText = Strings.store_not_synced.CurrentValue;

    [ObservableProperty]
    private bool _hasItems;

    /// <summary>
    /// 创建商店页视图模型。
    /// Creates the view model for the store page.
    /// </summary>
    /// <param name="store">
    /// 商店服务。
    /// Store service.
    /// </param>
    /// <param name="plugins">
    /// 扩展管理器。
    /// Plugin manager.
    /// </param>
    /// <param name="settings">
    /// 设置服务。
    /// Settings service.
    /// </param>
    /// <param name="icons">
    /// 图标服务。
    /// Icon service.
    /// </param>
    /// <param name="logger">
    /// 日志记录器。
    /// Logger.
    /// </param>
    public StorePageViewModel(
        StoreService store,
        PluginManager plugins,
        SettingsService settings,
        IconService icons,
        ILogger<StorePageViewModel> logger)
    {
        _store = store;
        _plugins = plugins;
        _settings = settings;
        _icons = icons;
        _logger = logger;
    }

    protected override IReadOnlyList<StoreItemViewModel> Source => Items;

    protected override bool Matches(StoreItemViewModel item, string query) =>
        (FilterIndex switch { 1 => !item.IsInstalled, 2 => item.IsInstalled, 3 => item.HasUpdate, _ => true }) &&
        Contains(query, item.Info.Id, item.Name, item.AuthorText, item.TagsText, item.DescriptionText);

    /// <summary>
    /// 商店项。
    /// Store items.
    /// </summary>
    public ObservableCollection<StoreItemViewModel> Items { get; } = [];

    /// <summary>
    /// 初始化：读取上次缓存，必要时自动同步。
    /// Initializes by loading the cached catalog and syncing automatically when needed.
    /// </summary>
    /// <returns>
    /// 表示初始化完成的任务。
    /// A task that represents the initialization.
    /// </returns>
    public async Task InitializeAsync(bool showSource = false)
    {
        if (IsBusy) return;
        RepositoryUrl = _settings.Snapshot().StoreRepositoryUrl;
        var hasSource = !string.IsNullOrWhiteSpace(RepositoryUrl);
        SourceExpanded = showSource || !hasSource;
        IsBusy = true;
        try
        {
            var cached = await Task.Run(_store.LoadCached).ConfigureAwait(true);
            if (cached is not null && (!hasSource || cached.Location == RepositoryUrl.Trim()))
            {
                Status = null;
                await ApplyCatalogAsync(cached).ConfigureAwait(true);
                return;
            }
        }
        finally
        {
            IsBusy = false;
        }

        if (!string.IsNullOrWhiteSpace(RepositoryUrl))
        {
            await RefreshAsync().ConfigureAwait(true);
        }
    }

    /// <summary>
    /// 同步仓库。
    /// Synchronizes the repository.
    /// </summary>
    /// <returns>
    /// 表示同步完成的任务。
    /// A task that represents the synchronization.
    /// </returns>
    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var url = RepositoryUrl.Trim();
        if (string.IsNullOrEmpty(url))
        {
            SourceExpanded = true;
            Status = new(Strings.store_need_repo.CurrentValue, ToastSeverity.Warning);
            return;
        }

        IsBusy = true;
        Status = HasItems ? new(Strings.store_syncing.CurrentValue) : null;
        try
        {
            var result = await Task.Run(() => _store.SyncAsync(url)).ConfigureAwait(true);
            if (result.Success && result.Catalog is not null)
            {
                _settings.Update(settings => settings.StoreRepositoryUrl = url);
                await ApplyCatalogAsync(result.Catalog, result.Message).ConfigureAwait(true);
            }
            else
            {
                SourceExpanded = true;
                Status = new(result.Message, ToastSeverity.Error);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "同步扩展商店失败。");
            Status = new(string.Format(Strings.store_sync_failed.CurrentValue, ex.Message), ToastSeverity.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// 检查更新。与刷新行为一致。
    /// Checks for updates; behaves the same as a refresh.
    /// </summary>
    /// <returns>
    /// 表示检查完成的任务。
    /// A task that represents the check.
    /// </returns>
    [RelayCommand]
    private Task CheckUpdates() => RefreshAsync();

    /// <summary>
    /// 安装或更新商店项。
    /// Installs or updates a store item.
    /// </summary>
    /// <param name="item">
    /// 商店项。
    /// Store item.
    /// </param>
    /// <returns>
    /// 表示安装完成的任务。
    /// A task that represents the installation.
    /// </returns>
    [RelayCommand]
    private Task InstallAsync(StoreItemViewModel? item) => InstallVersionAsync(item, null, null);

    public async Task InstallVersionAsync(StoreItemViewModel? item, StoreVersion? release, string? downgradeFrom)
    {
        if (item is null || IsBusy || (release is null ? !item.CanInstall : !release.Compatible))
        {
            return;
        }

        IsBusy = true;
        var action = release is null ? item.ButtonText : item.VersionAction(release);
        Status = new(string.Format(Strings.store_busy.CurrentValue, action, item.Name));
        try
        {
            var result = await Task.Run(() => _store.InstallAsync(_plugins, item.Info, release?.Version, downgradeFrom)).ConfigureAwait(true);
            await ReloadInstalledVersionsAsync().ConfigureAwait(true);
            Status = new(result.Message, result.Success ? ToastSeverity.Success : ToastSeverity.Error);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "安装商店扩展失败。");
            Status = new(string.Format(Strings.store_install_failed.CurrentValue, ex.Message), ToastSeverity.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<IReadOnlyList<StoreVersion>> LoadVersionsAsync(StoreItemViewModel item)
    {
        if (IsBusy || item.Info.Index is null)
            return [];
        IsBusy = true;
        Status = new(Strings.store_loading_versions.CurrentValue);
        try
        {
            var versions = await _store.GetVersionsAsync(item.Info.Index);
            Status = null;
            return versions;
        }
        catch (Exception ex)
        {
            Status = new(string.Format(Strings.store_sync_failed.CurrentValue, ex.Message), ToastSeverity.Error);
            return [];
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Task PrepareReadmeAsync(StoreItemViewModel item) => _store.PrepareReadmeAsync(item.Info);

    // Keep the source of the displayed packages even if the user edits the input or refresh fails.
    internal string CatalogLocation { get; private set; } = string.Empty;

    private async Task ApplyCatalogAsync(StoreCatalog catalog, string summary = "")
    {
        var installed = await Task.Run(_plugins.GetPluginInfos).ConfigureAwait(true);
        var versions = installed.ToDictionary(info => info.Id, info => info.Version, StringComparer.Ordinal);

        CatalogLocation = catalog.Location;
        Items.Clear();
        foreach (var plugin in catalog.Plugins)
        {
            var item = new StoreItemViewModel(plugin, _icons, _store);
            item.SetInstalledVersion(versions.TryGetValue(plugin.Id, out var version) ? version : null);
            Items.Add(item);
        }

        HasItems = Items.Count > 0;
        ApplyFilter();
        LastSyncText = catalog.Commit is { Length: >= 8 }
            ? string.Format(Strings.store_last_sync_commit.CurrentValue, catalog.SyncedAt.ToString("yyyy-MM-dd HH:mm"), catalog.Commit[..8])
            : string.Format(Strings.store_last_sync.CurrentValue, catalog.SyncedAt.ToString("yyyy-MM-dd HH:mm"));
        if (catalog.Warnings.Count > 0)
        {
            Status = new(string.Join(LocalizationText.SentenceSeparator,
                catalog.Warnings.Take(3).Prepend(summary).Where(message => !string.IsNullOrWhiteSpace(message))),
                ToastSeverity.Warning);
        }
        else if (summary.Length > 0)
        {
            Status = new(summary, ToastSeverity.Success);
        }
    }

    /// <summary>
    /// 语言切换后刷新商店项文字。
    /// Refreshes store item text after a language switch.
    /// </summary>
    public void RefreshLocalization()
    {
        foreach (var item in Items)
        {
            item.RefreshLocalization();
        }
        ApplyFilter();
    }

    private async Task ReloadInstalledVersionsAsync()
    {
        var installed = await Task.Run(_plugins.GetPluginInfos).ConfigureAwait(true);
        var versions = installed.ToDictionary(info => info.Id, info => info.Version, StringComparer.Ordinal);
        foreach (var item in Items)
        {
            item.SetInstalledVersion(versions.TryGetValue(item.Info.Id, out var version) ? version : null);
        }
        ApplyFilter();
    }
}

using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using XTools.Core.Plugins;
using XTools.Localization;
using XTools.Platform;

namespace XTools.ViewModels;

/// <summary>
/// 扩展管理页视图模型。
/// View model for the plugin management page.
/// </summary>
public sealed partial class ExtensionsPageViewModel : PluginListViewModel<PluginRowViewModel>
{
    private readonly PluginManager _plugins;
    internal PluginManager PluginsManager => _plugins;
    private readonly IconService _icons;
    private readonly ILogger<ExtensionsPageViewModel> _logger;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _hasPlugins;

    /// <summary>
    /// 创建扩展管理页视图模型。
    /// Creates the view model for the plugin management page.
    /// </summary>
    /// <param name="plugins">
    /// 扩展管理器。
    /// Plugin manager.
    /// </param>
    /// <param name="icons">
    /// 图标服务。
    /// Icon service.
    /// </param>
    /// <param name="logger">
    /// 日志记录器。
    /// Logger.
    /// </param>
    public ExtensionsPageViewModel(
        PluginManager plugins,
        IconService icons,
        ILogger<ExtensionsPageViewModel> logger)
    {
        _plugins = plugins;
        _icons = icons;
        _logger = logger;
    }

    protected override IReadOnlyList<PluginRowViewModel> Source => Plugins;

    protected override bool Matches(PluginRowViewModel item, string query) =>
        (FilterIndex switch { 1 => item.IsEnabled, 2 => !item.IsEnabled, _ => true }) &&
        Contains(query, item.Info.Id, item.Name, item.AuthorText, item.TagsText, item.DescriptionText);

    /// <summary>
    /// 扩展行。
    /// Plugin rows.
    /// </summary>
    public ObservableCollection<PluginRowViewModel> Plugins { get; } = [];

    /// <summary>
    /// 刷新列表。
    /// Refreshes the list.
    /// </summary>
    /// <returns>
    /// 表示刷新完成的任务。
    /// A task that represents the refresh.
    /// </returns>
    public async Task RefreshAsync()
    {
        var infos = await Task.Run(_plugins.GetPluginInfos).ConfigureAwait(true);
        Plugins.Clear();
        foreach (var info in infos)
        {
            Plugins.Add(new PluginRowViewModel(info, _icons));
        }

        HasPlugins = Plugins.Count > 0;
        ApplyFilter();
        StatusMessage = string.Empty;
    }

    /// <summary>
    /// 刷新列表并保留提示文字。
    /// Refreshes the list and keeps the status text.
    /// </summary>
    /// <param name="message">
    /// 提示文字。
    /// Status text.
    /// </param>
    /// <returns>
    /// 表示刷新完成的任务。
    /// A task that represents the refresh.
    /// </returns>
    public async Task RefreshWithMessageAsync(string message)
    {
        await RefreshAsync().ConfigureAwait(true);
        StatusMessage = message;
    }

    /// <summary>
    /// 启用或禁用扩展。
    /// Enables or disables a plugin.
    /// </summary>
    /// <param name="row">
    /// 扩展行。
    /// Plugin row.
    /// </param>
    /// <returns>
    /// 表示操作完成的任务。
    /// A task that represents the operation.
    /// </returns>
    [RelayCommand]
    private async Task ToggleAsync(PluginRowViewModel? row)
    {
        if (row is null || IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var id = row.Info.Id;
            if (row.Info.Enabled)
            {
                await Task.Run(() => _plugins.DisableAsync(id)).ConfigureAwait(true);
                await RefreshWithMessageAsync(string.Format(Strings.extensions_disabled.CurrentValue, row.Name)).ConfigureAwait(true);
            }
            else
            {
                await Task.Run(() => _plugins.EnableAsync(id)).ConfigureAwait(true);
                await RefreshWithMessageAsync(string.Format(Strings.extensions_enabled.CurrentValue, row.Name)).ConfigureAwait(true);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "切换扩展状态失败。");
            StatusMessage = string.Format(Strings.extensions_failed.CurrentValue, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// 重新加载扩展。
    /// Reloads a plugin.
    /// </summary>
    /// <param name="row">
    /// 扩展行。
    /// Plugin row.
    /// </param>
    /// <returns>
    /// 表示操作完成的任务。
    /// A task that represents the operation.
    /// </returns>
    [RelayCommand]
    private async Task ReloadAsync(PluginRowViewModel? row)
    {
        if (row is null || IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() => _plugins.ReloadAsync(row.Info.Id)).ConfigureAwait(true);
            await RefreshWithMessageAsync(string.Format(Strings.extensions_reloaded.CurrentValue, row.Name)).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "重新加载扩展失败。");
            StatusMessage = string.Format(Strings.extensions_reload_failed.CurrentValue, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// 回滚到上一个版本。
    /// Rolls back to the previous version.
    /// </summary>
    /// <param name="row">
    /// 扩展行。
    /// Plugin row.
    /// </param>
    /// <returns>
    /// 表示操作完成的任务。
    /// A task that represents the operation.
    /// </returns>
    public async Task RollbackAsync(PluginRowViewModel row)
    {
        if (IsBusy || !row.CanRollback)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var error = await Task.Run(() => _plugins.RollbackAsync(row.Info.Id)).ConfigureAwait(true);
            if (error is null)
            {
                await RefreshWithMessageAsync(string.Format(Strings.extensions_rolled_back.CurrentValue, row.Name, row.Info.PreviousVersion))
                    .ConfigureAwait(true);
            }
            else
            {
                await RefreshWithMessageAsync(string.Format(Strings.extensions_rollback_failed.CurrentValue, error)).ConfigureAwait(true);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "回滚扩展失败。");
            StatusMessage = string.Format(Strings.extensions_rollback_failed.CurrentValue, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// 卸载扩展。
    /// Uninstalls a plugin.
    /// </summary>
    /// <param name="row">
    /// 扩展行。
    /// Plugin row.
    /// </param>
    /// <returns>
    /// 表示操作完成的任务。
    /// A task that represents the operation.
    /// </returns>
    public async Task UninstallAsync(PluginRowViewModel row)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() => _plugins.UninstallAsync(row.Info.Id)).ConfigureAwait(true);
            await RefreshWithMessageAsync(string.Format(Strings.extensions_uninstalled.CurrentValue, row.Name)).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "卸载扩展失败。");
            StatusMessage = string.Format(Strings.extensions_uninstall_failed.CurrentValue, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// 语言切换后刷新扩展行与状态文字。
    /// Refreshes plugin rows and the status text after a language switch.
    /// </summary>
    public void RefreshLocalization()
    {
        foreach (var row in Plugins)
        {
            row.RefreshLocalization();
        }

        ApplyFilter();
        StatusMessage = string.Empty;
    }

    /// <summary>
    /// 安装前读取清单预览（名称、版本、标签）。
    /// Reads the manifest preview (name, version, tags) before installation.
    /// </summary>
    /// <param name="folder">
    /// 插件文件夹。
    /// Plugin folder.
    /// </param>
    /// <returns>
    /// 安装预览。
    /// Installation preview.
    /// </returns>
    public PluginInstallPreview InspectInstall(string folder) => _plugins.InspectLocalInstall(folder);

    /// <summary>
    /// 从本地文件夹安装扩展。
    /// Installs a plugin from a local folder.
    /// </summary>
    /// <param name="folder">
    /// 插件文件夹。
    /// Plugin folder.
    /// </param>
    /// <returns>
    /// 表示安装完成的任务。
    /// A task that represents the installation.
    /// </returns>
    public async Task InstallFromFolderAsync(string folder)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        StatusMessage = Strings.extensions_installing.CurrentValue;
        try
        {
            var result = await Task.Run(() => _plugins.InstallLocalAsync(folder)).ConfigureAwait(true);
            await RefreshWithMessageAsync(result.Message).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "安装扩展失败。");
            StatusMessage = string.Format(Strings.extensions_install_failed.CurrentValue, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// 打开扩展目录。
    /// Opens the plugin folder.
    /// </summary>
    /// <param name="row">
    /// 扩展行。
    /// Plugin row.
    /// </param>
    [RelayCommand]
    private void OpenFolder(PluginRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{row.Info.InstallDirectory}\"")
            {
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "打开扩展目录失败。");
            StatusMessage = string.Format(Strings.extensions_open_dir_failed.CurrentValue, ex.Message);
        }
    }
}

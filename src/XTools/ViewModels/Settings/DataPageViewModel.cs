using CommunityToolkit.Mvvm.ComponentModel;
using XTools.Core;
using XTools.Core.Plugins;
using XTools.Localization;

namespace XTools.ViewModels;

/// <summary>
/// 我的数据页：展示设置、日志、扩展与插件数据所在位置。
/// The data page: shows where settings, logs, extensions, and plugin data live.
/// </summary>
public sealed partial class DataPageViewModel : ObservableObject
{
    private readonly int _pluginsCount;
    private readonly int _commandCount;

    /// <summary>
    /// 创建数据页视图模型。
    /// Creates the view model for the data page.
    /// </summary>
    /// <param name="paths">
    /// 应用数据目录。
    /// The application data paths.
    /// </param>
    /// <param name="plugins">
    /// 扩展管理器。
    /// The plugin manager.
    /// </param>
    public DataPageViewModel(AppPaths paths, PluginManager plugins)
    {
        DataDirectory = paths.Root;
        ConfigDirectory = paths.ConfigDirectory;
        LogsDirectory = paths.LogsDirectory;
        PluginsDirectory = paths.PluginsDirectory;
        PluginDataDirectory = paths.PluginDataDirectory;
        TempDirectory = paths.TempDirectory;

        _pluginsCount = plugins.GetPluginInfos().Count;
        _commandCount = plugins.Commands.Count;
    }

    /// <summary>
    /// 数据根目录。
    /// The data root.
    /// </summary>
    public string DataDirectory { get; }

    /// <summary>
    /// 配置目录。
    /// The configuration directory.
    /// </summary>
    public string ConfigDirectory { get; }

    /// <summary>
    /// 日志目录。
    /// The logs directory.
    /// </summary>
    public string LogsDirectory { get; }

    /// <summary>
    /// 已安装扩展目录。
    /// The installed extensions directory.
    /// </summary>
    public string PluginsDirectory { get; }

    /// <summary>
    /// 插件私有数据目录。
    /// The plugin-private data directory.
    /// </summary>
    public string PluginDataDirectory { get; }

    /// <summary>
    /// 临时文件目录。
    /// The temporary files directory.
    /// </summary>
    public string TempDirectory { get; }

    /// <summary>
    /// 扩展与命令数量摘要。
    /// A summary of the extension and command counts.
    /// </summary>
    public string Summary => string.Format(Strings.data_summary.CurrentValue, _pluginsCount, _commandCount);

    /// <summary>
    /// 语言切换后刷新数量摘要。
    /// Refreshes the count summary after a language switch.
    /// </summary>
    public void RefreshLocalization() => OnPropertyChanged(nameof(Summary));
}

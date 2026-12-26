namespace XTools.Core;

/// <summary>
/// XTools 的数据目录布局。默认在 <c>%LocalAppData%\XTools</c> 之下，可通过环境变量或构造参数覆盖根目录。
/// XTools data directory layout. By default everything lives under <c>%LocalAppData%\XTools</c>; the root can be overridden by an environment variable or a constructor argument.
/// </summary>
public sealed class AppPaths
{
    /// <summary>
    /// 创建指向默认根目录的路径集合。
    /// Creates a set of paths rooted at the default directory.
    /// </summary>
    /// <param name="root">
    /// 可选的自定义根目录，用于测试。
    /// An optional custom root directory, used in tests.
    /// </param>
    public AppPaths(string? root = null)
    {
        var overrideRoot = Environment.GetEnvironmentVariable("XTOOLS_DATA_DIR");
        Root = root ?? (!string.IsNullOrWhiteSpace(overrideRoot)
            ? Path.GetFullPath(overrideRoot)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XTools"));

        ConfigDirectory = Path.Combine(Root, "config");
        DataDirectory = Path.Combine(Root, "data");
        PluginsDirectory = Path.Combine(Root, "plugins");
        PluginDataDirectory = Path.Combine(Root, "plugins-data");
        StoreDirectory = Path.Combine(Root, "store");
        TempDirectory = Path.Combine(Root, "temp");
        TempPasteDirectory = Path.Combine(TempDirectory, "paste");
        LogsDirectory = Path.Combine(Root, "logs");

        SettingsFile = Path.Combine(ConfigDirectory, "settings.json");
        UsageFile = Path.Combine(DataDirectory, "usage.json");
        ClipboardHistoryFile = Path.Combine(DataDirectory, "clipboard-history.json");
        ClipboardImagesDirectory = Path.Combine(DataDirectory, "clipboard-images");
        InstalledPluginsFile = Path.Combine(PluginsDirectory, "installed.json");
        PendingDeleteFile = Path.Combine(PluginsDirectory, "pending-delete.json");
        StoreRepoDirectory = Path.Combine(StoreDirectory, "repo");
        StoreStateFile = Path.Combine(StoreDirectory, "state.json");
        StoreCatalogFile = Path.Combine(StoreDirectory, "catalog.json");
    }

    /// <summary>
    /// 数据根目录。
    /// The data root directory.
    /// </summary>
    public string Root { get; }

    /// <summary>
    /// 配置目录。
    /// The configuration directory.
    /// </summary>
    public string ConfigDirectory { get; }

    /// <summary>
    /// 数据目录（使用次数等）。
    /// The data directory, holding usage counts and similar data.
    /// </summary>
    public string DataDirectory { get; }

    /// <summary>
    /// 扩展安装根目录。
    /// The root directory for plugin installations.
    /// </summary>
    public string PluginsDirectory { get; }

    /// <summary>
    /// 扩展数据根目录。
    /// The root directory for plugin data.
    /// </summary>
    public string PluginDataDirectory { get; }

    /// <summary>
    /// 扩展商店目录。
    /// The plugin store directory.
    /// </summary>
    public string StoreDirectory { get; }

    /// <summary>
    /// 临时目录。
    /// The temporary directory.
    /// </summary>
    public string TempDirectory { get; }

    /// <summary>
    /// 粘贴图片临时目录。
    /// The temporary directory for pasted images.
    /// </summary>
    public string TempPasteDirectory { get; }

    /// <summary>
    /// 日志目录。
    /// The log directory.
    /// </summary>
    public string LogsDirectory { get; }

    /// <summary>
    /// 设置文件路径。
    /// The path of the settings file.
    /// </summary>
    public string SettingsFile { get; }

    /// <summary>
    /// 使用次数文件路径。
    /// The path of the usage count file.
    /// </summary>
    public string UsageFile { get; }

    /// <summary>
    /// 剪贴板历史文件路径。
    /// The path of the clipboard history file.
    /// </summary>
    public string ClipboardHistoryFile { get; }

    /// <summary>
    /// 剪贴板历史图片目录。
    /// The directory holding clipboard history images.
    /// </summary>
    public string ClipboardImagesDirectory { get; }

    /// <summary>
    /// 已安装扩展清单文件路径。
    /// The path of the manifest file listing installed plugins.
    /// </summary>
    public string InstalledPluginsFile { get; }

    /// <summary>
    /// 待删除目录记录文件路径。
    /// The path of the file recording directories pending deletion.
    /// </summary>
    public string PendingDeleteFile { get; }

    /// <summary>
    /// 插件仓库本地副本目录。
    /// The directory holding the local copy of the plugin repository.
    /// </summary>
    public string StoreRepoDirectory { get; }

    /// <summary>
    /// 扩展商店同步状态文件路径。
    /// The path of the plugin store sync state file.
    /// </summary>
    public string StoreStateFile { get; }

    /// <summary>
    /// 扩展商店目录缓存文件路径。
    /// The path of the plugin store catalog cache file.
    /// </summary>
    public string StoreCatalogFile { get; }

    /// <summary>
    /// 确保所有必要目录存在。
    /// Ensures that all required directories exist.
    /// </summary>
    public void EnsureCreated()
    {
        Directory.CreateDirectory(ConfigDirectory);
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(ClipboardImagesDirectory);
        Directory.CreateDirectory(PluginsDirectory);
        Directory.CreateDirectory(PluginDataDirectory);
        Directory.CreateDirectory(StoreDirectory);
        Directory.CreateDirectory(LogsDirectory);
    }

    /// <summary>
    /// 获取某个扩展的数据目录，必要时创建。
    /// Gets the data directory for a plugin, creating it if needed.
    /// </summary>
    /// <param name="pluginId">
    /// 扩展标识。
    /// The plugin id.
    /// </param>
    /// <returns>
    /// 数据目录路径。
    /// The path of the data directory.
    /// </returns>
    public string GetPluginDataDirectory(string pluginId)
    {
        var path = Path.Combine(PluginDataDirectory, pluginId);
        Directory.CreateDirectory(path);
        return path;
    }
}

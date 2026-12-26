using Microsoft.Extensions.Logging;

namespace XTools.Core.Plugins;

/// <summary>
/// 已安装扩展记录，对应 <c>plugins\installed.json</c> 中的一项。
/// One installed plugin record, matching an entry in <c>plugins\installed.json</c>.
/// </summary>
public sealed class InstalledPluginRecord
{
    /// <summary>
    /// 扩展标识。
    /// Plugin identifier.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// 已安装版本，必须是语义化版本。
    /// Installed version; must be a semantic version.
    /// </summary>
    public string Version { get; set; } = string.Empty;

    /// <summary>
    /// 是否启用；禁用后启动时不加载。
    /// Whether the plugin is enabled; disabled plugins are not loaded at startup.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// 插件目录，相对于 <c>plugins</c> 根目录，例如 <c>timestamp/1.0.0</c>。
    /// Plugin directory relative to the <c>plugins</c> root, for example <c>timestamp/1.0.0</c>.
    /// </summary>
    public string Directory { get; set; } = string.Empty;

    /// <summary>
    /// 安装时间。
    /// Installation time.
    /// </summary>
    public DateTimeOffset InstalledAt { get; set; } = DateTimeOffset.Now;

    /// <summary>
    /// 安装时入口程序集字节的 SHA-256（十六进制字符串），加载时比对；不一致只产生完整性告警，不阻止加载。
    /// SHA-256 of the entry assembly bytes at install time, as a hex string. Compared on load; a mismatch only raises an integrity warning and does not block loading.
    /// </summary>
    public string? EntryHash { get; set; }

    /// <summary>
    /// 可回滚到的上一个版本。
    /// Previous version that can be rolled back to.
    /// </summary>
    public string? PreviousVersion { get; set; }

    /// <summary>
    /// 上一个版本所在的相对目录，相对于 <c>plugins</c> 根目录。
    /// Relative directory of the previous version, relative to the <c>plugins</c> root.
    /// </summary>
    public string? PreviousDirectory { get; set; }
}

/// <summary>
/// 已安装扩展清单的读写。
/// Reads and writes the installed plugin manifest.
/// </summary>
public sealed class InstalledPluginsStore
{
    private readonly string _file;
    private readonly string _pluginsRoot;
    private readonly ILogger _logger;

    /// <summary>
    /// 创建已安装扩展清单。
    /// Creates the installed plugin manifest.
    /// </summary>
    /// <param name="file">
    /// installed.json 路径。
    /// Path to installed.json.
    /// </param>
    /// <param name="pluginsRoot">
    /// 扩展安装根目录；记录中的相对目录都基于它解析。
    /// Plugin installation root; relative directories in records are resolved against it.
    /// </param>
    /// <param name="logger">
    /// 日志记录器。
    /// Logger.
    /// </param>
    public InstalledPluginsStore(string file, string pluginsRoot, ILogger logger)
    {
        _file = file;
        _pluginsRoot = pluginsRoot;
        _logger = logger;
    }

    /// <summary>
    /// 全部记录。
    /// All records.
    /// </summary>
    public List<InstalledPluginRecord> Records { get; private set; } = [];

    /// <summary>
    /// 从磁盘加载，并丢弃缺少 id 或 directory、版本不是语义化版本、目录超出插件根目录的记录。
    /// Loads from disk and drops records that lack an id or directory, use a non-semantic version, or point outside the plugin root.
    /// </summary>
    public void Load()
    {
        var file = JsonFiles.Read<InstalledPluginsFile>(_file, _logger);
        var records = new List<InstalledPluginRecord>();
        if (file?.Plugins is not null)
        {
            foreach (var record in file.Plugins)
            {
                if (record is null || string.IsNullOrWhiteSpace(record.Id) || string.IsNullOrWhiteSpace(record.Directory))
                {
                    _logger.LogWarning("已安装扩展记录缺少 id 或 directory，已忽略。");
                    continue;
                }

                if (!SemVer.TryParse(record.Version, out _))
                {
                    _logger.LogWarning("扩展 {PluginId} 的已安装版本“{Version}”不是语义化版本，已忽略。", record.Id, record.Version);
                    continue;
                }

                if (!TryResolveDirectory(record.Directory, out _))
                {
                    _logger.LogWarning("扩展 {PluginId} 的安装目录无效，已忽略。", record.Id);
                    continue;
                }

                if ((record.PreviousDirectory is not null || record.PreviousVersion is not null) &&
                    (!TryResolveDirectory(record.PreviousDirectory, out _) ||
                     !SemVer.TryParse(record.PreviousVersion, out _)))
                {
                    _logger.LogWarning("扩展 {PluginId} 的回滚记录无效，已忽略该记录。", record.Id);
                    record.PreviousDirectory = null;
                    record.PreviousVersion = null;
                }

                records.Add(record);
            }
        }

        Records = records;
    }

    /// <summary>
    /// 保存到磁盘。
    /// Saves to disk.
    /// </summary>
    /// <returns>
    /// 表示保存完成的任务。
    /// A task that completes when saving finishes.
    /// </returns>
    public Task SaveAsync() => SaveAsync(Records);

    private Task SaveAsync(List<InstalledPluginRecord> records) =>
        JsonFiles.WriteAsync(_file, new InstalledPluginsFile { Plugins = records }, logger: _logger);

    // Called under PluginManager's gate. Only publish a new record set once it is durable.
    internal async Task CommitAsync(string id, InstalledPluginRecord? replacement)
    {
        var next = new List<InstalledPluginRecord>(Records);
        var index = next.FindIndex(item => item.Id == id);
        if (replacement is null)
            next.RemoveAll(item => item.Id == id);
        else if (index < 0)
            next.Add(replacement);
        else
            next[index] = replacement;

        await SaveAsync(next).ConfigureAwait(false);
        Records = next;
    }

    internal async Task SetEnabledAsync(InstalledPluginRecord record, bool enabled)
    {
        var original = record.Enabled;
        record.Enabled = enabled;
        try
        {
            await SaveAsync().ConfigureAwait(false);
        }
        catch
        {
            record.Enabled = original;
            throw;
        }
    }

    /// <summary>
    /// 按标识查找记录，区分大小写。
    /// Finds a record by identifier using an ordinal comparison.
    /// </summary>
    /// <param name="id">
    /// 扩展标识。
    /// Plugin identifier.
    /// </param>
    /// <returns>
    /// 记录；不存在时为 <see langword="null"/>。
    /// The record, or <see langword="null"/> if it does not exist.
    /// </returns>
    public InstalledPluginRecord? Find(string id) =>
        Records.FirstOrDefault(record => string.Equals(record.Id, id, StringComparison.Ordinal));

    /// <summary>
    /// 新增或替换记录，按标识在原位置替换。
    /// Adds or replaces a record, replacing in place by identifier.
    /// </summary>
    /// <param name="record">
    /// 记录。
    /// The record.
    /// </param>
    public void AddOrUpdate(InstalledPluginRecord record)
    {
        var index = Records.FindIndex(item => string.Equals(item.Id, record.Id, StringComparison.Ordinal));
        if (index >= 0)
        {
            Records[index] = record;
        }
        else
        {
            Records.Add(record);
        }
    }

    /// <summary>
    /// 删除记录。
    /// Removes a record.
    /// </summary>
    /// <param name="id">
    /// 扩展标识。
    /// Plugin identifier.
    /// </param>
    /// <returns>
    /// 确实删除时为 <see langword="true"/>。
    /// <see langword="true"/> if a record was actually removed.
    /// </returns>
    public bool Remove(string id) =>
        Records.RemoveAll(item => string.Equals(item.Id, id, StringComparison.Ordinal)) > 0;

    /// <summary>
    /// 获取记录的绝对目录，由插件根目录与记录中的相对目录拼接而成。
    /// Gets the absolute directory of a record by combining the plugin root with the relative directory in the record.
    /// </summary>
    /// <param name="record">
    /// 记录。
    /// The record.
    /// </param>
    /// <returns>
    /// 绝对路径。
    /// The absolute path.
    /// </returns>
    public string GetFullDirectory(InstalledPluginRecord record) =>
        Path.GetFullPath(Path.Combine(_pluginsRoot, record.Directory));

    internal bool TryResolveDirectory(string? directory, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(directory) || Path.IsPathRooted(directory))
            return false;

        try
        {
            var candidate = Path.GetFullPath(Path.Combine(_pluginsRoot, directory));
            if (!IsDescendant(_pluginsRoot, candidate))
                return false;

            fullPath = candidate;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    internal static bool IsDescendant(string parent, string path)
    {
        var relative = Path.GetRelativePath(parent, path);
        return relative is not ("." or "..") && !Path.IsPathRooted(relative) &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private sealed class InstalledPluginsFile
    {
        public int Version { get; set; } = 1;

        public List<InstalledPluginRecord> Plugins { get; set; } = [];
    }
}

using System.Text.Json;
using Microsoft.Extensions.Logging;
using XTools.Contracts;

namespace XTools.Core.Plugins;

/// <summary>
/// 插件级上下文的宿主实现，向插件提供标识、目录、键值存储、日志、宿主版本与 UI 调度器。
/// Host implementation of the plugin-level context, exposing the identity, directories, key-value storage, logger, host version, and UI dispatcher.
/// </summary>
internal sealed class PluginContext : IPluginContext
{
    private readonly ILogger _logger;

    public PluginContext(
        string pluginId,
        string pluginDirectory,
        string dataDirectory,
        ILogger logger,
        Version hostVersion,
        IUiDispatcher dispatcher)
    {
        _logger = logger;
        PluginId = pluginId;
        PluginDirectory = pluginDirectory;
        DataDirectory = dataDirectory;
        Storage = new JsonPluginStorage(Path.Combine(dataDirectory, "storage.json"), pluginId, logger);
        Log = new PluginLogger(logger, pluginId);
        HostVersion = hostVersion;
        Dispatcher = dispatcher;
    }

    public string PluginId { get; }

    public string PluginDirectory { get; }

    public string DataDirectory { get; }

    public IPluginStorage Storage { get; }

    public IPluginLogger Log { get; }

    public Version HostVersion { get; }

    public IUiDispatcher Dispatcher { get; }
}

/// <summary>
/// 插件键值存储，持久化为数据目录下的 storage.json；构造时读入内存，每次写入后立即落盘。
/// Plugin key-value storage persisted as storage.json in the data directory; loaded into memory at construction and flushed after every write.
/// </summary>
internal sealed class JsonPluginStorage : IPluginStorage
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly string _pluginId;
    private readonly ILogger _logger;
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

    public JsonPluginStorage(string path, string pluginId, ILogger logger)
    {
        _path = path;
        _pluginId = pluginId;
        _logger = logger;

        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                if (loaded is not null)
                {
                    foreach (var (key, value) in loaded)
                    {
                        _values[key] = value;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogWarning(ex, "[{PluginId}] 读取插件存储失败，使用空存储。", pluginId);
        }
    }

    public string? Get(string key)
    {
        lock (_gate)
        {
            return _values.TryGetValue(key, out var value) ? value : null;
        }
    }

    public void Set(string key, string? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        lock (_gate)
        {
            if (value is null)
            {
                _values.Remove(key);
            }
            else
            {
                _values[key] = value;
            }

            Save();
        }
    }

    public bool Remove(string key)
    {
        lock (_gate)
        {
            var removed = _values.Remove(key);
            if (removed)
            {
                Save();
            }

            return removed;
        }
    }

    public IReadOnlyDictionary<string, string> GetAll()
    {
        lock (_gate)
        {
            return new Dictionary<string, string>(_values, StringComparer.Ordinal);
        }
    }

    private void Save()
    {
        try
        {
            JsonFiles.Write(_path, _values, _logger);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "[{PluginId}] 写入插件存储失败。", _pluginId);
        }
    }
}

/// <summary>
/// 插件日志记录器，所有消息都以插件标识作为前缀。
/// Plugin logger that prefixes every message with the plugin identifier.
/// </summary>
internal sealed class PluginLogger : IPluginLogger
{
    private readonly ILogger _logger;
    private readonly string _pluginId;

    public PluginLogger(ILogger logger, string pluginId)
    {
        _logger = logger;
        _pluginId = pluginId;
    }

    public void Debug(string message) => _logger.LogDebug("[{PluginId}] {Message}", _pluginId, message);

    public void Info(string message) => _logger.LogInformation("[{PluginId}] {Message}", _pluginId, message);

    public void Warn(string message) => _logger.LogWarning("[{PluginId}] {Message}", _pluginId, message);

    public void Error(string message, Exception? exception = null) =>
        _logger.LogError(exception, "[{PluginId}] {Message}", _pluginId, message);
}

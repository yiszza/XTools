using XTools.Contracts;
using XTools.Core.Manifest;
using XTools.Core.Search;

namespace XTools.Core.Plugins;

/// <summary>
/// 单个插件的运行时状态。所有对插件实例、处理器与加载上下文的引用都集中在这里。
/// Runtime state of a single plugin. All references to the plugin instance, handlers, and load context are centralized here.
/// </summary>
internal sealed class PluginRuntime
{
    /// <summary>
    /// 创建插件运行时状态。
    /// Creates the runtime state for a plugin.
    /// </summary>
    /// <param name="record">
    /// 已安装记录。
    /// Installed record.
    /// </param>
    /// <param name="fullDirectory">
    /// 插件目录绝对路径。
    /// Absolute path to the plugin directory.
    /// </param>
    /// <param name="isBuiltin">
    /// 是否为内置扩展。
    /// Whether this is a built-in plugin.
    /// </param>
    public PluginRuntime(InstalledPluginRecord record, string fullDirectory, bool isBuiltin = false)
    {
        Record = record;
        FullDirectory = fullDirectory;
        IsBuiltin = isBuiltin;
    }

    /// <summary>
    /// 已安装记录。
    /// Installed record.
    /// </summary>
    public InstalledPluginRecord Record { get; }

    /// <summary>
    /// 插件目录绝对路径。
    /// Absolute path to the plugin directory.
    /// </summary>
    public string FullDirectory { get; }

    /// <summary>
    /// 是否为随宿主发布的内置扩展。
    /// Whether this is a built-in plugin shipped with the host.
    /// </summary>
    public bool IsBuiltin { get; }

    /// <summary>
    /// 清单与路径描述；卸载后为 <see langword="null"/>。
    /// Manifest and path descriptor, or <see langword="null"/> after unload.
    /// </summary>
    public PluginDescriptor? Descriptor { get; set; }

    /// <summary>
    /// 插件宿主句柄。
    /// Plugin host handle.
    /// </summary>
    public PluginHost? Host { get; set; }

    /// <summary>
    /// 内置扩展的插件上下文；普通插件使用 <see cref="Host"/> 中的上下文。
    /// Plugin context for a built-in extension; regular plugins use the context stored in <see cref="Host"/>.
    /// </summary>
    public PluginContext? Context { get; set; }
    /// <summary>
    /// 内置扩展实例；普通插件为 <see langword="null"/>。
    /// Built-in plugin instance, or <see langword="null"/> for a regular plugin.
    /// </summary>
    public IPlugin? BuiltinPlugin { get; set; }

    /// <summary>
    /// 命令索引项。
    /// Command index entries.
    /// </summary>
    public List<CommandEntry> Entries { get; } = [];

    /// <summary>
    /// 状态。
    /// State.
    /// </summary>
    public PluginState State { get; set; } = PluginState.Disabled;

    /// <summary>
    /// 最近一次错误。
    /// Most recent error.
    /// </summary>
    public string? Error { get; set; }

    /// <summary>
    /// 最近一次加载耗时（毫秒）。
    /// Most recent load duration in milliseconds.
    /// </summary>
    public double? LoadDurationMs { get; set; }

    /// <summary>
    /// 最近一次卸载结果。
    /// Result of the most recent unload.
    /// </summary>
    public string? LastUnloadResult { get; set; }
    public WeakReference? LastUnloadContext { get; set; }

    /// <summary>
    /// 完整性告警：入口程序集哈希与安装记录不一致。
    /// Integrity warning: the entry assembly hash does not match the installed record.
    /// </summary>
    public string? IntegrityWarning { get; set; }

    public volatile PluginLifetime? Lifetime;
    public int FailureCount => Lifetime?.FailureCount ?? 0;
    public int InFlightCalls => Lifetime?.InFlightCalls ?? 0;

    public void CancelInvocations() => Lifetime?.Cancel();
}

/// <summary>
/// 每次加载独立计数，迟到的任务只能修改原实例的计数。
/// A late completion can only affect counters from its own plugin load.
/// </summary>
internal sealed class PluginLifetime : IDisposable
{
    private readonly CancellationTokenSource _source = new();
    private int _inFlight;

    public PluginLifetime() => Token = _source.Token;

    public CancellationToken Token { get; }
    public int FailureCount;
    public int InFlightCalls => Volatile.Read(ref _inFlight);

    public bool TryEnterCall(int limit)
    {
        if (Interlocked.Increment(ref _inFlight) <= limit)
            return true;

        ExitCall();
        return false;
    }

    public void ExitCall() => Interlocked.Decrement(ref _inFlight);
    public void Cancel() => _source.Cancel();
    public void Dispose() => _source.Dispose();
}

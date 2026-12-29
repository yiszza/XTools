using System.Diagnostics;
using Microsoft.Extensions.Logging;
using XTools.Contracts;
using XTools.Localization;
using XTools.Core.Manifest;

namespace XTools.Core.Plugins;

/// <summary>
/// 插件加载结果。
/// Result of loading a plugin.
/// </summary>
public sealed class PluginLoadReport
{
    /// <summary>
    /// 是否成功。
    /// Whether loading succeeded.
    /// </summary>
    public required bool Success { get; init; }

    /// <summary>
    /// 失败原因；成功时为 <see langword="null"/>。
    /// Failure reason; <see langword="null"/> on success.
    /// </summary>
    public string? Error { get; init; }

    /// <summary>
    /// 命令处理器。
    /// Command handlers.
    /// </summary>
    public IReadOnlyDictionary<string, ICommandHandler>? Handlers { get; set; }

    /// <summary>
    /// 插件上下文。
    /// Plugin context.
    /// </summary>
    public IPluginContext? Context { get; set; }

    /// <summary>
    /// 加载耗时（毫秒）。
    /// Load duration in milliseconds.
    /// </summary>
    public double DurationMs { get; init; }

    /// <summary>
    /// 释放对插件处理器与上下文的引用，便于卸载程序集。
    /// Releases references to the plugin handlers and context so the assembly can be unloaded.
    /// </summary>
    public void ClearReferences()
    {
        Handlers = null;
        Context = null;
    }
}

/// <summary>
/// 插件卸载结果。
/// Result of unloading a plugin.
/// </summary>
public sealed class PluginUnloadReport
{
    /// <summary>
    /// 释放和卸载是否顺利完成。程序集的回收时机由运行时决定。
    /// Whether disposal and unload completed without errors. The runtime determines when collection occurs.
    /// </summary>
    public required bool Success { get; init; }

    /// <summary>
    /// 结果说明，例如释放步骤的告警。
    /// Result description, for example warnings from the disposal steps.
    /// </summary>
    public required string Message { get; init; }

    /// <summary>
    /// 卸载耗时。
    /// Time spent unloading.
    /// </summary>
    public TimeSpan Duration { get; init; }
    internal WeakReference? ContextReference { get; init; }

    // Read the latest state without forcing process-wide collections or polling in the background.
    internal string Status => !Success ? Message : ContextReference switch
    {
        null => Message,
        { IsAlive: true } => Strings.plugin_unload_deferred.CurrentValue,
        _ => Strings.plugin_unload_recycled.CurrentValue,
    };
}

/// <summary>
/// 单个插件的加载上下文句柄。宿主对插件的全部引用集中在这里，卸载时整体释放。
/// Handle for the load context of a single plugin. All host references to the plugin live here and are released together on unload.
/// </summary>
internal sealed class PluginHost
{
    private PluginLoadContext? _context;
    private IPlugin? _plugin;
    private readonly object _loadGate = new();
    private volatile bool _abandoned;

    /// <summary>
    /// 插件实例的弱引用，供诊断判断实例是否被回收。
    /// Weak reference to the plugin instance, used by diagnostics to tell whether the instance has been collected.
    /// </summary>
    public WeakReference? PluginReference { get; private set; }

    internal IPlugin? Plugin => _plugin;

    /// <summary>
    /// 加载插件。
    /// Loads the plugin.
    /// </summary>
    /// <param name="descriptor">
    /// 已校验的插件描述。
    /// Validated plugin descriptor.
    /// </param>
    /// <param name="dataDirectory">
    /// 插件数据目录。
    /// Plugin data directory.
    /// </param>
    /// <param name="hostVersion">
    /// 宿主版本。
    /// Host version.
    /// </param>
    /// <param name="dispatcher">
    /// 主窗口 UI 线程调度器。
    /// Dispatcher for the main window's UI thread.
    /// </param>
    /// <param name="logger">
    /// 日志记录器。
    /// Logger.
    /// </param>
    /// <param name="initTimeout">
    /// 初始化超时，同时作为整段加载的超时。
    /// Initialization timeout, also used as the timeout for the whole load.
    /// </param>
    /// <returns>
    /// 加载结果。
    /// The load result.
    /// </returns>
    public Task<PluginLoadReport> LoadAsync(
        PluginDescriptor descriptor,
        string dataDirectory,
        Version hostVersion,
        IUiDispatcher dispatcher,
        ILogger logger,
        TimeSpan initTimeout) =>
        LoadWithTimeoutAsync(descriptor, dataDirectory, hostVersion, dispatcher, logger, initTimeout);

    private async Task<PluginLoadReport> LoadWithTimeoutAsync(
        PluginDescriptor descriptor,
        string dataDirectory,
        Version hostVersion,
        IUiDispatcher dispatcher,
        ILogger logger,
        TimeSpan timeout)
    {
        // 构造函数、GetHandlers 与 InitializeAsync 都可能挂死；整段加载统一加超时，
        // 否则调用方会一直持有 PluginManager 的全局锁。
        // The constructor, GetHandlers, and InitializeAsync can all hang; the whole load runs under one timeout.
        // Otherwise the caller would keep holding the global lock of PluginManager.
        var task = Task.Run(() => LoadCoreAsync(descriptor, dataDirectory, hostVersion, dispatcher, logger, timeout));
        try
        {
            return await task.WaitAsync(timeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            lock (_loadGate)
                _abandoned = true;
            logger.LogError("[{PluginId}] 插件加载超时（{Timeout}）。", descriptor.Id, timeout);
            return Failure(
                string.Format(Strings.host_load_timeout.CurrentValue, timeout.TotalSeconds),
                timeout.TotalMilliseconds);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "[{PluginId}] 插件加载失败。", descriptor.Id);
            return Failure(ex.GetBaseException().Message, 0);
        }
    }

    private async Task<PluginLoadReport> LoadCoreAsync(
        PluginDescriptor descriptor,
        string dataDirectory,
        Version hostVersion,
        IUiDispatcher dispatcher,
        ILogger logger,
        TimeSpan initTimeout)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            PluginLoadContext context;
            lock (_loadGate)
            {
                if (_abandoned)
                    return Failure(Strings.host_cancelled.CurrentValue, stopwatch.Elapsed.TotalMilliseconds);
                _context = context = new PluginLoadContext(descriptor.EntryAssemblyPath);
            }

            // 从内存加载：即使运行时缓存暂时持有类型引用，也不会锁定插件 DLL 文件，
            // 卸载后目录可以立即删除。
            // Loads from memory: even if runtime caches briefly hold type references, the plugin DLL file stays unlocked,
            // so its directory can be deleted right after unload.
            var assemblyBytes = await File.ReadAllBytesAsync(descriptor.EntryAssemblyPath).ConfigureAwait(false);
            using var assemblyStream = new MemoryStream(assemblyBytes, writable: false);
            var assembly = context.LoadFromStream(assemblyStream);
            var entryTypeName = descriptor.Manifest.EntryType!;
            var type = assembly.GetType(entryTypeName, throwOnError: false);
            if (type is null)
            {
                return Failure(
                    string.Format(Strings.host_type_missing.CurrentValue, entryTypeName),
                    stopwatch.Elapsed.TotalMilliseconds);
            }

            if (!typeof(IPlugin).IsAssignableFrom(type))
            {
                return Failure(
                    string.Format(Strings.host_type_not_plugin.CurrentValue, entryTypeName),
                    stopwatch.Elapsed.TotalMilliseconds);
            }

            if (type.GetConstructor(Type.EmptyTypes) is null)
            {
                return Failure(
                    string.Format(Strings.host_ctor_missing.CurrentValue, entryTypeName),
                    stopwatch.Elapsed.TotalMilliseconds);
            }

            if (Activator.CreateInstance(type) is not IPlugin plugin)
            {
                return Failure(
                    string.Format(Strings.host_instance_failed.CurrentValue, entryTypeName),
                    stopwatch.Elapsed.TotalMilliseconds);
            }

            bool accepted;
            lock (_loadGate)
            {
                accepted = !_abandoned;
                if (accepted)
                {
                    _plugin = plugin;
                    PluginReference = new WeakReference(plugin);
                }
            }
            if (!accepted)
            {
                await plugin.DisposeAsync().ConfigureAwait(false);
                return Failure(Strings.host_cancelled.CurrentValue, stopwatch.Elapsed.TotalMilliseconds);
            }

            var pluginContext = new PluginContext(
                descriptor.Id,
                descriptor.Directory,
                dataDirectory,
                logger,
                hostVersion,
                dispatcher);

            using var initCts = new CancellationTokenSource(initTimeout);
            Task? initTask = null;
            try
            {
                if (_abandoned)
                    return Failure(Strings.host_cancelled.CurrentValue, stopwatch.Elapsed.TotalMilliseconds);
                initTask = plugin.InitializeAsync(pluginContext, initCts.Token);
                await initTask.WaitAsync(initTimeout).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                if (initTask is not null)
                    _ = initTask.ContinueWith(static task => _ = task.Exception, CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default);
                initCts.Cancel();
                return Failure(
                    string.Format(Strings.host_init_timeout.CurrentValue, initTimeout.TotalSeconds),
                    stopwatch.Elapsed.TotalMilliseconds);
            }
            finally
            {
                initTask = null;
            }

            if (_abandoned)
                return Failure(Strings.host_cancelled.CurrentValue, stopwatch.Elapsed.TotalMilliseconds);

            var handlers = SnapshotHandlers(plugin, descriptor.Commands);
            if (handlers is null)
            {
                return Failure(Strings.host_handlers_null.CurrentValue, stopwatch.Elapsed.TotalMilliseconds);
            }

            if (_abandoned)
                return Failure(Strings.host_cancelled.CurrentValue, stopwatch.Elapsed.TotalMilliseconds);

            stopwatch.Stop();
            var count = handlers.Count;
            logger.LogInformation(
                "[{PluginId}] 插件加载成功，耗时 {Elapsed:0} 毫秒，命令数 {Count}。",
                descriptor.Id,
                stopwatch.Elapsed.TotalMilliseconds,
                count);

            var report = new PluginLoadReport
            {
                Success = true,
                Handlers = handlers,
                Context = pluginContext,
                DurationMs = stopwatch.Elapsed.TotalMilliseconds,
            };

            // 清空异步状态机中可能残留的程序集与类型引用，否则会阻止 ALC 回收。
            // Clears assembly and type references left in the async state machine; otherwise they would prevent ALC collection.
            assembly = null!;
            type = null!;
            plugin = null!;
            handlers = null!;
            initTask = null!;
            assemblyBytes = null!;
            return report;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "[{PluginId}] 插件加载失败。", descriptor.Id);
            return Failure(ex.GetBaseException().Message, stopwatch.Elapsed.TotalMilliseconds);
        }
    }

    // Keep plugin-defined lookups inside the load timeout. Only published IDs cross this boundary.
    private static Dictionary<string, ICommandHandler>? SnapshotHandlers(
        IPlugin plugin, IReadOnlyList<CommandDefinition> commands)
    {
        var source = plugin.GetHandlers();
        if (source is null) return null;

        var handlers = new Dictionary<string, ICommandHandler>(commands.Count, StringComparer.Ordinal);
        foreach (var command in commands)
        {
            if (source.TryGetValue(command.Id, out var handler) && handler is not null)
                handlers[command.Id] = handler;
        }

        return handlers;
    }

    private static PluginLoadReport Failure(string message, double elapsedMs) => new()
    {
        Success = false,
        Error = message,
        DurationMs = elapsedMs,
    };

    // DisposeAsync may block before returning its ValueTask. Include that work in the timeout.
    internal static async Task DisposeInstanceAsync(IPlugin plugin, TimeSpan timeout)
    {
        var disposal = Task.Run(() => plugin.DisposeAsync().AsTask());
        try
        {
            await disposal.WaitAsync(timeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            _ = ObserveLateDisposalAsync(disposal);
            throw;
        }
    }

    private static async Task ObserveLateDisposalAsync(Task disposal) =>
        await disposal.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

    /// <summary>释放插件和共享缓存，仅保留加载上下文的弱引用供诊断。</summary>
    internal async Task<PluginUnloadReport> UnloadAsync(ILogger logger, TimeSpan disposeTimeout)
    {
        var stopwatch = Stopwatch.StartNew();
        IPlugin? plugin;
        PluginLoadContext? context;
        lock (_loadGate)
        {
            _abandoned = true;
            plugin = _plugin;
            context = _context;
            _plugin = null;
            _context = null;
        }

        string? warning = null;
        if (plugin is not null)
        {
            try
            {
                await DisposeInstanceAsync(plugin, disposeTimeout).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                warning = Strings.host_dispose_timeout.CurrentValue;
                logger.LogWarning("插件 DisposeAsync 超时（{Timeout}）。", disposeTimeout);
            }
            catch (Exception ex)
            {
                warning = string.Format(Strings.host_dispose_failed.CurrentValue, ex.GetBaseException().Message);
                logger.LogWarning(ex, "插件 DisposeAsync 抛出异常。");
            }

            var released = WinRtCacheCleaner.ReleaseDelegatesFrom(plugin.GetType().Assembly);
            if (released > 0)
                logger.LogDebug("已清理 WinRT 缓存中的 {Count} 个插件委托。", released);
        }

        WeakReference? reference = null;
        if (context is not null)
        {
            var released = SharedEchoesCleanup.Release(context);
            if (released > 0)
                logger.LogDebug("已清理共享 Echoes 中的 {Count} 个插件本地化条目。", released);

            reference = new WeakReference(context, trackResurrection: true);
            context.Unload();
            logger.LogInformation("插件卸载已请求，耗时 {Elapsed:0} 毫秒。", stopwatch.Elapsed.TotalMilliseconds);
        }

        return new PluginUnloadReport
        {
            Success = warning is null,
            Message = warning ?? (reference is null ? Strings.host_not_loaded.CurrentValue : Strings.host_unload_requested.CurrentValue),
            Duration = stopwatch.Elapsed,
            ContextReference = reference,
        };
    }
}

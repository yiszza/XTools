using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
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
    /// 是否成功。当前实现只要进入卸载流程就为 <see langword="true"/>，是否被回收由 <see cref="Message"/> 描述。
    /// Whether the operation succeeded. The current implementation always reports <see langword="true"/> once unloading runs; <see cref="Message"/> describes whether collection happened.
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
}

/// <summary>
/// 单个插件的加载上下文句柄。宿主对插件的全部引用集中在这里，卸载时整体释放。
/// Handle for the load context of a single plugin. All host references to the plugin live here and are released together on unload.
/// </summary>
internal sealed class PluginHost
{
    private PluginLoadContext? _context;
    private IPlugin? _plugin;
    private IReadOnlyDictionary<string, ICommandHandler>? _handlers;
    private PluginContext? _pluginContext;
    private readonly object _loadGate = new();
    private volatile bool _abandoned;

    /// <summary>
    /// 插件实例的弱引用，供诊断判断实例是否被回收。
    /// Weak reference to the plugin instance, used by diagnostics to tell whether the instance has been collected.
    /// </summary>
    public WeakReference? PluginReference { get; private set; }

    /// <summary>
    /// 插件上下文。
    /// Plugin context.
    /// </summary>
    public IPluginContext? Context => _pluginContext;

    internal IPlugin? Plugin => _plugin;

    /// <summary>
    /// 命令处理器。
    /// Command handlers.
    /// </summary>
    public IReadOnlyDictionary<string, ICommandHandler>? Handlers => _handlers;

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

            var handlers = plugin.GetHandlers();
            if (handlers is null)
            {
                return Failure(Strings.host_handlers_null.CurrentValue, stopwatch.Elapsed.TotalMilliseconds);
            }

            lock (_loadGate)
            {
                if (_abandoned)
                    return Failure(Strings.host_cancelled.CurrentValue, stopwatch.Elapsed.TotalMilliseconds);
                _pluginContext = pluginContext;
                _handlers = handlers;
            }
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

    private static PluginLoadReport Failure(string message, double elapsedMs) => new()
    {
        Success = false,
        Error = message,
        DurationMs = elapsedMs,
    };

    /// <summary>
    /// 卸载插件：释放插件实例、清空宿主引用、清理 WinRT 缓存中的插件委托、卸载加载上下文。
    /// 本方法只请求卸载并返回上下文弱引用，是否真正回收要由调用方在栈帧退出后调用 <see cref="WaitForCollection"/> 验证。
    /// 调用前宿主必须已经结束该插件的所有布局并清空命令索引中的引用。
    /// Unloads the plugin: disposes the instance, clears host references, removes plugin delegates from the WinRT cache, and unloads the load context.
    /// This method only requests the unload and returns a weak reference to the context; the caller must verify collection with <see cref="WaitForCollection"/> after its stack frame exits.
    /// The host must have closed all layouts of the plugin and cleared references in the command index beforehand.
    /// </summary>
    /// <param name="logger">
    /// 日志记录器。
    /// Logger.
    /// </param>
    /// <param name="disposeTimeout">
    /// 释放超时，超时后继续卸载并记录告警。
    /// Disposal timeout; unloading continues after it expires and a warning is logged.
    /// </param>
    /// <param name="contextReference">
    /// 加载上下文的弱引用，供调用方在栈帧退出后检查回收。
    /// Weak reference to the load context, so the caller can check collection after its stack frame exits.
    /// </param>
    /// <returns>
    /// 卸载结果。
    /// The unload result.
    /// </returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public PluginUnloadReport Unload(ILogger logger, TimeSpan disposeTimeout, out WeakReference? contextReference)
    {
        var stopwatch = Stopwatch.StartNew();
        var notes = new List<string>();
        lock (_loadGate)
            _abandoned = true;

        Assembly? pluginAssembly = null;
        if (_plugin is not null)
        {
            pluginAssembly = _plugin.GetType().Assembly;

            Task? disposal = null;
            try
            {
                disposal = _plugin.DisposeAsync().AsTask();
                if (!disposal.Wait(disposeTimeout))
                {
                    notes.Add(Strings.host_dispose_timeout.CurrentValue);
                    logger.LogWarning("插件 DisposeAsync 超时（{Timeout}）。", disposeTimeout);
                }
            }
            catch (Exception ex)
            {
                notes.Add(string.Format(Strings.host_dispose_failed.CurrentValue, ex.GetBaseException().Message));
                logger.LogWarning(ex, "插件 DisposeAsync 抛出异常。");
            }
            finally
            {
                disposal = null;
            }
        }

        _handlers = null;
        _plugin = null;
        _pluginContext = null;

        // 移除 CsWinRT 静态缓存中的插件委托，否则加载上下文无法回收。
        // Removes the plugin delegates from the CsWinRT static cache; otherwise the load context cannot be collected.
        var released = WinRtCacheCleaner.ReleaseDelegatesFrom(pluginAssembly);
        if (released > 0)
        {
            logger.LogDebug("已清理 WinRT 缓存中的 {Count} 个插件委托。", released);
        }

        pluginAssembly = null;

        PluginLoadContext? context = _context;
        _context = null;
        contextReference = null;

        if (context is null)
        {
            stopwatch.Stop();
            return new PluginUnloadReport
            {
                Success = true,
                Message = Strings.host_not_loaded.CurrentValue,
                Duration = stopwatch.Elapsed,
            };
        }

        var releasedLocalization = SharedEchoesCleanup.Release(context);
        if (releasedLocalization > 0)
        {
            logger.LogDebug("已清理共享 Echoes 中的 {Count} 个插件本地化条目。", releasedLocalization);
        }

        contextReference = UnloadContext(ref context);
        stopwatch.Stop();

        var message = notes.Count == 0
            ? Strings.host_unload_requested.CurrentValue
            : string.Join(LocalizationText.SentenceSeparator, notes);

        logger.LogInformation("插件卸载已请求，耗时 {Elapsed:0} 毫秒。", stopwatch.Elapsed.TotalMilliseconds);

        return new PluginUnloadReport
        {
            Success = true,
            Message = message,
            Duration = stopwatch.Elapsed,
        };
    }

    /// <summary>
    /// 卸载加载上下文并返回弱引用。必须与 <see cref="WaitForCollection"/> 分开，
    /// 否则本方法栈帧中的临时引用会让上下文在 GC 时仍然可达。
    /// Unloads the load context and returns a weak reference. This must stay separate from <see cref="WaitForCollection"/>,
    /// otherwise the temporary reference in this stack frame keeps the context reachable during GC.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference UnloadContext(ref PluginLoadContext? context)
    {
        var weak = new WeakReference(context, trackResurrection: true);
        context!.Unload();
        context = null;
        return weak;
    }

    /// <summary>
    /// 等待加载上下文被回收：每轮执行一次完整 GC 并等待终结器，最多 <paramref name="attempts"/> 轮。
    /// 必须在调用 <see cref="Unload"/> 的方法返回之后再调用，否则卸载方法栈帧中的引用会阻止回收。
    /// Waits for the load context to be collected: each round runs a full GC and waits for finalizers, for at most <paramref name="attempts"/> rounds.
    /// It must be called after the method that called <see cref="Unload"/> has returned; otherwise references in that stack frame prevent collection.
    /// </summary>
    /// <param name="weak">
    /// 加载上下文的弱引用。
    /// Weak reference to the load context.
    /// </param>
    /// <returns>
    /// 已回收时为 <see langword="true"/>。
    /// <see langword="true"/> if the context has been collected.
    /// </returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static bool WaitForCollection(WeakReference weak, int attempts = 10)
    {
        for (var i = 0; i < attempts; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            if (!weak.IsAlive)
            {
                return true;
            }

            Thread.Sleep(15);
        }

        return !weak.IsAlive;
    }
}

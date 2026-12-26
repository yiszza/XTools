using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using XTools.Contracts;
using XTools.Core.Manifest;
using XTools.Core.Search;
using XTools.Core.Usage;
using XTools.Localization;

namespace XTools.Core.Plugins;

/// <summary>
/// 扩展宿主管理器：负责加载、调用、禁用、卸载、安装与更新。
/// 所有对插件程序集的引用都保存在 <see cref="PluginRuntime"/> 中，卸载时整体释放。
/// Host manager for plugins: loads, invokes, disables, uninstalls, installs, and updates plugins.
/// All references to plugin assemblies are kept in <see cref="PluginRuntime"/> and released together on unload.
/// </summary>
public sealed partial class PluginManager : IAsyncDisposable
{
    private static readonly TimeSpan InitTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan DisposeTimeout = TimeSpan.FromSeconds(3);

    private readonly PluginInvocationService _invocations;
    private readonly AppPaths _paths;
    private readonly ILogger<PluginManager> _logger;
    private readonly UsageTracker _usage;
    private readonly IUiDispatcher _dispatcher;
    private readonly InstalledPluginsStore _store;
    private readonly CommandIndex _index = new();
    private readonly ConcurrentDictionary<string, PluginRuntime> _runtimes = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _initialized;
    private bool _disposed;

    /// <summary>
    /// 创建扩展管理器。
    /// Creates the plugin manager.
    /// </summary>
    /// <param name="paths">
    /// 数据目录。
    /// Data directories.
    /// </param>
    /// <param name="logger">
    /// 日志记录器。
    /// Logger.
    /// </param>
    /// <param name="usage">
    /// 使用次数统计。
    /// Usage count tracker.
    /// </param>
    /// <param name="dispatcher">
    /// 主窗口 UI 线程调度器，供插件级上下文与所有命令类型使用。
    /// Dispatcher for the main window's UI thread, exposed to the plugin-level context and every command type.
    /// </param>
    public PluginManager(
        AppPaths paths,
        ILogger<PluginManager> logger,
        UsageTracker usage,
        IUiDispatcher dispatcher)
    {
        _paths = paths;
        _logger = logger;
        _usage = usage;
        _dispatcher = dispatcher;
        _invocations = new PluginInvocationService(logger, _runtimes, AutoDisableAsync);
        _store = new InstalledPluginsStore(paths.InstalledPluginsFile, paths.PluginsDirectory, logger);
    }

    /// <summary>
    /// 命令集合发生变化时触发（可能在线程池线程）。
    /// Raised when the command collection changes (possibly on a thread pool thread).
    /// </summary>
    public event EventHandler? CommandsChanged;

    /// <summary>
    /// 扩展因连续失败被自动禁用时触发。
    /// Raised when a plugin is automatically disabled after consecutive failures.
    /// </summary>
    public event EventHandler<PluginAutoDisabledEventArgs>? PluginAutoDisabled;

    /// <summary>
    /// 结束某个插件的全部布局。由宿主注入，管理器在卸载插件前调用。
    /// 回调必须把工作切到 UI 线程并等待布局释放完成。
    /// Closes all layouts of a plugin. Injected by the host and called by the manager before unloading the plugin.
    /// The callback must switch work to the UI thread and wait until the layouts are released.
    /// </summary>
    public Func<string, Task>? CloseLayoutsAsync { get; set; }

    /// <summary>
    /// 卸载前等待所有设置页释放。
    /// Waits for all settings pages to close before unloading.
    /// </summary>
    public event Func<string, Task>? ClosingSettings;

    /// <summary>
    /// 在 UI 线程获取已加载插件的可选设置布局。
    /// Gets an optional settings layout for a loaded plugin on the UI thread.
    /// </summary>
    public ILayout? GetSettingsPage(string pluginId)
    {
        if (!_runtimes.TryGetValue(pluginId, out var runtime) || runtime.State != PluginState.Loaded)
        {
            return null;
        }

        return (runtime.BuiltinPlugin ?? runtime.Host?.Plugin)?.GetSettingsPage();
    }

    /// <summary>
    /// 当前命令快照。
    /// Current command snapshot.
    /// </summary>
    public IReadOnlyList<CommandEntry> Commands => _index.Entries;

    /// <summary>
    /// 最近一次卸载的加载上下文弱引用，供诊断使用。
    /// Weak reference to the most recently unloaded load context, for diagnostics.
    /// </summary>
    public WeakReference? LastUnloadedContext { get; private set; }

    /// <summary>
    /// 诊断：索引中仍持有处理器的命令数量。
    /// Diagnostic: number of commands in the index that still hold a handler.
    /// </summary>
    public int IndexedHandlerCount => _index.Entries.Count(entry => entry.Handler is not null);

    /// <summary>
    /// 诊断：最近一次卸载的插件实例弱引用。
    /// Diagnostic: weak reference to the most recently unloaded plugin instance.
    /// </summary>
    public WeakReference? LastUnloadedPluginReference { get; private set; }

    /// <summary>
    /// 初始化：处理待删除目录，加载全部已启用扩展。
    /// Initialization: processes pending deletions and loads all enabled plugins.
    /// </summary>
    /// <param name="cancellationToken">
    /// 取消标记。
    /// Cancellation token.
    /// </param>
    /// <returns>
    /// 表示初始化完成的任务。
    /// A task representing initialization.
    /// </returns>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_initialized)
            {
                return;
            }

            _store.Load();
            ProcessPendingDeletes();

            foreach (var record in _store.Records)
            {
                var runtime = new PluginRuntime(record, _store.GetFullDirectory(record));
                _runtimes[record.Id] = runtime;

                if (!record.Enabled)
                {
                    runtime.State = PluginState.Disabled;
                    continue;
                }

                await LoadRuntimeAsync(runtime, cancellationToken).ConfigureAwait(false);
            }

            RebuildIndex();
            _initialized = true;
        }
        finally
        {
            _gate.Release();
        }

        RaiseCommandsChanged();
    }

    /// <summary>
    /// 获取全部扩展的信息快照。
    /// Gets an information snapshot of all plugins.
    /// </summary>
    /// <returns>
    /// 扩展信息。
    /// Plugin information.
    /// </returns>
    public IReadOnlyList<PluginInfo> GetPluginInfos()
    {
        return _runtimes.Values
            .Where(static runtime => !runtime.IsBuiltin)
            .Select(CreateInfo)
            .OrderBy(static info => info.Name, StringComparer.CurrentCulture)
            .ToList();
    }

    /// <summary>
    /// 获取单个扩展的信息。
    /// Gets information for a single plugin.
    /// </summary>
    /// <param name="id">
    /// 扩展标识。
    /// Plugin identifier.
    /// </param>
    /// <returns>
    /// 扩展信息；不存在时为 <see langword="null"/>。
    /// Plugin information, or <see langword="null"/> if not found.
    /// </returns>
    public PluginInfo? GetPluginInfo(string id) =>
        _runtimes.TryGetValue(id, out var runtime) ? CreateInfo(runtime) : null;

    /// <summary>
    /// 启用扩展。
    /// Enables a plugin.
    /// </summary>
    /// <param name="id">
    /// 扩展标识。
    /// Plugin identifier.
    /// </param>
    /// <returns>
    /// 表示操作完成的任务。
    /// A task representing the operation.
    /// </returns>
    public async Task EnableAsync(string id)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_runtimes.TryGetValue(id, out var runtime) || runtime.IsBuiltin)
            {
                return;
            }

            await _store.SetEnabledAsync(runtime.Record, true).ConfigureAwait(false);
            // 已加载时再次 Enable 会创建第二个 ALC 与第二份插件实例，先卸载再加载。
            // Enabling an already loaded plugin would create a second ALC and instance; unload before loading again.
            if (runtime.Host is not null || runtime.BuiltinPlugin is not null)
            {
                await UnloadRuntimeAsync(runtime).ConfigureAwait(false);
            }

            await LoadRuntimeAsync(runtime, CancellationToken.None).ConfigureAwait(false);
            RebuildIndex();
        }
        finally
        {
            _gate.Release();
        }

        RaiseCommandsChanged();
    }

    /// <summary>
    /// 禁用扩展：取消调用、结束布局、卸载程序集。
    /// Disables a plugin: cancels invocations, closes layouts, and unloads assemblies.
    /// </summary>
    /// <param name="id">
    /// 扩展标识。
    /// Plugin identifier.
    /// </param>
    /// <returns>
    /// 表示操作完成的任务。
    /// A task representing the operation.
    /// </returns>
    public async Task DisableAsync(string id)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_runtimes.TryGetValue(id, out var runtime) || runtime.IsBuiltin)
            {
                return;
            }

            await _store.SetEnabledAsync(runtime.Record, false).ConfigureAwait(false);
            await UnloadRuntimeAsync(runtime).ConfigureAwait(false);
            RebuildIndex();
        }
        finally
        {
            _gate.Release();
        }

        RaiseCommandsChanged();
    }

    /// <summary>
    /// 重新加载扩展。
    /// Reloads a plugin.
    /// </summary>
    /// <param name="id">
    /// 扩展标识。
    /// Plugin identifier.
    /// </param>
    /// <returns>
    /// 表示操作完成的任务。
    /// A task representing the operation.
    /// </returns>
    public async Task ReloadAsync(string id)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_runtimes.TryGetValue(id, out var runtime) || runtime.IsBuiltin)
            {
                return;
            }

            await UnloadRuntimeAsync(runtime).ConfigureAwait(false);
            if (runtime.Record.Enabled)
            {
                await LoadRuntimeAsync(runtime, CancellationToken.None).ConfigureAwait(false);
            }

            RebuildIndex();
        }
        finally
        {
            _gate.Release();
        }

        RaiseCommandsChanged();
    }

    /// <summary>
    /// 创建一个界面命令的布局。必须在 UI 线程调用。
    /// Creates the layout for a UI command. Must be called on the UI thread.
    /// </summary>
    /// <param name="entry">
    /// 命令。
    /// Command entry.
    /// </param>
    /// <param name="context">
    /// 布局上下文。
    /// Layout context.
    /// </param>
    /// <param name="input">
    /// 当前输入。
    /// Current input.
    /// </param>
    /// <returns>
    /// 布局；插件返回 <see langword="null"/> 时表示取消激活。
    /// The layout, or <see langword="null"/> when the plugin cancels activation.
    /// </returns>
    public ILayout? CreateLayout(CommandEntry entry, ILayoutContext context, LauncherInput input) =>
        _invocations.CreateLayout(entry, context, input);

    /// <summary>
    /// 执行一个动作命令。
    /// Executes an action command.
    /// </summary>
    /// <param name="entry">
    /// 命令。
    /// Command entry.
    /// </param>
    /// <param name="input">
    /// 当前输入。
    /// Current input.
    /// </param>
    /// <param name="dispatcher">
    /// UI 调度器。
    /// UI dispatcher.
    /// </param>
    /// <param name="cancellationToken">
    /// 取消标记。
    /// Cancellation token.
    /// </param>
    /// <returns>
    /// 收尾动作。
    /// The follow-up action.
    /// </returns>
    /// <param name="isHotkey">Whether a global hotkey triggered this command.</param>
    public Task<CommandAction> ExecuteActionAsync(
        CommandEntry entry,
        LauncherInput input,
        IUiDispatcher dispatcher,
        CancellationToken cancellationToken,
        bool isHotkey = false) =>
        _invocations.ExecuteActionAsync(entry, input, dispatcher, cancellationToken, isHotkey);

    /// <summary>
    /// 查询一个结果命令。失败时返回空列表，不抛出异常。
    /// Queries a results command. Returns an empty list on failure instead of throwing.
    /// </summary>
    /// <param name="entry">
    /// 命令。
    /// Command entry.
    /// </param>
    /// <param name="input">
    /// 当前输入。
    /// Current input.
    /// </param>
    /// <param name="dispatcher">
    /// UI 调度器。
    /// UI dispatcher.
    /// </param>
    /// <param name="cancellationToken">
    /// 取消标记。
    /// Cancellation token.
    /// </param>
    /// <returns>
    /// 结果项。
    /// Result items.
    /// </returns>
    public Task<IReadOnlyList<CommandResultItem>> QueryAsync(
        CommandEntry entry,
        LauncherInput input,
        IUiDispatcher dispatcher,
        CancellationToken cancellationToken) =>
        _invocations.QueryAsync(entry, input, dispatcher, cancellationToken);

    /// <summary>
    /// 选中结果项后执行其动作。
    /// Executes the action of a selected result item.
    /// </summary>
    /// <param name="entry">
    /// 命令。
    /// Command entry.
    /// </param>
    /// <param name="input">
    /// 当前输入。
    /// Current input.
    /// </param>
    /// <param name="itemId">
    /// 结果项标识。
    /// Result item identifier.
    /// </param>
    /// <param name="dispatcher">
    /// UI 调度器。
    /// UI dispatcher.
    /// </param>
    /// <param name="cancellationToken">
    /// 取消标记。
    /// Cancellation token.
    /// </param>
    /// <returns>
    /// 收尾动作。
    /// The follow-up action.
    /// </returns>
    public Task<CommandAction> ActivateResultAsync(
        CommandEntry entry,
        LauncherInput input,
        string itemId,
        IUiDispatcher dispatcher,
        CancellationToken cancellationToken) =>
        _invocations.ActivateResultAsync(entry, input, itemId, dispatcher, cancellationToken);

    /// <summary>
    /// 记录一次调用失败；连续 3 次失败时自动禁用插件。
    /// Records one invocation failure; three consecutive failures automatically disable the plugin.
    /// </summary>
    /// <param name="pluginId">
    /// 扩展标识。
    /// Plugin identifier.
    /// </param>
    /// <param name="commandKey">
    /// 命令键。
    /// Command key.
    /// </param>
    /// <param name="exception">
    /// 异常。
    /// Exception.
    /// </param>
    public void ReportFailure(string pluginId, string commandKey, Exception exception) =>
        _invocations.ReportFailure(pluginId, commandKey, exception);

    private async Task AutoDisableAsync(PluginRuntime runtime, PluginLifetime lifetime, int count)
    {
        try
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (runtime.State != PluginState.Loaded || runtime.Lifetime != lifetime)
                {
                    return;
                }

                await UnloadRuntimeAsync(runtime).ConfigureAwait(false);
                runtime.Record.Enabled = false;
                RebuildIndex();
                try
                {
                    await _store.SaveAsync().ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _logger.LogError(ex, "无法保存扩展 {PluginId} 的自动禁用状态，本次会话仍保持禁用。", runtime.Record.Id);
                }
            }
            finally
            {
                _gate.Release();
            }

            _logger.LogWarning("扩展 {PluginId} 连续失败 {Count} 次，已自动禁用。", runtime.Record.Id, count);
            PluginAutoDisabled?.Invoke(this, new PluginAutoDisabledEventArgs
            {
                PluginId = runtime.Record.Id,
                PluginName = runtime.Descriptor?.Name ?? runtime.Record.Id,
                FailureCount = count,
            });
            RaiseCommandsChanged();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "自动禁用扩展 {PluginId} 时发生错误。", runtime.Record.Id);
        }
    }

    /// <summary>
    /// M1 诊断：不经过索引与运行时状态，直接加载并卸载一个插件目录。
    /// M1 diagnostic: loads and unloads a plugin directory directly, bypassing the index and runtime state.
    /// </summary>
    /// <param name="pluginDirectory">
    /// 插件目录。
    /// Plugin directory.
    /// </param>
    /// <returns>
    /// 卸载结果说明。
    /// Unload result message.
    /// </returns>
    public async Task<string> RunRawUnloadProbeAsync(string pluginDirectory)
    {
        var loaded = ManifestLoader.Load(pluginDirectory, AppInfo.HostSemVer);
        if (!loaded.IsValid || loaded.Descriptor is null)
        {
            return string.Format(
                Strings.plugin_manifest_invalid.CurrentValue,
                string.Join(LocalizationText.SentenceSeparator, loaded.Errors));
        }

        var host = new PluginHost();
        var report = await host
            .LoadAsync(loaded.Descriptor, _paths.GetPluginDataDirectory(loaded.Descriptor.Id), AppInfo.HostVersion, _dispatcher, _logger, InitTimeout)
            .ConfigureAwait(false);

        if (!report.Success)
        {
            return string.Format(Strings.plugin_load_failed.CurrentValue, report.Error);
        }

        report.ClearReferences();
        report = null!;
        var unload = host.Unload(_logger, DisposeTimeout, out var weak);
        if (weak is null)
        {
            return unload.Message;
        }

        var collected = PluginHost.WaitForCollection(weak);
        return collected
            ? Strings.plugin_unload_recycled.CurrentValue
            : Strings.plugin_unload_deferred.CurrentValue;
    }

    /// <summary>
    /// 界面语言切换后按新语言重建命令索引与展示名称。
    /// Rebuilds the command index and display names for the new UI language after a language switch.
    /// </summary>
    public void RefreshLocalization()
    {
        RebuildIndex();
        RaiseCommandsChanged();
    }

    private void RebuildIndex()
    {
        var entries = _runtimes.Values
            .Where(static runtime => runtime.State == PluginState.Loaded)
            .OrderBy(static runtime => runtime.Descriptor?.Name ?? runtime.Record.Id, StringComparer.CurrentCulture)
            .SelectMany(static runtime => runtime.Entries)
            .ToList();

        _index.Replace(entries);
    }

    private void RaiseCommandsChanged() => CommandsChanged?.Invoke(this, EventArgs.Empty);

    // Inspect the interface mapping without constructing layouts or retaining collectible plugin types.
    private static bool HasSettingsPage(PluginRuntime runtime)
    {
        if (runtime.State != PluginState.Loaded || (runtime.BuiltinPlugin ?? runtime.Host?.Plugin) is not { } plugin)
            return false;

        var map = plugin.GetType().GetInterfaceMap(typeof(IPlugin));
        var index = Array.FindIndex(map.InterfaceMethods, method => method.Name == nameof(IPlugin.GetSettingsPage));
        return index >= 0 && map.TargetMethods[index].DeclaringType != typeof(IPlugin);
    }

    private PluginInfo CreateInfo(PluginRuntime runtime)
    {
        var descriptor = runtime.Descriptor;
        // Disabled plugins have no loaded assembly after startup. Read only their manifest for display.
        if (descriptor is null && !runtime.Record.Enabled)
        {
            var manifest = ManifestLoader.Load(runtime.FullDirectory, AppInfo.HostSemVer);
            if (manifest.IsValid && manifest.Descriptor?.Id == runtime.Record.Id)
                descriptor = manifest.Descriptor;
        }

        var commands = new List<PluginCommandInfo>();
        foreach (var command in descriptor?.Commands ?? [])
        {
            var key = string.Concat(runtime.Record.Id, ":", command.Id);
            commands.Add(new PluginCommandInfo
            {
                Id = command.Id,
                Name = command.Name,
                OriginalDescription = command.Description,
                Locales = command.Locales,
                ReturnType = command.ReturnType,
                InputTypes = command.Match.InputTypes,
                UsageCount = _usage.GetCount(key),
                IconPath = command.IconPath,
            });
        }

        return new PluginInfo
        {
            Id = runtime.Record.Id,
            Name = descriptor?.Manifest.Name ?? runtime.Record.Id,
            Version = descriptor?.Version ?? runtime.Record.Version,
            Author = descriptor?.Manifest.Author,
            OriginalDescription = descriptor?.Manifest.Description,
            Locales = descriptor?.Manifest.Locales,
            Tags = descriptor?.Tags ?? [],
            IconPath = descriptor?.IconPath,
            InstallDirectory = runtime.FullDirectory,
            Enabled = runtime.Record.Enabled,
            HasSettings = HasSettingsPage(runtime),
            State = runtime.State,
            Error = runtime.Error,
            LoadDurationMs = runtime.LoadDurationMs,
            LastUnloadResult = runtime.LastUnloadResult,
            IntegrityWarning = runtime.IntegrityWarning,
            PreviousVersion = runtime.Record.PreviousVersion,
            FailureCount = runtime.FailureCount,
            InstalledAt = runtime.Record.InstalledAt,
            Commands = commands,
        };
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            foreach (var runtime in _runtimes.Values)
            {
                await UnloadRuntimeAsync(runtime).ConfigureAwait(false);
            }

            _runtimes.Clear();
            RebuildIndex();
        }
        finally
        {
            _gate.Release();
            // 不 Dispose 信号量：迟到的并发调用（例如关闭过程中的启用/禁用）会拿到已释放的实例并抛异常。
            // Do not dispose the semaphore: a late concurrent call (for example enable/disable during shutdown) would
            // receive a disposed instance and throw.
        }
    }
}

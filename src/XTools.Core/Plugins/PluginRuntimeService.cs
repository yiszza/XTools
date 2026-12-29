using Microsoft.Extensions.Logging;
using XTools.Contracts;
using XTools.Core.Manifest;
using XTools.Core.Search;
using XTools.Localization;

namespace XTools.Core.Plugins;

/// <summary>管理单个插件实例的生命周期。调用方持有管理器的变更锁，负责持久化和发布索引。</summary>
internal sealed class PluginRuntimeService(AppPaths paths, ILogger logger, IUiDispatcher dispatcher)
{
    private static readonly TimeSpan InitTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan DisposeTimeout = TimeSpan.FromSeconds(3);
    // Bound a stalled UI dispatcher as well as asynchronous plugin cleanup.
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(10);

    internal Func<string, Task>? CloseLayoutsAsync { get; set; }
    internal event Func<string, Task>? ClosingSettings;
    internal WeakReference? LastUnloadedContext { get; private set; }
    internal WeakReference? LastUnloadedPluginReference { get; private set; }

    internal async Task<PluginRuntime?> LoadBuiltinAsync(
        PluginDescriptor descriptor, IPlugin plugin, CancellationToken cancellationToken)
    {
        var runtime = new PluginRuntime(
            new InstalledPluginRecord
            {
                Id = descriptor.Id,
                Version = descriptor.Version,
                Enabled = true,
                Directory = descriptor.Directory,
                InstalledAt = DateTimeOffset.Now,
            },
            descriptor.Directory,
            isBuiltin: true);

        runtime.State = PluginState.Loading;
        runtime.Descriptor = descriptor;

        var pluginContext = new PluginContext(
            descriptor.Id,
            descriptor.Directory,
            paths.GetPluginDataDirectory(descriptor.Id),
            logger,
            AppInfo.HostVersion,
            dispatcher);

        var entries = new List<CommandEntry>(descriptor.Commands.Count);
        using var init = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        init.CancelAfter(InitTimeout);
        var token = init.Token;
        var registration = Task.Run(async () =>
        {
            await plugin.InitializeAsync(pluginContext, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return TryBuildEntries(descriptor, plugin.GetHandlers(), pluginContext, runtime, entries);
        }, token);

        string? error;
        try
        {
            error = await registration.WaitAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
        }
        catch (Exception ex)
        {
            // A cancelled wait can finish before InitializeAsync. Do not dispose a running instance.
            if (registration.IsCompleted)
                await ReleaseBuiltinAsync(plugin).ConfigureAwait(false);
            else
                _ = ReleaseAfterRegistrationAsync(registration, plugin);

            cancellationToken.ThrowIfCancellationRequested();
            logger.LogError(ex, "内置扩展 {PluginId} 初始化失败。", descriptor.Id);
            return null;
        }

        if (error is not null)
        {
            logger.LogError("内置扩展 {PluginId} 注册失败：{Error}", descriptor.Id, error);
            await ReleaseBuiltinAsync(plugin).ConfigureAwait(false);
            return null;
        }

        runtime.BuiltinPlugin = plugin;
        runtime.Entries.AddRange(entries);
        runtime.Lifetime = new PluginLifetime();
        runtime.State = PluginState.Loaded;
        runtime.LoadDurationMs = 0;
        return runtime;
    }

    private async Task ReleaseAfterRegistrationAsync(Task registration, IPlugin plugin)
    {
        await registration.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await ReleaseBuiltinAsync(plugin).ConfigureAwait(false);
    }

    private async Task<PluginUnloadReport> ReleaseBuiltinAsync(IPlugin plugin)
    {
        try
        {
            await PluginHost.DisposeInstanceAsync(plugin, DisposeTimeout).ConfigureAwait(false);
            return new PluginUnloadReport { Success = true, Message = Strings.plugin_builtin_released.CurrentValue };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "释放内置扩展失败。");
            return new PluginUnloadReport
            {
                Success = false,
                Message = string.Format(Strings.plugin_builtin_release_failed.CurrentValue, ex.GetBaseException().Message),
            };
        }
    }

    private static string? TryBuildEntries(
        PluginDescriptor descriptor,
        IReadOnlyDictionary<string, ICommandHandler> handlers,
        IPluginContext pluginContext,
        PluginRuntime runtime,
        List<CommandEntry> entries)
    {
        var pluginNames = ManifestLocalization.AllNames(descriptor.Manifest.Name, descriptor.Manifest.Locales);
        foreach (var command in descriptor.Commands)
        {
            if (!handlers.TryGetValue(command.Id, out var handler) || handler is null)
            {
                return string.Format(Strings.plugin_handler_missing.CurrentValue, command.Id);
            }

            var matches = command.ReturnType switch
            {
                CommandReturnType.Ui => handler is IUiCommandHandler,
                CommandReturnType.Action => handler is IActionCommandHandler,
                CommandReturnType.Results => handler is IResultsCommandHandler,
                _ => false,
            };

            if (!matches)
            {
                return string.Format(Strings.plugin_handler_mismatch.CurrentValue, command.Id, command.ReturnType);
            }

            entries.Add(new CommandEntry
            {
                PluginId = descriptor.Id,
                PluginName = descriptor.Manifest.Name ?? string.Empty,
                PluginLocales = descriptor.Manifest.Locales,
                PluginNameVariants = pluginNames,
                CommandId = command.Id,
                Hotkey = command.Hotkey,
                Name = command.Name,
                Locales = command.Locales,
                NameVariants = ManifestLocalization.AllNames(command.Name, command.Locales),
                Description = command.Description,
                ReturnType = command.ReturnType,
                Match = command.Match,
                IconPath = command.IconPath,
                Handler = handler,
                PluginContext = pluginContext,
                Runtime = runtime,
            });
        }

        return null;
    }

    internal async Task<bool> LoadAsync(PluginRuntime runtime)
    {
        runtime.State = PluginState.Loading;
        runtime.Error = null;
        runtime.Entries.Clear();
        runtime.Descriptor = null;

        void Fail(string message)
        {
            runtime.State = PluginState.LoadFailed;
            runtime.Error = message;
            runtime.Host = null;
            runtime.Descriptor = null;
            runtime.Entries.Clear();
            runtime.LoadDurationMs = null;
            logger.LogError("[{PluginId}] 扩展加载失败：{Message}", runtime.Record.Id, message);
        }

        if (!Directory.Exists(runtime.FullDirectory))
        {
            Fail(Strings.plugin_dir_missing.CurrentValue);
            return false;
        }

        var loaded = ManifestLoader.Load(runtime.FullDirectory, AppInfo.HostSemVer);
        if (!loaded.IsValid || loaded.Descriptor is null)
        {
            Fail(string.Join(LocalizationText.SentenceSeparator, loaded.Errors));
            return false;
        }

        var descriptor = loaded.Descriptor;
        if (!string.Equals(descriptor.Id, runtime.Record.Id, StringComparison.Ordinal))
        {
            Fail(string.Format(Strings.plugin_id_mismatch.CurrentValue, descriptor.Id, runtime.Record.Id));
            return false;
        }

        var currentHash = PluginPackage.ComputeFileHash(descriptor.EntryAssemblyPath);
        runtime.IntegrityWarning = runtime.Record.EntryHash is { Length: > 0 } expected &&
                                   !string.Equals(expected, currentHash, StringComparison.OrdinalIgnoreCase)
            ? Strings.plugin_integrity_hash.CurrentValue
            : null;
        if (runtime.IntegrityWarning is not null)
        {
            logger.LogWarning("[{PluginId}] {Warning}", runtime.Record.Id, runtime.IntegrityWarning);
        }

        var host = new PluginHost();
        var report = await host
            .LoadAsync(descriptor, paths.GetPluginDataDirectory(descriptor.Id), AppInfo.HostVersion, dispatcher, logger, InitTimeout)
            .ConfigureAwait(false);

        var entries = new List<CommandEntry>(descriptor.Commands.Count);
        var error = report.Success && report.Handlers is not null && report.Context is not null
            ? TryBuildEntries(descriptor, report.Handlers, report.Context, runtime, entries)
            : report.Error ?? Strings.plugin_unknown_error.CurrentValue;
        report.ClearReferences();
        if (error is not null)
        {
            await host.UnloadAsync(logger, DisposeTimeout).ConfigureAwait(false);
            Fail(error);
            return false;
        }

        runtime.Descriptor = descriptor;
        runtime.Host = host;
        runtime.Entries.AddRange(entries);
        runtime.Lifetime?.Dispose();
        runtime.Lifetime = new PluginLifetime();
        runtime.State = PluginState.Loaded;
        runtime.LoadDurationMs = report.DurationMs;
        runtime.Error = null;
        return true;
    }

    internal async Task UnloadAsync(PluginRuntime runtime)
    {
        runtime.State = PluginState.Unloading;
        try
        {
            runtime.CancelInvocations();
        }
        catch (AggregateException ex)
        {
            logger.LogWarning(ex, "[{PluginId}] 取消调用时插件回调失败。", runtime.Record.Id);
        }

        await CloseViewsAsync(ClosingSettings, runtime.Record.Id, "设置页").ConfigureAwait(false);
        await CloseViewsAsync(CloseLayoutsAsync, runtime.Record.Id, "布局").ConfigureAwait(false);

        foreach (var entry in runtime.Entries)
            entry.ClearPluginReferences();
        runtime.Entries.Clear();

        var host = runtime.Host;
        runtime.Host = null;
        LastUnloadedPluginReference = host?.PluginReference;
        if (host is not null)
            runtime.LastUnload = await host.UnloadAsync(logger, DisposeTimeout).ConfigureAwait(false);
        else if (runtime.BuiltinPlugin is { } builtin)
        {
            runtime.BuiltinPlugin = null;
            runtime.LastUnload = await ReleaseBuiltinAsync(builtin).ConfigureAwait(false);
        }

        LastUnloadedContext = runtime.LastUnload?.ContextReference;
        runtime.Lifetime?.Dispose();
        runtime.Lifetime = null;
        runtime.State = PluginState.Disabled;
    }

    private async Task CloseViewsAsync(Func<string, Task>? callbacks, string id, string view)
    {
        if (callbacks is null) return;
        foreach (Func<string, Task> close in callbacks.GetInvocationList())
        {
            try { await close(id).WaitAsync(CloseTimeout).ConfigureAwait(false); }
            catch (Exception ex) { logger.LogWarning(ex, "[{PluginId}] 关闭{View}失败。", id, view); }
        }
    }
}

using Microsoft.Extensions.Logging;
using XTools.Contracts;
using XTools.Core.Manifest;
using XTools.Core.Search;
using XTools.Localization;

namespace XTools.Core.Plugins;

public sealed partial class PluginManager
{
    /// <summary>
    /// 注册内置扩展。内置扩展不经过可回收加载上下文，但走同一条命令索引与调用流程。
    /// Registers a built-in plugin. Built-ins skip the collectible load context but share the same command index and invocation flow.
    /// </summary>
    /// <param name="descriptor">
    /// 清单描述。
    /// Manifest descriptor.
    /// </param>
    /// <param name="plugin">
    /// 插件实例。
    /// Plugin instance.
    /// </param>
    /// <param name="cancellationToken">
    /// 取消标记。
    /// Cancellation token.
    /// </param>
    /// <returns>
    /// 表示注册完成的任务。
    /// A task representing registration.
    /// </returns>
    public async Task RegisterBuiltinAsync(
        PluginDescriptor descriptor,
        IPlugin plugin,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_runtimes.ContainsKey(descriptor.Id))
            {
                return;
            }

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
                _paths.GetPluginDataDirectory(descriptor.Id),
                _logger,
                AppInfo.HostVersion,
                _dispatcher);

            try
            {
                await Task.Run(() => plugin.InitializeAsync(pluginContext, cancellationToken), cancellationToken)
                    .WaitAsync(InitTimeout, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                runtime.State = PluginState.LoadFailed;
                runtime.Error = string.Format(
                    Strings.plugin_builtin_init_failed.CurrentValue,
                    ex.GetBaseException().Message);
                _logger.LogError(ex, "内置扩展 {PluginId} 初始化失败。", descriptor.Id);
                return;
            }

            var handlers = plugin.GetHandlers();
            var entries = new List<CommandEntry>(descriptor.Commands.Count);
            var error = TryBuildEntries(descriptor, handlers, pluginContext, runtime, entries);
            if (error is not null)
            {
                runtime.State = PluginState.LoadFailed;
                runtime.Error = error;
                _logger.LogError("内置扩展 {PluginId} 注册失败：{Error}", descriptor.Id, error);
                try
                {
                    await plugin.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "释放内置扩展失败。");
                }

                return;
            }

            runtime.BuiltinPlugin = plugin;
            runtime.Context = pluginContext;
            runtime.Entries.AddRange(entries);
            runtime.Lifetime = new PluginLifetime();
            runtime.State = PluginState.Loaded;
            runtime.LoadDurationMs = 0;
            _runtimes[descriptor.Id] = runtime;
            RebuildIndex();
            _logger.LogInformation("内置扩展 {PluginId} 已注册，命令数 {Count}。", descriptor.Id, entries.Count);
        }
        finally
        {
            _gate.Release();
        }

        RaiseCommandsChanged();
    }

    private static string? TryBuildEntries(
        PluginDescriptor descriptor,
        IReadOnlyDictionary<string, ICommandHandler> handlers,
        IPluginContext pluginContext,
        PluginRuntime runtime,
        List<CommandEntry> entries)
    {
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
                PluginNameVariants = ManifestLocalization.AllNames(
                    descriptor.Manifest.Name,
                    descriptor.Manifest.Locales),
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

    private async Task<bool> LoadRuntimeAsync(PluginRuntime runtime, CancellationToken cancellationToken)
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
            _logger.LogError("[{PluginId}] 扩展加载失败：{Message}", runtime.Record.Id, message);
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

        var currentHash = ComputeFileHash(descriptor.EntryAssemblyPath);
        runtime.IntegrityWarning = runtime.Record.EntryHash is { Length: > 0 } expected &&
                                   !string.Equals(expected, currentHash, StringComparison.OrdinalIgnoreCase)
            ? Strings.plugin_integrity_hash.CurrentValue
            : null;
        if (runtime.IntegrityWarning is not null)
        {
            _logger.LogWarning("[{PluginId}] {Warning}", runtime.Record.Id, runtime.IntegrityWarning);
        }

        var host = new PluginHost();
        var report = await host
            .LoadAsync(descriptor, _paths.GetPluginDataDirectory(descriptor.Id), AppInfo.HostVersion, _dispatcher, _logger, InitTimeout)
            .ConfigureAwait(false);

        if (!report.Success || report.Handlers is null || report.Context is null)
        {
            report.ClearReferences();
            host.Unload(_logger, DisposeTimeout, out _);
            Fail(report.Error ?? Strings.plugin_unknown_error.CurrentValue);
            return false;
        }

        var entries = new List<CommandEntry>(descriptor.Commands.Count);
        var buildError = TryBuildEntries(descriptor, report.Handlers, report.Context, runtime, entries);
        if (buildError is not null)
        {
            report.ClearReferences();
            host.Unload(_logger, DisposeTimeout, out _);
            Fail(buildError);
            return false;
        }

        report.ClearReferences();
        runtime.Descriptor = descriptor;
        runtime.Host = host;
        runtime.Entries.Clear();
        runtime.Entries.AddRange(entries);
        runtime.Lifetime?.Dispose();
        runtime.Lifetime = new PluginLifetime();
        runtime.State = PluginState.Loaded;
        runtime.LoadDurationMs = report.DurationMs;
        runtime.Error = null;
        return true;
    }

    private async Task UnloadRuntimeAsync(PluginRuntime runtime)
    {
        runtime.State = PluginState.Unloading;
        try
        {
            runtime.CancelInvocations();
        }
        catch (AggregateException ex)
        {
            _logger.LogWarning(ex, "[{PluginId}] 取消调用时插件回调失败。", runtime.Record.Id);
        }

        if (ClosingSettings is { } closeSettings)
        {
            foreach (Func<string, Task> close in closeSettings.GetInvocationList())
            {
                try
                {
                    await close(runtime.Record.Id).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[{PluginId}] 关闭设置页失败。", runtime.Record.Id);
                }
            }
        }

        if (CloseLayoutsAsync is not null)
        {
            try
            {
                await CloseLayoutsAsync(runtime.Record.Id).ConfigureAwait(false);
                // 给 XAML 合成器一个消息周期，释放已移除可视树对插件对象的引用。
                // Give the XAML compositor one message cycle to release references to plugin objects from the removed visual tree.
                await Task.Delay(50).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[{PluginId}] 关闭布局时发生错误。", runtime.Record.Id);
            }
        }

        foreach (var entry in runtime.Entries)
        {
            entry.ClearPluginReferences();
        }

        runtime.Entries.Clear();

        if (runtime.BuiltinPlugin is { } builtin)
        {
            try
            {
                await builtin.DisposeAsync().AsTask().WaitAsync(DisposeTimeout).ConfigureAwait(false);
                runtime.LastUnloadResult = Strings.plugin_builtin_released.CurrentValue;
            }
            catch (Exception ex)
            {
                runtime.LastUnloadResult = string.Format(
                    Strings.plugin_builtin_release_failed.CurrentValue,
                    ex.GetBaseException().Message);
                _logger.LogWarning(ex, "释放内置扩展失败。");
            }

            runtime.BuiltinPlugin = null;
            runtime.Context = null;
        }

        var host = runtime.Host;
        runtime.Host = null;
        LastUnloadedPluginReference = host?.PluginReference;
        PluginUnloadReport? report = null;
        WeakReference? weak = null;
        if (host is not null)
        {
            report = host.Unload(_logger, DisposeTimeout, out weak);
        }

        lock (runtime)
        {
            runtime.LastUnloadContext = weak;
            runtime.LastUnloadResult = report?.Message ?? runtime.LastUnloadResult;
        }
        LastUnloadedContext = weak;
        if (weak is not null)
        {
            // 回收验证放到线程池：在全局卸载锁里跑完整 GC 会把“禁用/卸载扩展”变成一次 UI 冻结。
            // 结果稍后写回，扩展管理页下次刷新即可读到。
            // Collection verification runs on the thread pool: running full GCs while holding the global unload gate
            // turns "disable/uninstall plugin" into a UI freeze. The result is written back for the next refresh.
            var target = runtime;
            _ = Task.Run(() =>
            {
                var collected = PluginHost.WaitForCollection(weak, attempts: 2);
                lock (target)
                {
                    if (target.LastUnloadContext == weak)
                        target.LastUnloadResult = collected
                            ? Strings.plugin_unload_recycled.CurrentValue
                            : Strings.plugin_unload_deferred.CurrentValue;
                }
            });
        }

        runtime.Lifetime?.Dispose();
        runtime.Lifetime = null;
        runtime.State = PluginState.Disabled;
    }
}

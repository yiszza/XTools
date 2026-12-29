using Microsoft.Extensions.Logging;
using XTools.Contracts;
using XTools.Core.Search;
using XTools.Localization;

namespace XTools.Core.Plugins;

/// <summary>
/// 统一处理命令调用、超时与连续失败计数。插件状态变更由管理器在锁内执行。
/// Runs commands and tracks timeouts and failures. The manager serializes plugin state changes.
/// </summary>
internal sealed class PluginInvocationService(
    ILogger logger,
    IReadOnlyDictionary<string, PluginRuntime> runtimes,
    Func<PluginRuntime, PluginLifetime, int, Task> autoDisableAsync)
{
    private static readonly TimeSpan ActivateTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    /// 单个插件允许同时在跑的查询数；超过后跳过新查询，避免挂死的扩展把任务与输入对象越积越多。
    /// Maximum concurrent queries per plugin; beyond it new queries are skipped so a stuck extension cannot keep
    /// accumulating tasks and input objects.
    /// </summary>
    internal const int MaxConcurrentCallsPerPlugin = 8;

    public ILayout? CreateLayout(CommandEntry entry, ILayoutContext context, LauncherInput input)
    {
        if (entry.Handler is not IUiCommandHandler handler)
        {
            throw new InvalidOperationException(string.Format(Strings.plugin_no_ui_handler.CurrentValue, entry.Name));
        }

        var runtime = entry.Runtime;
        var lifetime = runtime?.Lifetime;
        if (runtime is null || lifetime is null || lifetime.Token.IsCancellationRequested)
            return null;

        try
        {
            var layout = handler.CreateLayout(context, input);
            Interlocked.Exchange(ref lifetime.FailureCount, 0);
            return layout;
        }
        catch (Exception ex)
        {
            ReportFailure(runtime, lifetime, entry.Key, ex);
            throw;
        }
    }

    public async Task<CommandAction> ExecuteActionAsync(
        CommandEntry entry,
        LauncherInput input,
        IUiDispatcher dispatcher,
        CancellationToken cancellationToken,
        bool isHotkey = false)
    {
        if (entry.Handler is not IActionCommandHandler handler)
        {
            throw new InvalidOperationException(string.Format(Strings.plugin_no_action_handler.CurrentValue, entry.Name));
        }

        return await InvokeActionAsync(entry, dispatcher, cancellationToken, Timeout.InfiniteTimeSpan,
            context => isHotkey
                ? handler.ExecuteHotkeyAsync(context, input)
                : handler.ExecuteAsync(context, input)).ConfigureAwait(false);
    }

    public async Task<CommandAction> ActivateResultAsync(
        CommandEntry entry,
        LauncherInput input,
        string itemId,
        IUiDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        if (entry.Handler is not IResultsCommandHandler handler)
        {
            throw new InvalidOperationException(string.Format(Strings.plugin_no_results_handler.CurrentValue, entry.Name));
        }

        return await InvokeActionAsync(entry, dispatcher, cancellationToken, ActivateTimeout,
            context => handler.ActivateAsync(context, input, itemId)).ConfigureAwait(false);
    }

    private async Task<CommandAction> InvokeActionAsync(
        CommandEntry entry,
        IUiDispatcher dispatcher,
        CancellationToken cancellationToken,
        TimeSpan timeout,
        Func<CommandContext, Task<CommandAction>> invoke)
    {
        var runtime = entry.Runtime ?? throw new InvalidOperationException(Strings.plugin_not_loaded.CurrentValue);
        var lifetime = runtime.Lifetime ?? throw new InvalidOperationException(Strings.plugin_not_loaded.CurrentValue);
        var pluginContext = entry.PluginContext ?? throw new InvalidOperationException(Strings.plugin_context_unavailable.CurrentValue);

        try
        {
            var action = await RunAsync(invoke, entry.CommandId, pluginContext, dispatcher,
                cancellationToken, lifetime, timeout).ConfigureAwait(false);
            Interlocked.Exchange(ref lifetime.FailureCount, 0);
            return action ?? new CommandAction.Hide();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            ReportFailure(runtime, lifetime, entry.Key, ex);
            throw;
        }
    }

    public async Task<IReadOnlyList<CommandResultItem>> QueryAsync(
        CommandEntry entry,
        LauncherInput input,
        IUiDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        if (entry.Handler is not IResultsCommandHandler handler)
        {
            return [];
        }

        var runtime = entry.Runtime;
        var lifetime = runtime?.Lifetime;
        var pluginContext = entry.PluginContext;
        if (runtime is null || lifetime is null || pluginContext is null)
        {
            return [];
        }

        // 超时只是调用方不再等待，插件里的任务仍在跑并持有输入与上下文；连续输入会累积悬挂任务。
        // 这里给每个插件设并发名额，超限直接跳过本轮查询，避免 UI 与内存被一个挂死的扩展拖垮。
        // A timeout only stops the caller from waiting; the plugin task keeps running and holding the input and context,
        // so repeated typing accumulates hung tasks. Each plugin gets a concurrency budget; beyond it this round's query
        // is skipped instead of letting one stuck extension drag down the UI and memory.
        if (!lifetime.TryEnterCall(MaxConcurrentCallsPerPlugin))
        {
            logger.LogWarning(
                "[{PluginId}] 同时进行的调用达到 {Limit} 个，本次查询已跳过。",
                entry.PluginId,
                MaxConcurrentCallsPerPlugin);
            return [];
        }

        try
        {
            var items = await RunAsync(async context =>
            {
                // Materialize plugin-owned collections inside the timeout, before signalling completion.
                var results = await handler.QueryAsync(context, input).ConfigureAwait(false);
                context.CancellationToken.ThrowIfCancellationRequested();
                return results?.ToArray() ?? [];
            }, entry.CommandId, pluginContext, dispatcher, cancellationToken, lifetime, QueryTimeout, isQuery: true)
                .ConfigureAwait(false);
            Interlocked.Exchange(ref lifetime.FailureCount, 0);
            return items;
        }
        catch (OperationCanceledException)
        {
            return [];
        }
        catch (Exception ex)
        {
            ReportFailure(runtime, lifetime, entry.Key, ex);
            return [];
        }
    }

    private async Task<T> RunAsync<T>(
        Func<CommandContext, Task<T>> invoke, string commandId, IPluginContext plugin,
        IUiDispatcher dispatcher, CancellationToken cancellationToken, PluginLifetime lifetime,
        TimeSpan timeout, bool isQuery = false)
    {
        // Plugin callbacks must never run synchronously on a caller cancelling a search or unloading.
        var invocation = new CancellationTokenSource();
        Task<T>? task = null;
        try
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
            var context = new CommandContext
            {
                CommandId = commandId, Plugin = plugin, Dispatcher = dispatcher, CancellationToken = invocation.Token,
            };
            task = Task.Run(() => invoke(context), wait.Token);
            return await task.WaitAsync(timeout, wait.Token).ConfigureAwait(false);
        }
        finally
        {
            // Mark the invocation cancelled before returning, including on success and failure.
            var callbacks = invocation.CancelAsync();
            if (task is not null && (!task.IsCompleted || !callbacks.IsCompletedSuccessfully))
            {
                _ = FinishCallAsync(task, callbacks, invocation, isQuery ? lifetime : null);
            }
            else
            {
                _ = task?.Exception;
                invocation.Dispose();
                if (isQuery) lifetime.ExitCall();
            }
        }
    }

    private async Task FinishCallAsync(Task task, Task callbacks, CancellationTokenSource invocation,
        PluginLifetime? query)
    {
        // A timed-out handler still owns its original query slot until its work actually ends.
        await task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        query?.ExitCall();
        await callbacks.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (callbacks.Exception is { } error)
            logger.LogWarning(error, "插件取消回调失败。");
        invocation.Dispose();
    }

    public void ReportFailure(string pluginId, string commandKey, Exception exception)
    {
        if (runtimes.TryGetValue(pluginId, out var runtime) && runtime.Lifetime is { } lifetime)
            ReportFailure(runtime, lifetime, commandKey, exception);
    }

    private void ReportFailure(PluginRuntime runtime, PluginLifetime lifetime, string commandKey, Exception exception)
    {
        var count = Interlocked.Increment(ref lifetime.FailureCount);
        logger.LogError(
            exception,
            "[{PluginId}] 命令 {CommandKey} 调用失败，连续失败 {Count} 次。",
            runtime.Record.Id,
            commandKey,
            count);

        if (count >= 3 && runtime.State == PluginState.Loaded && runtime.Lifetime == lifetime)
            _ = autoDisableAsync(runtime, lifetime, count);
    }
}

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
            var items = await RunAsync(context => handler.QueryAsync(context, input),
                entry.CommandId, pluginContext, dispatcher, cancellationToken, lifetime, QueryTimeout, isQuery: true)
                .ConfigureAwait(false);
            Interlocked.Exchange(ref lifetime.FailureCount, 0);
            return items ?? [];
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
        CancellationTokenSource? linked = null;
        Task<T>? task = null;
        Task? cancellation = null;
        try
        {
            linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
            var token = linked.Token;
            var context = new CommandContext
            {
                CommandId = commandId, Plugin = plugin, Dispatcher = dispatcher, CancellationToken = token,
            };
            task = Task.Run(() => invoke(context), token);
            try
            {
                return await task.WaitAsync(timeout, token).ConfigureAwait(false);
            }
            catch (TimeoutException) when (!task.IsCompleted)
            {
                // 保留超时异常用于失败计数，避免慢取消回调延长宿主等待时间。
                // Preserve timeout accounting without waiting for slow plugin callbacks.
                cancellation = linked.CancelAsync();
                throw;
            }
        }
        finally
        {
            if (task is not null && (!task.IsCompleted || cancellation is not null))
                _ = FinishCallAsync(task, cancellation, linked!, isQuery ? lifetime : null);
            else
            {
                if (task is not null)
                    _ = task.Exception;
                linked?.Dispose();
                if (isQuery)
                    lifetime.ExitCall();
            }
        }
    }

    private async Task FinishCallAsync(Task task, Task? cancellation, CancellationTokenSource linked,
        PluginLifetime? query)
    {
        // 等待插件真正结束再归还名额，插件运行期间令牌仍可用。
        // Keep the token and query slot alive until the plugin finishes.
        await task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        query?.ExitCall();
        if (cancellation is not null)
        {
            await cancellation.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (cancellation.Exception is { } error)
                logger.LogWarning(error, "插件取消回调失败。");
        }
        linked.Dispose();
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

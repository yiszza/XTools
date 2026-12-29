using XTools.Contracts;
using XTools.Core.Search;

namespace XTools.ViewModels;

/// <summary>
/// 在 UI 线程协调一轮搜索，按匹配顺序分批显示已完成的分组。
/// Coordinates searches on the UI thread, publishing completed groups in match order.
/// </summary>
internal sealed class SearchCoordinator(
    IUiDispatcher dispatcher,
    Func<CommandEntry, LauncherInput, CancellationToken, Task<IReadOnlyList<CommandResultItem>>> query)
{
    private CancellationTokenSource? _current;

    public CancellationToken BeginQuery()
    {
        var previous = _current;
        var next = new CancellationTokenSource();
        _current = next;

        // 上一轮插件调用可能还在使用令牌，这里只发出取消请求。
        // Previous plugin calls may still use the token, so only request cancellation here.
        previous?.Cancel();
        return next.Token;
    }

    public void Cancel() => _current?.Cancel();

    public async Task QueryGroupsAsync(
        IReadOnlyList<CommandGroup> groups,
        LauncherInput input,
        CancellationToken token,
        Action<IReadOnlyList<CommandGroup>> publish)
    {
        if (token.IsCancellationRequested) return;
        if (groups.Count == 0)
        {
            publish([]);
            return;
        }

        if (groups.Count == 1)
        {
            var group = await QueryGroupAsync(groups[0], input, token).ConfigureAwait(true);
            if (!token.IsCancellationRequested) publish([group]);
            return;
        }

        // 合并同一轮的 UI 更新。上一轮排队的回调不能阻塞下一轮的首批结果。
        // Coalesce updates within this query only. An older callback must never block a new query.
        var pending = new CommandGroup?[groups.Count];
        var renderScheduled = 0;
        var remaining = groups.Count;
        var tasks = new Task[groups.Count];
        for (var i = 0; i < groups.Count; i++)
        {
            tasks[i] = CompleteGroupAsync(i);
        }

        await Task.WhenAll(tasks).ConfigureAwait(true);
        if (!token.IsCancellationRequested)
        {
            publish(pending.OfType<CommandGroup>().ToArray());
        }

        async Task CompleteGroupAsync(int index)
        {
            if (token.IsCancellationRequested) return;
            pending[index] = await QueryGroupAsync(groups[index], input, token).ConfigureAwait(true);
            var left = Interlocked.Decrement(ref remaining);
            if (left <= 0 || token.IsCancellationRequested)
            {
                return;
            }

            if (Interlocked.Exchange(ref renderScheduled, 1) != 0)
            {
                return;
            }

            dispatcher.Post(() =>
            {
                Interlocked.Exchange(ref renderScheduled, 0);
                if (Volatile.Read(ref remaining) > 0 && !token.IsCancellationRequested)
                {
                    publish(pending.OfType<CommandGroup>().ToArray());
                }
            });
        }
    }

    private async Task<CommandGroup> QueryGroupAsync(
        CommandGroup group,
        LauncherInput input,
        CancellationToken token
    )
    {
        try
        {
            // Normalize async provider results off the UI context. Only publication needs it.
            var items = await query(group.Entry, input, token).ConfigureAwait(false);
            if (token.IsCancellationRequested) return group;

            return new CommandGroup
            {
                Entry = group.Entry,
                Score = group.Score,
                Items = SortItems(items, token),
            };
        }
        catch (Exception)
        {
            // 一个分组取消或失败时，其他分组仍可显示。
            // Cancellation or failure in one group must not hide the others.
            return group;
        }
    }

    private static IReadOnlyList<CommandResultItem> SortItems(
        IReadOnlyList<CommandResultItem> items, CancellationToken token
    )
    {
        static bool IsUsable(CommandResultItem? item) =>
            item is not null && !string.IsNullOrWhiteSpace(item.Id) && !string.IsNullOrWhiteSpace(item.Title);

        if (items.Count == 0) return [];
        if (items.Count == 1) return IsUsable(items[0]) ? [items[0]] : [];

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var unique = new List<CommandResultItem>(items.Count);
        var lastScore = double.PositiveInfinity;
        var needsSort = false;
        foreach (var item in items)
        {
            token.ThrowIfCancellationRequested();
            if (!IsUsable(item) || !seen.Add(item.Id)) continue;

            unique.Add(item);
            var score = item.Score ?? double.NegativeInfinity;
            if (score.CompareTo(lastScore) > 0) needsSort = true;
            lastScore = score;
        }

        // Preserve provider order for equal scores, including unscored items.
        return needsSort
            ? unique.OrderByDescending(item => item.Score ?? double.NegativeInfinity).ToList()
            : unique;
    }
}

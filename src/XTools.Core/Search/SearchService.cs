using System.Text.RegularExpressions;
using XTools.Contracts;
using XTools.Core.Usage;

namespace XTools.Core.Search;

/// <summary>
/// 带得分的命令。
/// A command with its match score.
/// </summary>
/// <param name="Entry">
/// 命令。
/// The command.
/// </param>
/// <param name="Score">
/// 匹配得分。
/// The match score.
/// </param>
public sealed record ScoredCommand(CommandEntry Entry, double Score);

/// <summary>
/// 一组结果。查询完成后由调用方填充 <see cref="Items"/>。
/// A result group. The caller fills <see cref="Items"/> after querying.
/// </summary>
public sealed class CommandGroup
{
    /// <summary>
    /// 命令。
    /// The command.
    /// </summary>
    public required CommandEntry Entry { get; init; }

    /// <summary>
    /// 匹配得分。
    /// The match score.
    /// </summary>
    public required double Score { get; init; }

    /// <summary>
    /// 结果项。
    /// The result items.
    /// </summary>
    public IReadOnlyList<CommandResultItem> Items { get; init; } = [];
}

/// <summary>
/// 一次搜索的匹配结果。
/// The match results of one search.
/// </summary>
public sealed class SearchOutcome
{
    /// <summary>
    /// 命令条中的命令，按得分、使用次数、最近使用时间、名称排序。
    /// Commands in the command strip, sorted by score, usage count, last used time, and name.
    /// </summary>
    public IReadOnlyList<ScoredCommand> Commands { get; init; } = [];

    /// <summary>
    /// 结果分组，按得分、使用次数、最近使用时间、名称排序：得分是相关性，使用频次只作为同分时的加成。
    /// Result groups, sorted by score, usage count, last used time, and name: the score carries relevance while
    /// usage only breaks ties.
    /// </summary>
    public IReadOnlyList<CommandGroup> Groups { get; init; } = [];

    /// <summary>
    /// 是否有实际查询（文本非空或含非文本项）。
    /// Whether there is an actual query (non-empty text or non-text items).
    /// </summary>
    public bool HasQuery { get; init; }

    /// <summary>
    /// 是否因为查询为空而没有结果。
    /// Whether no results are shown because the query is empty.
    /// </summary>
    public bool IsEmptyQuery => !HasQuery;
}

/// <summary>
/// 搜索服务：执行匹配、评分与排序。
/// Search service: performs matching, scoring, and sorting.
/// </summary>
public sealed class SearchService
{
    private const int EmptyQueryCommandCount = 6;

    /// <summary>
    /// 参与匹配的查询长度上限，避免超长粘贴放大正则/编辑距离成本。
    /// Upper bound on the query length used for matching, preventing very long pastes from amplifying regex/edit-distance cost.
    /// </summary>
    public const int MaxQueryLength = 256;

    /// <summary>
    /// 一轮匹配里所有清单正则共享的预算；超预算后跳过剩余正则，避免病态模式卡住输入。
    /// Budget shared by all manifest regexes in one round; once spent, remaining regexes are skipped so a pathological
    /// pattern cannot stall typing.
    /// </summary>
    private const double RegexBudgetMilliseconds = 40;

    private readonly UsageTracker _usage;

    /// <summary>
    /// 创建搜索服务。
    /// Creates the search service.
    /// </summary>
    /// <param name="usage">
    /// 使用次数统计。
    /// Usage count tracking.
    /// </param>
    public SearchService(UsageTracker usage)
    {
        _usage = usage;
    }

    /// <summary>
    /// 执行匹配。
    /// Performs matching.
    /// </summary>
    /// <param name="input">
    /// 当前输入。
    /// The current input.
    /// </param>
    /// <param name="entries">
    /// 全部命令。
    /// All commands.
    /// </param>
    /// <param name="cancellationToken">取消本轮搜索。Cancels this search.</param>
    /// <returns>
    /// 匹配结果。结果分组尚未查询，<see cref="CommandGroup.Items"/> 为空。
    /// Match results. Result groups have not been queried yet, so <see cref="CommandGroup.Items"/> is empty.
    /// </returns>
    public async Task<SearchOutcome> SearchAsync(LauncherInput input, IReadOnlyList<CommandEntry> entries,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(entries);
        cancellationToken.ThrowIfCancellationRequested();

        var text = input.Text.Length > MaxQueryLength ? input.Text[..MaxQueryLength] : input.Text;
        var hasQuery = text.Length > 0 || input.Items.Count > 0;
        var commands = new List<ScoredCommand>();
        var groups = new List<CommandGroup>();

        // 排序前取一次使用统计快照：比较器只读不可变数据，排序期间记录新的使用不会让比较结果前后矛盾。
        // Take one usage snapshot before sorting: comparers only read immutable data, so recording new usage while
        // sorting cannot make the comparison inconsistent.
        var usage = _usage.Snapshot();

        var candidates = new List<CommandEntry>();
        void Add(CommandEntry entry, double score)
        {
            if (entry.ReturnType == CommandReturnType.Results)
                groups.Add(new CommandGroup { Entry = entry, Score = score });
            else
                commands.Add(new ScoredCommand(entry, score));
        }

        // 查询规范化只做一次：匹配器此前对每条命令的每个关键词都 Trim+ToLower，等于每次按键分配数百个字符串。
        // Normalize the query once: the matcher used to Trim+ToLower per keyword per command, which allocated hundreds
        // of strings on every keystroke.
        var query = text.Trim().ToLowerInvariant();
        var regexBudgetTicks = (long)(System.Diagnostics.Stopwatch.Frequency * (RegexBudgetMilliseconds / 1000.0));
        var regexTicks = 0L;
        IndexedText[]? previousPluginNames = null;
        var pluginScore = 0.0;

        foreach (var entry in entries)
        {
            if (!AcceptsInput(entry, input))
            {
                continue;
            }

            if (text.Length == 0)
            {
                // 空首页不运行插件。纯图片或文件保留原来的类型匹配，除非处理器主动提供内容判断。
                // Never invoke plugins on the empty home page. Keep type-only matches for unfiltered items.
                if (hasQuery && entry.Handler is IInputMatcher)
                    candidates.Add(entry);
                else
                    Add(entry, 0);
                continue;
            }

            var score = BestScore(query, entry.KeywordIndexes);
            if (entry.ReturnType != CommandReturnType.Results && score < 1.0)
            {
                score = Math.Max(score, BestScore(query, entry.NameIndexes));

                // 同一插件的相邻命令共享名称索引，一轮搜索只需为这组名称评分一次。
                // Adjacent commands share the plugin name indexes. Score that set once per query.
                if (score < 0.90)
                {
                    var names = entry.PluginNameIndexes;
                    if (!ReferenceEquals(previousPluginNames, names))
                    {
                        previousPluginNames = names;
                        pluginScore = BestScore(query, names) * 0.90;
                    }

                    score = Math.Max(score, pluginScore);
                }
            }

            // 只在正则可提高得分时执行，并在每次执行前检查本轮剩余预算。
            // Check the shared budget before running a regex, and only run it if it can improve the score.
            if (score < 0.60 && entry.Match.Regex is { } regex && regexTicks < regexBudgetTicks)
            {
                var started = System.Diagnostics.Stopwatch.GetTimestamp();
                if (IsRegexMatch(regex, text))
                {
                    score = 0.60;
                }

                regexTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
            }

            if (score > 0)
                Add(entry, score);
            else if (entry.Handler is IInputMatcher && entry.Match.InputTypes.Contains(InputType.Text))
                candidates.Add(entry);
        }

        // 固定第一轮结果后才调用插件，不让未命中的命令重复参与关键词评分。
        // Only unmatched candidates receive the full, untruncated input in the second pass.
        if (candidates.Count > 0)
        {
            var batches = candidates.GroupBy(entry => entry.PluginId)
                .Select(batch => MatchBatchAsync(batch, input, cancellationToken));
            foreach (var matches in await Task.WhenAll(batches).ConfigureAwait(false))
            {
                foreach (var match in matches)
                    Add(match.Entry, match.Score);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        SortCommands(commands, usage, scoreFirst: text.Length > 0);
        SortGroups(groups, usage, scoreFirst: text.Length > 0);
        if (!hasQuery)
        {
            commands = commands.Take(EmptyQueryCommandCount).ToList();
            groups.Clear();
        }

        return new SearchOutcome { Commands = commands, Groups = groups, HasQuery = hasQuery };
    }

    // 每个插件一批。同步判断无法强制中断，超时后保留并发名额，直到后台调用实际结束。
    // Run one batch per plugin. Timed-out synchronous calls keep their slot until they actually exit.
    private static async Task<List<ScoredCommand>> MatchBatchAsync(
        IGrouping<string, CommandEntry> batch, LauncherInput input, CancellationToken token)
    {
        var lifetime = batch.First().Runtime?.Lifetime;
        if (lifetime is not null && !lifetime.TryEnterCall(Plugins.PluginInvocationService.MaxConcurrentCallsPerPlugin))
            return [];

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime?.Token ?? default);
        var stop = budget.Token;
        budget.CancelAfter(TimeSpan.FromMilliseconds(50));
        var task = Task.Run(() =>
        {
            var results = new List<ScoredCommand>();
            try
            {
                foreach (var entry in batch)
                {
                    if (stop.IsCancellationRequested)
                        break;

                    try
                    {
                        if (entry.Handler is IInputMatcher matcher && matcher.CanMatch(input))
                            results.Add(new ScoredCommand(entry, matcher.IsFallback ? 0.30 : 0.60));
                    }
                    catch (Exception)
                    {
                        // 单个处理器出错不影响同批其他命令。
                        // A failed matcher cannot suppress other commands in the batch.
                    }
                }
                return results;
            }
            finally
            {
                lifetime?.ExitCall();
            }
        }, CancellationToken.None);

        try
        {
            return await task.WaitAsync(stop).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return [];
        }
    }

    private static double BestScore(string query, IndexedText[] indexes)
    {
        var best = 0.0;
        foreach (var index in indexes)
        {
            best = Math.Max(best, PinyinMatcher.ScoreNormalized(query, index));
            if (best == 1.0)
            {
                break;
            }
        }

        return best;
    }

    private static bool IsRegexMatch(Regex regex, string text)
    {
        try
        {
            return regex.IsMatch(text);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// 按“得分 → 使用次数 → 最近使用 → 名称”排序命令；<paramref name="scoreFirst"/> 为 false 时按使用次数优先（空查询）。
    /// 排序前把使用统计并入排序键，比较器只读字段，避免每次比较都做两次字典查找。
    /// Sorts commands by score, usage count, last used time, and name; with <paramref name="scoreFirst"/> false the
    /// usage count leads (empty query). Usage data is folded into the sort keys first, so comparers read fields instead
    /// of performing two dictionary lookups per comparison.
    /// </summary>
    private static void SortCommands(List<ScoredCommand> commands, Dictionary<string, UsageSnapshot> usage, bool scoreFirst)
    {
        if (commands.Count <= 1)
        {
            return;
        }

        var keys = new CommandSortKey[commands.Count];
        for (var index = 0; index < keys.Length; index++)
        {
            var command = commands[index];
            usage.TryGetValue(command.Entry.Key, out var snapshot);
            keys[index] = new CommandSortKey(
                command,
                snapshot.Count,
                snapshot.LastUsed ?? DateTimeOffset.MinValue);
        }

        Array.Sort(keys, scoreFirst
            ? static (left, right) => CompareByScore(left.Command.Entry, left.Score, left.Count, left.LastUsed, right.Command.Entry, right.Score, right.Count, right.LastUsed)
            : static (left, right) => CompareByUsage(left.Command.Entry, left.Count, left.LastUsed, right.Command.Entry, right.Count, right.LastUsed));

        for (var index = 0; index < keys.Length; index++)
        {
            commands[index] = keys[index].Command;
        }
    }

    private readonly record struct CommandSortKey(ScoredCommand Command, int Count, DateTimeOffset LastUsed)
    {
        public double Score => Command.Score;
    }

    private static void SortGroups(List<CommandGroup> groups, Dictionary<string, UsageSnapshot> usage, bool scoreFirst)
    {
        if (groups.Count <= 1)
        {
            return;
        }

        var keys = new GroupSortKey[groups.Count];
        for (var index = 0; index < keys.Length; index++)
        {
            var group = groups[index];
            usage.TryGetValue(group.Entry.Key, out var snapshot);
            keys[index] = new GroupSortKey(group, snapshot.Count, snapshot.LastUsed ?? DateTimeOffset.MinValue);
        }

        Array.Sort(keys, scoreFirst
            ? static (left, right) => CompareByScore(left.Group.Entry, left.Group.Score, left.Count, left.LastUsed, right.Group.Entry, right.Group.Score, right.Count, right.LastUsed)
            : static (left, right) => CompareByUsage(left.Group.Entry, left.Count, left.LastUsed, right.Group.Entry, right.Count, right.LastUsed));

        for (var index = 0; index < keys.Length; index++)
        {
            groups[index] = keys[index].Group;
        }
    }

    private readonly record struct GroupSortKey(CommandGroup Group, int Count, DateTimeOffset LastUsed);

    private static readonly StringComparer NameComparer = StringComparer.CurrentCulture;

    /// <summary>
    /// 得分优先：相关性第一，使用频次只用来打破平局，避免常用插件压住计算器这类高分结果。
    /// Score first: relevance leads and usage only breaks ties, so a frequently used plugin cannot push a
    /// high-scoring result such as the calculator down the list.
    /// </summary>
    private static int CompareByScore(
        CommandEntry left,
        double leftScore,
        int leftCount,
        DateTimeOffset leftLastUsed,
        CommandEntry right,
        double rightScore,
        int rightCount,
        DateTimeOffset rightLastUsed)
    {
        var result = rightScore.CompareTo(leftScore);
        return result != 0
            ? result
            : CompareByUsage(left, leftCount, leftLastUsed, right, rightCount, rightLastUsed);
    }

    private static int CompareByUsage(
        CommandEntry left,
        int leftCount,
        DateTimeOffset leftLastUsed,
        CommandEntry right,
        int rightCount,
        DateTimeOffset rightLastUsed)
    {
        var result = rightCount.CompareTo(leftCount);
        if (result != 0)
        {
            return result;
        }

        result = rightLastUsed.CompareTo(leftLastUsed);
        if (result != 0)
        {
            return result;
        }

        result = NameComparer.Compare(left.Name, right.Name);
        return result != 0 ? result : string.CompareOrdinal(left.Key, right.Key);
    }

    /// <summary>
    /// 判断命令是否接受当前输入。
    /// Checks whether a command accepts the current input.
    /// </summary>
    /// <param name="entry">
    /// 命令。
    /// The command.
    /// </param>
    /// <param name="input">
    /// 输入。
    /// The input.
    /// </param>
    /// <returns>
    /// 接受时为 <see langword="true"/>。
    /// <see langword="true"/> when the command accepts the input.
    /// </returns>
    public static bool AcceptsInput(CommandEntry entry, LauncherInput input)
    {
        var types = entry.Match.InputTypes;

        if (input.Items.Count == 0)
        {
            return types.Contains(InputType.Text);
        }

        foreach (var item in input.Items)
        {
            switch (item)
            {
                case ImageItem:
                    if (!types.Contains(InputType.Image))
                    {
                        return false;
                    }

                    break;

                case FileItem { IsDirectory: true }:
                    return false;

                case FileItem file:
                    if (!types.Contains(InputType.File))
                    {
                        return false;
                    }

                    if (entry.Match.FileExtensions.Count > 0)
                    {
                        var extension = Path.GetExtension(file.Path).TrimStart('.').ToLowerInvariant();
                        if (!entry.Match.FileExtensions.Contains(extension, StringComparer.Ordinal))
                        {
                            return false;
                        }
                    }

                    break;
            }
        }

        return true;
    }
}

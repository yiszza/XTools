using System.Globalization;
using XTools.Contracts;
using XTools.Core.Apps;
using XTools.Core.Search;
using XTools.Localization;

namespace XTools.Builtin;

/// <summary>
/// 应用名称匹配；评分档位参照宿主的命令匹配规则。
/// App name matching; score tiers follow the host command matcher.
/// </summary>
internal readonly struct AppNameMatcher
{
    private readonly string _query;
    private readonly int _maxDistance;
    private readonly bool _strongMatchesOnly;

    public AppNameMatcher(string query)
    {
        _query = query.Trim().ToLowerInvariant();
        _strongMatchesOnly = ClipboardHistoryHandler.HasTrigger(_query);
        _maxDistance = _query.AsSpan().ContainsAnyExceptInRange('a', 'z')
            ? 0
            : FuzzyMatcher.AllowedDistance(_query.Length);
    }

    public double Score(AppEntry app)
    {
        var q = _query;
        if (string.IsNullOrEmpty(q))
        {
            return 0;
        }

        var raw = app.Raw;

        if (raw == q)
        {
            return 1.00;
        }

        if (raw.StartsWith(q, StringComparison.Ordinal))
        {
            return 0.95;
        }

        if (app.FullPinyin.StartsWith(q, StringComparison.Ordinal))
        {
            return 0.90;
        }

        if (app.Initials.StartsWith(q, StringComparison.Ordinal))
        {
            return 0.85;
        }

        if (raw.Contains(q, StringComparison.Ordinal))
        {
            return 0.80;
        }

        // Keep direct names and prefixes, but skip weak matches for clipboard commands.
        if (_strongMatchesOnly) return 0;

        if (app.FullPinyin.Contains(q, StringComparison.Ordinal) ||
            app.Initials.Contains(q, StringComparison.Ordinal))
        {
            return 0.70;
        }

        if (_maxDistance > 0)
        {
            var distance = Math.Min(
                FuzzyMatcher.Distance(q, raw, _maxDistance),
                Math.Min(
                    FuzzyMatcher.Distance(q, app.FullPinyin, _maxDistance),
                    FuzzyMatcher.Distance(q, app.Initials, _maxDistance)));
            if (distance <= _maxDistance)
            {
                return 0.50 - (0.10 * distance);
            }
        }

        return PinyinMatcher.IsSubsequence(q, app.FullPinyin) ? 0.40 : 0;
    }
}

/// <summary>
/// 应用命令的结果与动作处理器。
/// Result and action handler for the apps command.
/// </summary>
internal sealed class AppsHandler : IResultsCommandHandler, IInputMatcher
{
    public bool IsFallback => true;

    public bool CanMatch(LauncherInput input) => !string.IsNullOrWhiteSpace(input.Text);

    private readonly AppIndex _index;
    private readonly IPluginContext _context;

    public AppsHandler(AppIndex index, IPluginContext context)
    {
        _index = index;
        _context = context;
    }

    public async Task<IReadOnlyList<CommandResultItem>> QueryAsync(CommandContext context, LauncherInput input)
    {
        var text = input.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        // 首次扫描通常 1 秒内完成；启动后立即输入时等它一下，避免应用结果短暂缺失。
        // The first scan usually finishes within one second; wait for it so early queries still see app results.
        try
        {
            await _index.WaitForFirstScanAsync()
                .WaitAsync(TimeSpan.FromMilliseconds(1800), context.CancellationToken)
                .ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // 扫描过慢时先返回已索引到的部分，不阻塞宿主 2 秒查询超时。
            // When the scan is slow, return whatever is indexed so far instead of hitting the host's two-second query timeout.
        }

        var token = context.CancellationToken;
        token.ThrowIfCancellationRequested();
        var matcher = new AppNameMatcher(text);
        var matches = new List<(AppEntry App, double Score)>();
        foreach (var app in _index.Entries)
        {
            token.ThrowIfCancellationRequested();
            var score = matcher.Score(app);
            if (score > 0)
            {
                matches.Add((app, score));
            }
        }

        if (matches.Count == 0)
        {
            return [];
        }

        return matches
            .OrderByDescending(pair => pair.Score)
            .ThenByDescending(pair => GetUsageCount(pair.App))
            .ThenBy(pair => pair.App.Name, StringComparer.CurrentCulture)
            .Take(30)
            .Select(pair => new CommandResultItem
            {
                Id = pair.App.Id,
                Title = pair.App.Name,
                Subtitle = pair.App.TargetPath,
                Icon = IconSpec.FromFile(pair.App.IconPath),
                Score = pair.Score,
            })
            .ToList();
    }

    public Task<CommandAction> ActivateAsync(CommandContext context, LauncherInput input, string itemId)
    {
        var app = _index.Entries.FirstOrDefault(entry => string.Equals(entry.Id, itemId, StringComparison.OrdinalIgnoreCase));
        if (app is null)
        {
            return Task.FromResult<CommandAction>(new CommandAction.KeepOpen(Strings.apps_not_found.CurrentValue));
        }

        try
        {
            if (AppsFolder.IsLaunchPath(app.LaunchPath))
            {
                AppsFolder.Launch(app.LaunchPath);
            }
            else
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(app.LaunchPath)
                {
                    UseShellExecute = true,
                    Arguments = string.Empty,
                });
            }

            try
            {
                RecordUsage(app);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _context.Log.Error($"无法保存应用“{app.Name}”的使用记录。", ex);
            }
            return Task.FromResult<CommandAction>(new CommandAction.Hide());
        }
        catch (Exception ex)
        {
            _context.Log.Error($"启动应用“{app.Name}”失败。", ex);
            return Task.FromResult<CommandAction>(new CommandAction.KeepOpen(
                string.Format(CultureInfo.CurrentCulture, Strings.apps_launch_failed.CurrentValue, app.Name, ex.Message)));
        }
    }

    private int GetUsageCount(AppEntry app)
    {
        var text = _context.Storage.Get(app.UsageKey);
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : 0;
    }

    private void RecordUsage(AppEntry app)
    {
        var count = GetUsageCount(app) + 1;
        _context.Storage.Set(app.UsageKey, count.ToString(CultureInfo.InvariantCulture));
        _context.Storage.Set("last:" + app.Id, DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture));
    }
}

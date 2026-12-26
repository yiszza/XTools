using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using XTools.Contracts;
using XTools.Core.Search;
using XTools.Localization;

namespace XTools.ViewModels;

public sealed partial class MainViewModel
{
    private readonly HashSet<string> _expandedGroups = new(StringComparer.Ordinal);
    private const double TopRowHeight = 84;
    private const double TopRowPadding = 8;
    private const double ResultBottomPadding = 8;
    private const int CollapsedGroupSize = 4;
    private const int MaxTopItems = 9;

    private bool _commandsCurrent;
    private bool _resultsCurrent;
    private IReadOnlyList<CommandGroup> _lastGroups = [];
    private readonly Dictionary<string, ResultRowViewModel> _rowCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CommandStripItemViewModel> _stripCache = new(
        StringComparer.Ordinal
    );

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSearchActions))]
    private bool _hasCommandItems;

    [ObservableProperty]
    private bool _isEmptyHintVisible = true;

    [ObservableProperty]
    private double _estimatedListHeight = 120;

    /// <summary>
    /// 命令条入口。
    /// Command strip entries.
    /// </summary>
    public ObservableCollection<CommandStripItemViewModel> CommandItems { get; } = [];

    /// <summary>
    /// 结果行。
    /// Result rows.
    /// </summary>
    public ObservableCollection<ResultRowViewModel> ResultRows { get; } = [];

    /// <summary>
    /// 搜索结果顶部的应用快捷项（横向一行）。
    /// Quick app items above the search results (a horizontal row).
    /// </summary>
    public ObservableCollection<QuickAppItemViewModel> QuickApps { get; } = [];

    /// <summary>
    /// 顶部命令与应用合并后的显示列表（命令在前，应用在后）。
    /// Merged display list of top commands and apps (commands first, apps after).
    /// </summary>
    public ObservableCollection<TopItemViewModel> TopItems { get; } = [];

    /// <summary>
    /// 是否显示应用快捷行。
    /// Whether the quick app row is shown.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSearchActions))]
    private bool _hasQuickApps;

    /// <summary>
    /// 顶部动作命令或应用快捷行是否可见。
    /// Whether the top action command or quick app row is visible.
    /// </summary>
    public bool HasSearchActions => HasCommandItems || HasQuickApps;

    private void BuildCommandStrip(IReadOnlyList<ScoredCommand> commands)
    {
        var commandItems = new List<CommandStripItemViewModel>(commands.Count);
        var stripKeys = new HashSet<string>(commands.Count, StringComparer.Ordinal);
        foreach (var scored in commands)
        {
            // 命令条按命令键复用：每次按键只重排，不再新建视图模型与图标任务。
            // The command strip is reused per command key: each keystroke only reorders, without new view models or icon tasks.
            if (
                !_stripCache.TryGetValue(scored.Entry.Key, out var item)
                || !ReferenceEquals(item.Entry, scored.Entry)
            )
            {
                item = new CommandStripItemViewModel(scored.Entry, _icons);
            }

            stripKeys.Add(scored.Entry.Key);
            _stripCache[scored.Entry.Key] = item;
            commandItems.Add(item);
        }

        PruneCache(_stripCache, stripKeys);
        SyncItems(CommandItems, commandItems);
        HasCommandItems = commandItems.Count > 0;
        _commandsCurrent = true;
        RebuildTopItems();
    }

    private static bool IsAppGroup(CommandGroup group) =>
        group.Entry.PluginId == "builtin" && group.Entry.CommandId == "apps";

    internal void PublishResults(LauncherInput input, SearchOutcome outcome, IReadOnlyList<CommandGroup> groups)
    {
        // 应用先返回时，避免在其他结果到达之前短暂清空列表并收缩窗口。
        // An apps-only batch must not collapse the window while result providers are pending.
        if (ResultRows.Count > 0 && groups.Count < outcome.Groups.Count
            && !groups.Any(group => group.Items.Count > 0 && !IsAppGroup(group))
            && outcome.Groups.Any(candidate => ResultRows.Any(row => row.GroupEntry == candidate.Entry)
                && !groups.Any(group => group.Entry == candidate.Entry)))
        {
            return;
        }

        _lastInput = input;
        BuildRows(groups);
        UpdateEmptyState(outcome.HasQuery);
    }

    internal void BuildRows(IReadOnlyList<CommandGroup> groups)
    {
        // Partial batches may add earlier groups. Follow an explicit choice by identity, not position.
        var previousRow = _resultsCurrent && _userSelection ? SelectedRow : null;
        var previousTop = _userSelection ? SelectedTopItem : null;
        _lastGroups = groups;
        var appGroup = groups.FirstOrDefault(IsAppGroup);

        if (appGroup is not null)
        {
            BuildQuickApps(appGroup);
        }
        else
        {
            SyncItems(QuickApps, []);
            HasQuickApps = false;
            RebuildTopItems();
        }

        var rows = new List<ResultRowViewModel>();
        var total = 0;
        var rowKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var group in groups)
        {
            if (ReferenceEquals(group, appGroup) || group.Items.Count == 0 || total >= 100)
            {
                continue;
            }

            var expanded = _expandedGroups.Contains(group.Entry.Key);
            var displayCount = expanded ? group.Items.Count : Math.Min(CollapsedGroupSize, group.Items.Count);

            for (var index = 0; index < displayCount && total < 100; index++)
            {
                rows.Add(
                    GetOrCreateRow(
                        group.Entry,
                        group.Items[index],
                        index == 0,
                        totalCount: 0,
                        rowKeys
                    )
                );
                total++;
            }

            if (displayCount < group.Items.Count && total < 100)
            {
                rows.Add(
                    GetOrCreateRow(
                        group.Entry,
                        null,
                        showGroupHeader: false,
                        group.Items.Count,
                        rowKeys
                    )
                );
            }
        }

        PruneCache(_rowCache, rowKeys);
        SyncItems(ResultRows, rows);

        _resultsCurrent = true;
        var topIndex = previousTop is null ? -1 : TopItems.IndexOf(previousTop);
        if (topIndex < 0 && previousTop is QuickAppItemViewModel previousApp)
            topIndex = Array.FindIndex(TopItems.ToArray(), item => item is QuickAppItemViewModel app &&
                app.Entry == previousApp.Entry && app.ItemId == previousApp.ItemId);

        if (previousRow is not null && rows.Contains(previousRow))
        {
            SelectedRow = previousRow;
        }
        else if (topIndex >= 0)
        {
            if (_topIndex != topIndex)
                SelectTopItem(topIndex);
        }
        else
        {
            if (TopItems.Count > 0)
            {
                if (_topIndex != 0 || SelectedRow is not null)
                    SelectTopItem(0);
            }
            else
            {
                SelectedRow = rows.FirstOrDefault(row => !row.IsMoreRow) ?? rows.FirstOrDefault();
            }

            _userSelection = false;
        }

        const double borderAndRowSpacing = 2 + 4 + 4;
        double height = borderAndRowSpacing + rows.Sum(row => row.IsMoreRow ? 40 : 56 + (row.ShowGroupHeader ? 32 : 0));
        if (HasSearchActions)
        {
            height += TopRowHeight + TopRowPadding;
        }

        if (rows.Count > 0)
        {
            height += ResultBottomPadding;
        }

        EstimatedListHeight = Math.Clamp(height, 120, 560);
    }

    /// <summary>
    /// 取得或复用一行结果：键相同且命令实例未变时只更新文字，否则新建并加载图标。
    /// Gets or reuses a result row: the same key with the same command instance only updates text; otherwise a new
    /// row is created and its icons are loaded.
    /// </summary>
    private ResultRowViewModel GetOrCreateRow(
        CommandEntry entry,
        CommandResultItem? item,
        bool showGroupHeader,
        int totalCount,
        HashSet<string> usedKeys
    )
    {
        var key = ResultRowViewModel.BuildCacheKey(entry, item);
        usedKeys.Add(key);

        if (_rowCache.TryGetValue(key, out var row) && ReferenceEquals(row.GroupEntry, entry))
        {
            row.Update(item, showGroupHeader, totalCount);
            return row;
        }

        row = item is null
            ? ResultRowViewModel.CreateMore(entry, totalCount)
            : ResultRowViewModel.CreateItem(entry, item, showGroupHeader, _icons);
        _rowCache[key] = row;
        return row;
    }

    /// <summary>
    /// 丢掉本轮没有出现的缓存项，避免行/命令条缓存随时间无界增长。
    /// Drops cache entries that did not appear in this round so the row and strip caches cannot grow without bound.
    /// </summary>
    private static void PruneCache<T>(Dictionary<string, T> cache, HashSet<string> keep)
    {
        List<string>? stale = null;
        foreach (var key in cache.Keys)
        {
            if (!keep.Contains(key))
            {
                (stale ??= []).Add(key);
            }
        }

        if (stale is null)
        {
            return;
        }

        foreach (var key in stale)
        {
            cache.Remove(key);
        }
    }

    private void BuildQuickApps(CommandGroup group)
    {
        var items = group
            .Items.Take(9)
            .Select(item =>
                QuickApps.FirstOrDefault(app =>
                    app.Entry == group.Entry
                    && app.ItemId == item.Id
                    && app.Title == item.Title
                    && app.SourceIcon == item.Icon
                ) ?? new QuickAppItemViewModel(group.Entry, item, _icons)
            )
            .ToList();

        SyncItems(QuickApps, items);
        HasQuickApps = items.Count > 0;
        RebuildTopItems();
    }

    private void RebuildTopItems()
    {
        var items = CommandItems.Cast<TopItemViewModel>().Concat(QuickApps).Take(MaxTopItems).ToArray();
        if (HasTopSelection && (_topIndex >= items.Length || items[_topIndex] != SelectedTopItem))
        {
            ClearTopSelection();
        }

        SyncItems(TopItems, items);
    }

    private static void SyncItems<T>(ObservableCollection<T> target, IReadOnlyList<T> items) where T : class
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (i >= target.Count)
            {
                target.Add(items[i]);
            }
            else if (!ReferenceEquals(target[i], items[i]))
            {
                target[i] = items[i];
            }
        }

        while (target.Count > items.Count)
        {
            target.RemoveAt(target.Count - 1);
        }
    }

    private void UpdateEmptyState(bool hasQuery)
    {
        if (!hasQuery)
        {
            IsEmptyHintVisible = !IsHomeVisible;
            return;
        }

        if (ResultRows.Count > 0 || HasQuickApps)
        {
            IsEmptyHintVisible = false;
            return;
        }

        IsEmptyHintVisible = true;
    }
}

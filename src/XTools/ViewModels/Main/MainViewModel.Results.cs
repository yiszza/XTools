using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using XTools.Contracts;
using XTools.Core.Search;

namespace XTools.ViewModels;

public sealed partial class MainViewModel
{
    private readonly HashSet<string> _expandedGroups = new(StringComparer.Ordinal);
    private const int CollapsedGroupSize = 4;
    private const int MaxTopItems = 9;
    private const int MaxResults = 100;

    private bool _commandsCurrent;
    private bool _resultsCurrent;
    private double _firstCommandScore = double.NegativeInfinity;
    private IReadOnlyList<CommandGroup> _lastGroups = [];

    // Use command instance identity across plugin reloads. Null identifies "more", empty IDs use position.
    private readonly record struct RowKey(CommandEntry Entry, string? Id, int Position);
    private Dictionary<RowKey, ResultRowViewModel> _rowCache = [];
    private Dictionary<RowKey, ResultRowViewModel> _nextRows = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSearchActions))]
    private bool _hasCommandItems;

    [ObservableProperty]
    private bool _isEmptyHintVisible;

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
        // The visible strip is small enough to reuse directly, without indexing hidden commands.
        var items = new CommandStripItemViewModel[Math.Min(commands.Count, MaxTopItems)];
        for (var i = 0; i < items.Length; i++)
        {
            var entry = commands[i].Entry;
            items[i] = CommandItems.FirstOrDefault(item => item.Entry == entry && item.Title == entry.Name)
                ?? new CommandStripItemViewModel(entry, _icons);
        }

        SyncItems(CommandItems, items);
        HasCommandItems = items.Length > 0;
        _firstCommandScore = HasCommandItems ? commands[0].Score : double.NegativeInfinity;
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
        BuildRows(groups, complete: groups.Count == outcome.Groups.Count);
    }

    internal void BuildRows(IReadOnlyList<CommandGroup> groups, bool complete = true)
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

        var rows = new List<ResultRowViewModel>(ResultRows.Count);
        var firstGroupScore = double.NegativeInfinity;
        var total = 0;

        foreach (var group in groups)
        {
            if (total >= MaxResults) break;
            if (ReferenceEquals(group, appGroup) || group.Items.Count == 0)
            {
                continue;
            }

            var expanded = _expandedGroups.Contains(group.Entry.Key);
            if (total == 0) firstGroupScore = group.Score;
            var available = Math.Min(group.Items.Count, MaxResults - total);
            var displayCount = expanded ? available : Math.Min(CollapsedGroupSize, available);

            for (var index = 0; index < displayCount; index++)
            {
                rows.Add(GetOrCreateRow(group.Entry, group.Items[index], index, moreCount: 0));
                total++;
            }

            if (displayCount < available)
            {
                rows.Add(GetOrCreateRow(group.Entry, null, index: 0, moreCount: available - displayCount));
            }
        }

        (_rowCache, _nextRows) = (_nextRows, _rowCache);
        _nextRows.Clear();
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
            SelectBestMatch(firstGroupScore, appGroup);
            _userSelection = false;
        }

        IsEmptyHintVisible = complete && IsSearchResultsVisible && !HasSearchActions && rows.Count == 0;
    }

    private void SelectBestMatch(double firstGroupScore, CommandGroup? apps)
    {
        // Provider item scores are local to their group. Only promote the leading app
        // for an exact name or a prefix of the name, full pinyin or initials.
        const double initialsPrefixScore = 0.85;
        var appScore = HasQuickApps && apps is not null ? apps.Score : double.NegativeInfinity;
        if (HasQuickApps && _lastInput.Text.Length is > 0 and <= SearchService.MaxQueryLength)
        {
            var nameScore = QuickApps[0].MatchName(_lastInput.Text);
            if (nameScore >= initialsPrefixScore) appScore = Math.Max(appScore, nameScore);
        }

        if (TopItems.Count == 0 || firstGroupScore > Math.Max(_firstCommandScore, appScore))
        {
            SelectedRow = ResultRows.FirstOrDefault();
            return;
        }

        var index = appScore > _firstCommandScore ? CommandItems.Count : 0;
        if (_topIndex != index) SelectTopItem(index);
    }

    private ResultRowViewModel GetOrCreateRow(
        CommandEntry entry,
        CommandResultItem? item,
        int index,
        int moreCount
    )
    {
        var id = item is null ? null : item.Id ?? string.Empty;
        var key = new RowKey(entry, id, id == string.Empty ? index : 0);
        if (_rowCache.TryGetValue(key, out var row))
        {
            row.Update(item, index == 0, moreCount, _icons);
        }
        else
        {
            row = item is null
                ? ResultRowViewModel.CreateMore(entry, moreCount)
                : ResultRowViewModel.CreateItem(entry, item, index == 0, _icons);
        }

        _nextRows[key] = row;
        return row;
    }

    private void BuildQuickApps(CommandGroup group)
    {
        var items = new QuickAppItemViewModel[Math.Min(group.Items.Count, MaxTopItems - CommandItems.Count)];
        for (var i = 0; i < items.Length; i++)
        {
            var item = group.Items[i];
            items[i] = QuickApps.FirstOrDefault(app =>
                app.Entry == group.Entry && app.ItemId == item.Id &&
                app.Title == item.Title && app.SourceIcon == item.Icon
            ) ?? new QuickAppItemViewModel(group.Entry, item, _icons);
        }

        foreach (var app in items) app.UpdateTileDetail(items);
        SyncItems(QuickApps, items);
        HasQuickApps = items.Length > 0;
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
}

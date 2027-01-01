using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using XTools.Contracts;
using XTools.Core.Apps;
using XTools.Core.Search;
using XTools.Core.Usage;
using XTools.Localization;
using XTools.Platform;

namespace XTools.ViewModels;

/// <summary>
/// MainViewModel 的首页“最近使用”网格部分。
/// The home page "recent" grid section of MainViewModel.
/// </summary>
public sealed partial class MainViewModel
{
    private int _homeIndex;

    [ObservableProperty]
    private bool _showingOnlyRecentItems;

    internal string SelectionCaption => IsHomeVisible
        ? RecentItems.ElementAtOrDefault(_homeIndex)?.Title ?? string.Empty
        : SelectedTopItem is QuickAppItemViewModel app ? app.AccessibleTitle : SelectedTopItem?.Title ?? string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearchResultsVisible))]
    private bool _isHomeVisible = true;

    /// <summary>
    /// 首页“最近使用”网格入口。
    /// Entries in the home page "recent" grid.
    /// </summary>
    public ObservableCollection<HomeItemViewModel> RecentItems { get; } = [];

    /// <summary>
    /// 首页“最近使用”网格列数。
    /// Number of columns in the home page "recent" grid.
    /// </summary>
    public const int HomeColumns = 3;

    /// <summary>
    /// 搜索结果区是否可见（首页和插件布局都不显示搜索内容）。
    /// Whether the search result area is visible (hidden on the home page and while a plugin layout is open).
    /// </summary>
    public bool IsSearchResultsVisible => !IsHomeVisible && !IsLayoutOpen;

    internal const int QuickAccessItems = 3 * HomeColumns;
    private const int MaxRecentItems = 18;

    private readonly record struct HomeCandidate(
        string Key,
        string Name,
        CommandEntry? Entry,
        string? LaunchPath,
        string? IconPath);

    /// <summary>
    /// 更新首页可见状态：无查询、无输入块且不在布局中时显示首页。
    /// Updates home page visibility: the home page is shown with no query, no input chip and no open layout.
    /// </summary>
    private void UpdateHomeVisibility() =>
        IsHomeVisible = !IsLayoutOpen && !HasQueryText && !HasAnyInputBlock;

    /// <summary>
    /// 重建首页“最近使用”网格。
    /// Rebuilds the home page "recent" grid.
    /// </summary>
    private void RebuildHome()
    {
        if (_idleReleased)
        {
            return;
        }

        var usage = _usage.Snapshot();
        var used = new List<(HomeCandidate Item, UsageSnapshot Usage)>();
        var unused = new List<HomeCandidate>(MaxRecentItems);

        void Add(HomeCandidate candidate)
        {
            if (usage.TryGetValue(candidate.Key, out var stats) && stats.LastUsed.HasValue)
                used.Add((candidate, stats));
            else if (unused.Count < MaxRecentItems)
                unused.Add(candidate);
        }

        foreach (var entry in _plugins.Commands)
        {
            // Web search cannot execute without a query.
            if (entry.ReturnType != CommandReturnType.Results &&
                entry is not { PluginId: "builtin", CommandId: "websearch" })
            {
                Add(new HomeCandidate(entry.Key, entry.Name, entry, null, entry.IconPath));
            }
        }

        var availableCommands = used.Count + unused.Count;
        foreach (var app in _appShortcuts.GetEntries())
        {
            Add(new HomeCandidate(app.Key, app.Name, null, app.Path, app.IconPath));
        }

        used.Sort(static (left, right) =>
        {
            var byTime = Nullable.Compare(right.Usage.LastUsed, left.Usage.LastUsed);
            if (byTime != 0) return byTime;
            var byCount = right.Usage.Count.CompareTo(left.Usage.Count);
            return byCount != 0 ? byCount : string.Compare(left.Item.Name, right.Item.Name, StringComparison.CurrentCulture);
        });

        var pool = used.Take(MaxRecentItems).Select(candidate => candidate.Item).ToList();
        // Use extra rows for known commands and recent items only.
        var capacity = Math.Clamp(availableCommands, QuickAccessItems, MaxRecentItems);
        var slots = Math.Max(0, capacity - pool.Count);
        ShowingOnlyRecentItems = pool.Count > 0 && (slots == 0 || unused.Count == 0);
        pool.AddRange(unused.Take(slots).OrderBy(item => item.Entry is null)
            .ThenBy(item => item.Entry?.Name, StringComparer.CurrentCulture));
        // Preserve an explicit grid choice when a shortcut scan or a usage update reorders the tiles.
        var previous = _homeIndex > 0 ? RecentItems.ElementAtOrDefault(_homeIndex)?.Key : null;
        var selected = previous is null ? 0 : pool.FindIndex(item => item.Key == previous);
        SyncItems(RecentItems, pool.ConvertAll(GetOrCreateHomeItem));
        SetHomeSelected(Math.Max(0, selected));
    }

    private HomeItemViewModel GetOrCreateHomeItem(HomeCandidate candidate)
    {
        foreach (var item in RecentItems)
        {
            if (item.Entry == candidate.Entry && item.Key == candidate.Key && item.Title == candidate.Name &&
                item.LaunchPath == candidate.LaunchPath && item.IconPath == candidate.IconPath)
                return item;
        }

        return candidate.Entry is { } entry
            ? HomeItemViewModel.FromCommand(entry, _icons)
            : HomeItemViewModel.FromApp(
                new AppShortcut(candidate.Key, candidate.Name, candidate.LaunchPath!, candidate.IconPath!),
                _icons);
    }

    private void SetHomeSelected(int index)
    {
        _homeIndex = index;
        for (var i = 0; i < RecentItems.Count; i++)
        {
            RecentItems[i].IsSelected = i == index;
        }
        OnPropertyChanged(nameof(SelectionCaption));
    }

    /// <summary>
    /// 在首页网格中移动键盘选中项。
    /// Moves the keyboard selection in the home page grid.
    /// </summary>
    /// <param name="deltaX">
    /// 水平方向步长。
    /// Horizontal step.
    /// </param>
    /// <param name="deltaY">
    /// 垂直方向步长（按行）。
    /// Vertical step (in rows).
    /// </param>
    public void MoveHomeSelection(int deltaX, int deltaY)
    {
        if (!IsHomeVisible || RecentItems.Count == 0)
        {
            return;
        }

        if (deltaY < 0 && _homeIndex < HomeColumns ||
            deltaY > 0 && (_homeIndex / HomeColumns + 1) * HomeColumns >= RecentItems.Count)
            return;

        var target = Math.Clamp(
            _homeIndex + deltaX + (deltaY * HomeColumns),
            0,
            RecentItems.Count - 1);
        SetHomeSelected(target);
    }

    /// <summary>
    /// 激活首页当前选中项。
    /// Activates the current home page selection.
    /// </summary>
    /// <returns>
    /// 表示激活完成的任务。
    /// A task that represents the activation.
    /// </returns>
    public Task ActivateHomeSelectionAsync() =>
        IsHomeVisible && RecentItems.Count > 0
            ? ActivateHomeItemAsync(RecentItems[Math.Clamp(_homeIndex, 0, RecentItems.Count - 1)])
            : Task.CompletedTask;

    /// <summary>
    /// 激活首页的一项：应用直接启动，命令按 action / ui 处理。
    /// Activates a home page entry: apps launch directly; commands are handled as action or UI.
    /// </summary>
    /// <param name="item">
    /// 首页入口。
    /// Home page entry.
    /// </param>
    /// <returns>
    /// 表示激活完成的任务。
    /// A task that represents the activation.
    /// </returns>
    public async Task ActivateHomeItemAsync(HomeItemViewModel item)
    {
        if (!TryBeginActivation())
        {
            return;
        }

        if (item.LaunchPath is { } path)
        {
            try
            {
                if (AppsFolder.IsLaunchPath(path))
                {
                    AppsFolder.Launch(path);
                }
                else
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path)
                    {
                        UseShellExecute = true,
                    });
                }
            }
            catch (Exception)
            {
                Actions?.ShowToast(new(string.Format(Strings.toast_app_launch_failed.CurrentValue, item.Title), ToastSeverity.Error));
                return;
            }

            _usage.Record(item.Key);
            if (Actions is { } actions)
            {
                await actions.ApplyActionAsync(new CommandAction.Hide()).ConfigureAwait(true);
            }

            return;
        }

        if (item.Entry is { } entry)
        {
            await ActivateEntryAsync(entry).ConfigureAwait(true);
        }
    }
}

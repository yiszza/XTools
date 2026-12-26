using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using XTools.Contracts;
using XTools.Core.Apps;
using XTools.Core.Search;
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
    [NotifyPropertyChangedFor(nameof(IsSearchResultsVisible))]
    private bool _isHomeVisible = true;

    [ObservableProperty]
    private double _homeContentHeight = 220;

    /// <summary>
    /// 首页“最近使用”网格入口。
    /// Entries in the home page "recent" grid.
    /// </summary>
    public ObservableCollection<HomeItemViewModel> RecentItems { get; } = [];

    /// <summary>
    /// 首页“最近使用”网格列数。
    /// Number of columns in the home page "recent" grid.
    /// </summary>
    public const int HomeColumns = 9;

    /// <summary>
    /// 搜索结果区是否可见（首页和插件布局都不显示搜索内容）。
    /// Whether the search result area is visible (hidden on the home page and while a plugin layout is open).
    /// </summary>
    public bool IsSearchResultsVisible => !IsHomeVisible && !IsLayoutOpen;

    private const int MaxRecentItems = 2 * HomeColumns;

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

        var candidates = new List<HomeCandidate>();
        foreach (var entry in _plugins.Commands)
        {
            if (entry.ReturnType != CommandReturnType.Results)
            {
                candidates.Add(new HomeCandidate(entry.Key, entry.Name, entry, null, entry.IconPath));
            }
        }

        foreach (var app in _appShortcuts.GetEntries())
        {
            candidates.Add(new HomeCandidate(app.Key, app.Name, null, app.Path, app.IconPath));
        }

        var used = new List<HomeCandidate>();
        var unused = new List<HomeCandidate>();
        foreach (var candidate in candidates)
        {
            (_usage.GetLastUsed(candidate.Key) is not null ? used : unused).Add(candidate);
        }

        used.Sort(CompareHomeCandidates);
        var pool = used.Take(MaxRecentItems).ToList();
        pool.AddRange(unused.Take(MaxRecentItems - pool.Count).OrderBy(item => item.Name, StringComparer.CurrentCulture));
        Replace(RecentItems, pool.Select(CreateHomeItem).ToList());

        _homeIndex = Math.Clamp(_homeIndex, 0, Math.Max(0, RecentItems.Count - 1));
        SetHomeSelected(_homeIndex);

        // 两行网格的实测高度：上下内边距 18 + 标题 19 + 间距 8 + 两行图标 172 + 余量 19。
        // 少给十几像素会让 ScrollViewer 常驻滚动条，滚动条又挤掉一列，最终多出一行并裁掉标签。
        // Measured two-row height: 18 padding + 19 header + 8 spacing + 172 for two icon rows + 19 slack.
        // A few pixels short makes the scrollbar permanent, which steals a column, adds a row, and clips the labels.
        HomeContentHeight = 236;
    }

    private int CompareHomeCandidates(HomeCandidate left, HomeCandidate right)
    {
        var lastLeft = _usage.GetLastUsed(left.Key);
        var lastRight = _usage.GetLastUsed(right.Key);
        if (lastLeft.HasValue != lastRight.HasValue)
        {
            return lastLeft.HasValue ? -1 : 1;
        }

        if (lastLeft.HasValue)
        {
            var byTime = lastRight!.Value.CompareTo(lastLeft.Value);
            if (byTime != 0)
            {
                return byTime;
            }
        }

        var byCount = _usage.GetCount(right.Key).CompareTo(_usage.GetCount(left.Key));
        return byCount != 0
            ? byCount
            : string.Compare(left.Name, right.Name, StringComparison.CurrentCulture);
    }

    private HomeItemViewModel CreateHomeItem(HomeCandidate candidate) =>
        candidate.Entry is { } entry
            ? HomeItemViewModel.FromCommand(entry, _icons)
            : HomeItemViewModel.FromApp(
                new AppShortcut(
                    candidate.Key,
                    candidate.Name,
                    candidate.LaunchPath!,
                    candidate.IconPath ?? candidate.LaunchPath!),
                _icons);

    private void SetHomeSelected(int index)
    {
        _homeIndex = index;
        for (var i = 0; i < RecentItems.Count; i++)
        {
            RecentItems[i].IsSelected = i == index;
        }
    }

    /// <summary>
    /// 把首页某个入口设为键盘选中项。
    /// Sets a home page entry as the keyboard selection.
    /// </summary>
    /// <param name="item">
    /// 首页入口。
    /// Home page entry.
    /// </param>
    public void SelectHomeItem(HomeItemViewModel item)
    {
        var index = RecentItems.IndexOf(item);
        if (index >= 0)
        {
            SetHomeSelected(index);
        }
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
                Actions?.ShowToast(string.Format(Strings.toast_app_launch_failed.CurrentValue, item.Title));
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

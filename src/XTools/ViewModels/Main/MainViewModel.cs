using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using XTools.Contracts;
using XTools.Core.Plugins;
using XTools.Core.Search;
using XTools.Core.Settings;
using XTools.Core.Usage;
using XTools.Localization;
using XTools.Platform;

namespace XTools.ViewModels;

/// <summary>
/// 主窗口视图模型：输入、命令条、结果列表与激活流程。
/// Main window view model: input, command strip, result list and activation flow.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    private static string DefaultPlaceholder => Strings.search_placeholder.CurrentValue;

    private readonly PluginManager _plugins;
    private readonly SearchService _search;
    private readonly UsageTracker _usage;
    private readonly IconService _icons;
    private readonly SettingsService _settings;
    private readonly AppShortcutIndex _appShortcuts;
    private readonly IUiDispatcher _dispatcher;
    private readonly DispatcherTimer _debounceTimer;
    private readonly SearchCoordinator _queries;
    private string _defaultPlaceholder = DefaultPlaceholder;
    private bool _idleReleased;
    private LauncherInput _lastInput = LauncherInput.FromText(string.Empty);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasQueryText))]
    private string _queryText = string.Empty;

    [ObservableProperty]
    private string _placeholderText = DefaultPlaceholder;

    /// <summary>
    /// 创建主视图模型。
    /// Creates the main view model.
    /// </summary>
    /// <param name="plugins">
    /// 扩展管理器。
    /// Plugin manager.
    /// </param>
    /// <param name="search">
    /// 搜索服务。
    /// Search service.
    /// </param>
    /// <param name="usage">
    /// 使用次数统计。
    /// Usage count tracker.
    /// </param>
    /// <param name="icons">
    /// 图标服务。
    /// Icon service.
    /// </param>
    /// <param name="settings">
    /// 设置服务。
    /// Settings service.
    /// </param>
    /// <param name="appShortcuts">
    /// 首页应用快捷方式索引。
    /// Home page app shortcut index.
    /// </param>
    /// <param name="dispatcher">
    /// UI 调度器。
    /// UI dispatcher.
    /// </param>
    public MainViewModel(
        PluginManager plugins,
        SearchService search,
        UsageTracker usage,
        IconService icons,
        SettingsService settings,
        AppShortcutIndex appShortcuts,
        IUiDispatcher dispatcher
    )
    {
        _plugins = plugins;
        _search = search;
        _usage = usage;
        _icons = icons;
        _settings = settings;
        _appShortcuts = appShortcuts;
        _dispatcher = dispatcher;
        _queries = new SearchCoordinator(dispatcher,
            (entry, input, token) => plugins.QueryAsync(entry, input, dispatcher, token));
        _appShortcuts.Changed += OnAppShortcutsChanged;
        _settings.Changed += OnSettingsChanged;
        _defaultPlaceholder = ResolvePlaceholder(_settings.Snapshot());
        PlaceholderText = _defaultPlaceholder;

        _debounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        _debounceTimer.Tick += (_, _) =>
        {
            _debounceTimer.Stop();
            _ = RefreshAsync();
        };
    }

    /// <summary>
    /// 窗口动作回调。
    /// Callback for window actions.
    /// </summary>
    public IWindowActions? Actions { get; set; }

    /// <summary>
    /// 搜索框是否有文本。
    /// Whether the search box has text.
    /// </summary>
    public bool HasQueryText => !string.IsNullOrEmpty(QueryText);

    /// <summary>
    /// 首次刷新。
    /// Performs the initial refresh.
    /// </summary>
    /// <returns>
    /// 表示刷新完成的任务。
    /// A task that represents the refresh.
    /// </returns>
    public Task InitializeAsync() => RefreshAsync();

    /// <summary>
    /// 窗口隐藏到托盘后释放可重建的界面集合与图标缓存，降低常驻托管堆。
    /// 查询文本与输入块保留在内部状态，显示窗口时由 <see cref="RestoreIdleResources"/> 重建。
    /// Releases rebuildable UI collections and the icon cache when the window hides to the tray, reducing the resident managed heap.
    /// Query text and input chips stay in internal state and are rebuilt by <see cref="RestoreIdleResources"/> when the window reappears.
    /// </summary>
    public void ReleaseIdleResources()
    {
        if (IsLayoutOpen || _idleReleased)
        {
            return;
        }

        _idleReleased = true;
        InvalidateSearch();
        Replace(RecentItems, []);
        Replace(ResultRows, []);
        Replace(QuickApps, []);
        Replace(CommandItems, []);
        Replace(TopItems, []);
        Replace(InputChips, []);
        Replace(SearchChips, []);
        HasCommandItems = false;
        HasQuickApps = false;
        HasInputItems = false;
        _lastGroups = [];
        _expandedGroups.Clear();
        _rowCache.Clear();
        _stripCache.Clear();
        _homeIndex = 0;
        _icons.Trim();
    }

    /// <summary>
    /// 窗口重新显示时重建被释放的界面集合。
    /// Rebuilds the UI collections released when the window was hidden.
    /// </summary>
    public void RestoreIdleResources()
    {
        if (!_idleReleased)
        {
            return;
        }

        _idleReleased = false;
        _icons.Resume();
        if (IsLayoutOpen)
        {
            return;
        }

        if (HasAnyInputBlock)
        {
            RebuildChips();
        }

        if (HasQueryText || HasAnyInputBlock)
        {
            _ = RefreshAsync();
        }
        else
        {
            RebuildHome();
        }
    }

    private void OnAppShortcutsChanged(object? sender, EventArgs e) =>
        _dispatcher.Post(() =>
        {
            if (IsHomeVisible)
            {
                RebuildHome();
            }
        });

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        var placeholder = ResolvePlaceholder(_settings.Snapshot());
        if (string.Equals(placeholder, _defaultPlaceholder, StringComparison.Ordinal))
        {
            return;
        }

        _defaultPlaceholder = placeholder;
        if (ActiveLayout is null)
        {
            PlaceholderText = placeholder;
        }
    }

    private static string ResolvePlaceholder(AppSettings settings) =>
        string.IsNullOrWhiteSpace(settings.SearchPlaceholder)
            ? DefaultPlaceholder
            : settings.SearchPlaceholder.Trim();

    /// <summary>
    /// 强调色变化后刷新首页、顶部项与结果列表的选中背景。
    /// Refreshes selection brushes for home entries, top items, and result rows after the accent color changes.
    /// </summary>
    public void RefreshAccent()
    {
        foreach (var item in RecentItems)
        {
            item.RefreshSelectionBrush();
        }

        foreach (var item in TopItems)
        {
            item.RefreshSelectionBrush();
        }

        foreach (var row in ResultRows)
        {
            row.RefreshSelectionBrush();
        }
    }

    private void InvalidateSearch()
    {
        _commandsCurrent = _resultsCurrent = false;
        _userSelection = false;
        ClearTopSelection();
        SelectedRow = null;
        _queries.Cancel();
        _debounceTimer.Stop();
    }

    partial void OnQueryTextChanged(string value)
    {
        _expandedGroups.Clear();
        UpdateHomeVisibility();
        if (_suppressTextChange)
        {
            return;
        }

        if (IsLayoutOpen)
        {
            ForwardTextToLayout(value);
            return;
        }

        InvalidateSearch();
        _debounceTimer.Start();
    }

    /// <summary>
    /// 根据当前文本与输入块重新查询。
    /// Re-runs the query using the current text and input chips.
    /// </summary>
    /// <returns>
    /// 表示查询完成的任务。
    /// A task that represents the query.
    /// </returns>
    public Task RefreshAsync() => RefreshAsync(null);

    private async Task RefreshAsync(CommandEntry? target)
    {
        if (_idleReleased)
        {
            return;
        }

        UpdateHomeVisibility();
        if (IsLayoutOpen)
        {
            return;
        }

        _debounceTimer.Stop();
        var token = _queries.BeginQuery();

        var query = QueryText;
        var pathText = query.Length == 0 && _chipText is not null && !MultilineText.IsMultiline(_chipText)
            ? _chipText
            : query;
        var candidate = pathText.Trim().Trim('"');
        if (_inspectFiles || (_inputItems.Count == 0 && SearchImages.IsCandidate(candidate)))
        {
            var original = BuildInput();
            var normalized = await Task.Run(() => SearchImages.Convert(original, candidate, token))
                .ConfigureAwait(true);
            if (token.IsCancellationRequested || IsLayoutOpen || query != QueryText || _idleReleased)
            {
                return;
            }

            if (normalized is not null)
            {
                ApplyInput(normalized);
            }

            _inspectFiles = false;
        }

        var input = BuildInput();
        SearchOutcome outcome;
        try
        {
            outcome = target is null
                ? await _search.SearchAsync(input, _plugins.Commands, token).ConfigureAwait(true)
                : new SearchOutcome { HasQuery = true, Groups = [new CommandGroup { Entry = target, Score = 0 }] };
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }

        if (token.IsCancellationRequested || IsLayoutOpen || _idleReleased)
            return;

        BuildCommandStrip(outcome.Commands);
        await _queries.QueryGroupsAsync(outcome.Groups, input, token,
            groups => PublishResults(input, outcome, groups)).ConfigureAwait(true);

        if (!token.IsCancellationRequested && IsHomeVisible)
        {
            RebuildHome();
        }
    }

    /// <summary>
    /// 语言切换后刷新由代码拼接的主界面文字。
    /// Refreshes main-window text composed in code after a language switch.
    /// </summary>
    public void RefreshLocalization()
    {
        _defaultPlaceholder = DefaultPlaceholder;
        if (ActiveLayout is null)
        {
            PlaceholderText = ResolvePlaceholder(_settings.Snapshot());
        }

        UpdateEmptyState(HasQueryText);
        RebuildHome();
    }

    /// <returns>
    /// 命令名称与结果分组名称。
    /// Command names and result group names.
    /// </returns>
    public async Task<(IReadOnlyList<string> Commands, IReadOnlyList<string> Groups)> DiagnosticSearchAsync(
        string text
    )
    {
        var outcome = await _search.SearchAsync(LauncherInput.FromText(text), _plugins.Commands).ConfigureAwait(true);
        return (
            outcome.Commands.Select(item => item.Entry.Name).ToList(),
            outcome.Groups.Select(group => group.Entry.Name).ToList()
        );
    }

    private static void Replace<T>(ObservableCollection<T> target, IReadOnlyList<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }
}

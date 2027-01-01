using CommunityToolkit.Mvvm.ComponentModel;
using XTools.Contracts;
using XTools.Core.Search;

namespace XTools.ViewModels;

public sealed partial class MainViewModel
{
    private string _savedText = string.Empty;
    private LayoutChipViewModel? _activeLayoutChip;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearchResultsVisible))]
    private bool _isLayoutOpen;

    [ObservableProperty]
    private bool _isSearchReadOnly;

    /// <summary>
    /// 当前布局；没有布局时为 <see langword="null"/>。
    /// Current layout; <see langword="null"/> when no layout is active.
    /// </summary>
    public ILayout? ActiveLayout { get; private set; }

    /// <summary>
    /// 当前布局对应的命令。
    /// Command associated with the current layout.
    /// </summary>
    public CommandEntry? ActiveEntry { get; private set; }

    partial void OnIsLayoutOpenChanged(bool value) => UpdateHomeVisibility();

    /// <summary>
    /// 进入布局状态。
    /// Enters layout mode.
    /// </summary>
    /// <param name="entry">
    /// 命令。
    /// Command.
    /// </param>
    /// <param name="layout">
    /// 布局。
    /// Layout.
    /// </param>
    public void BeginLayout(CommandEntry entry, ILayout layout)
    {
        InvalidateSearch();
        _savedText = QueryText;
        ActiveLayout = layout;
        ActiveEntry = entry;
        _activeLayoutChip = new LayoutChipViewModel(entry, _icons);
        RebuildSearchChips();
        IsLayoutOpen = true;
        IsSearchReadOnly = layout.SearchBoxPlaceholder is null;
        PlaceholderText = layout.SearchBoxPlaceholder ?? string.Empty;

        _suppressTextChange = true;
        QueryText = string.Empty;
        _suppressTextChange = false;

        if (layout.SearchBoxPlaceholder is not null)
        {
            ForwardTextToLayout(string.Empty);
        }

        _usage.Record(entry.Key);
    }

    /// <summary>
    /// 退出布局状态。
    /// Exits layout mode.
    /// </summary>
    /// <param name="restoreText">
    /// 是否恢复进入布局前的文本。
    /// Whether to restore the text from before entering the layout.
    /// </param>
    /// <param name="refresh">
    /// 是否立即重新查询。
    /// Whether to refresh immediately.
    /// </param>
    public void EndLayout(bool restoreText, bool refresh = true)
    {
        ActiveLayout = null;
        ActiveEntry = null;
        _activeLayoutChip = null;
        if (!restoreText && HasQueryText && HasAnyInputBlock) DropChip();
        else RebuildSearchChips();
        IsLayoutOpen = false;
        IsSearchReadOnly = false;
        PlaceholderText = _defaultPlaceholder;

        if (restoreText)
        {
            _suppressTextChange = true;
            QueryText = _savedText;
            _suppressTextChange = false;
        }

        if (refresh)
        {
            _ = RefreshAsync();
        }
        else if (IsHomeVisible)
        {
            RebuildHome();
        }
    }

    /// <summary>
    /// 把搜索框文本转发给当前布局。
    /// Forwards search box text to the current layout.
    /// </summary>
    /// <param name="text">
    /// 文本。
    /// Text.
    /// </param>
    private void ForwardTextToLayout(string text)
    {
        if (ActiveLayout is null)
        {
            return;
        }

        try
        {
            ActiveLayout.OnSearchTextChanged(text.Trim());
        }
        catch (Exception)
        {
            if (ActiveEntry is { } entry)
            {
                ShowPluginError(entry);
            }
        }
    }
}

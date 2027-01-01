using XTools.Contracts;
using XTools.Platform;

namespace XTools.ViewModels;

public sealed partial class MainViewModel
{
    // Exactly one source feeds a command: the editable query or a single collapsed input.
    private LauncherInput? _chipInput;
    private bool _inspectFile;
    private bool _suppressTextChange;
    private long _pasteVersion;

    public bool HasInputItems => InputChips.Count > 0;
    private bool HasAnyInputBlock => _chipInput is not null;

    /// <summary>当前输入块，最多一个。 The current input chip, if any.</summary>
    public IReadOnlyList<InputChipViewModel> InputChips { get; private set; } = [];

    /// <summary>插件打开时只显示命令名。 A plugin panel shows only its command chip.</summary>
    public IReadOnlyList<SearchChipViewModel> SearchChips { get; private set; } = [];

    internal async Task PasteAsync(IPasteSource source, Func<bool> stillVisible, bool mediaOnly = false)
    {
        if (IsLayoutOpen) return;
        var version = ++_pasteVersion;
        var input = await source.TryCreateInputAsync().ConfigureAwait(true);
        if (input is null || version != _pasteVersion || !stillVisible() || (mediaOnly && input.IsTextOnly))
            return;

        await AddPastedInputAsync(input).ConfigureAwait(true);
    }

    /// <summary>新粘贴替换当前输入。 A paste replaces the current input.</summary>
    public Task AddPastedInputAsync(LauncherInput input)
    {
        if (IsLayoutOpen) return Task.CompletedTask;
        if (!input.IsTextOnly)
        {
            // The plugin contract can represent batches. The launcher accepts only the first usable item.
            var item = input.Items.FirstOrDefault(item => item is ImageItem or FileItem { IsDirectory: false });
            if (item is null) return Task.CompletedTask;
            input = LauncherInput.FromItems(string.Empty, [item]);
        }

        InvalidateSearch();
        ApplyInput(input);
        return RefreshAsync();
    }

    public bool RemoveLastInput()
    {
        if (IsLayoutOpen || !HasAnyInputBlock) return false;
        ClearAll();
        return true;
    }

    public void ClearAll()
    {
        InvalidateSearch();
        ApplyInput(LauncherInput.FromText(string.Empty));
        _ = RefreshAsync();
    }

    internal void RestoreSearchText(string previous)
    {
        if (!IsLayoutOpen && !HasQueryText && !HasAnyInputBlock && !string.IsNullOrWhiteSpace(previous))
            QueryText = previous;
    }

    private void ApplyInput(LauncherInput input)
    {
        _expandedGroups.Clear();
        _chipInput = !input.IsTextOnly || MultilineText.IsMultiline(input.Text) ? input : null;
        _inspectFile = input.Items is [FileItem];
        _suppressTextChange = true;
        QueryText = _chipInput is null ? input.Text : string.Empty;
        _suppressTextChange = false;
        RebuildChips();
    }

    private void DropChip()
    {
        _chipInput = null;
        _inspectFile = false;
        RebuildChips();
    }

    internal void CollapseQueryToChip()
    {
        if (IsLayoutOpen || !HasQueryText) return;
        _chipInput = LauncherInput.FromPastedText(QueryText);
        QueryText = string.Empty;
        RebuildChips();
    }

    private void RebuildChips()
    {
        SetInputChip(_chipInput switch
        {
            { Items: [var item] } => new InputChipViewModel(item, _icons),
            { } text => new InputChipViewModel(text.Text),
            null => null,
        });
        UpdateHomeVisibility();
    }

    private void SetInputChip(InputChipViewModel? chip)
    {
        InputChips = chip is null ? [] : [chip];
        OnPropertyChanged(nameof(InputChips));
        OnPropertyChanged(nameof(HasInputItems));
        RebuildSearchChips();
    }

    private void RebuildSearchChips()
    {
        SearchChips = _activeLayoutChip is null ? InputChips : [_activeLayoutChip];
        OnPropertyChanged(nameof(SearchChips));
    }

    private LauncherInput BuildInput() => _chipInput ?? LauncherInput.FromText(QueryText);
}

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using XTools.Contracts;
using XTools.Platform;

namespace XTools.ViewModels;

public sealed partial class MainViewModel
{
    private readonly List<InputItem> _inputItems = [];
    private string? _chipText;
    private bool _inspectFiles;
    private bool _suppressTextChange;

    [ObservableProperty]
    private bool _hasInputItems;

    /// <summary>
    /// 输入块。
    /// Input chips.
    /// </summary>
    public ObservableCollection<InputChipViewModel> InputChips { get; } = [];

    /// <summary>
    /// 搜索框实际显示的块：布局命令块在前，文本/图片/文件块在后。
    /// Chips actually shown in the search box: the layout command chip first, then the text/image/file chips.
    /// </summary>
    public ObservableCollection<SearchChipViewModel> SearchChips { get; } = [];

    /// <summary>
    /// 添加从剪贴板粘贴的输入。
    /// Adds input pasted from the clipboard.
    /// </summary>
    /// <param name="input">
    /// 输入。
    /// Input.
    /// </param>
    /// <returns>
    /// 表示刷新完成的任务。
    /// A task that represents the refresh.
    /// </returns>
    public async Task AddPastedInputAsync(LauncherInput input)
    {
        if (input.Items.Count > 0 && input.Items.All(item => item is FileItem { IsDirectory: true }))
        {
            return;
        }

        InvalidateSearch();
        ApplyInput(input);
        await RefreshAsync().ConfigureAwait(true);
    }

    /// <summary>
    /// 是否存在任何输入块（文本或图片/文件）。
    /// Whether any input chip is present (multi-line text or image/file).
    /// </summary>
    private bool HasAnyInputBlock => _chipText is not null || _inputItems.Count > 0;

    /// <summary>
    /// 移除最后一个输入块。
    /// Removes the last input chip.
    /// </summary>
    /// <returns>
    /// 确实移除了输入块时为 <see langword="true"/>。
    /// <see langword="true"/> if an input chip was actually removed.
    /// </returns>
    public bool RemoveLastInput()
    {
        if (_inputItems.Count > 0)
        {
            _inputItems.RemoveAt(_inputItems.Count - 1);
        }
        else if (_chipText is not null)
        {
            _chipText = null;
        }
        else
        {
            return false;
        }

        InvalidateSearch();
        _inspectFiles = _inputItems.Any(item => item is FileItem);
        RebuildChips();
        _ = RefreshAsync();
        return true;
    }

    /// <summary>
    /// 清空文本与输入块。
    /// Clears the text and input chips.
    /// </summary>
    public void ClearAll()
    {
        InvalidateSearch();
        _chipText = null;
        _inputItems.Clear();
        _inspectFiles = false;
        RebuildChips();

        _suppressTextChange = true;
        QueryText = string.Empty;
        _suppressTextChange = false;
        _ = RefreshAsync();
    }

    internal void RestoreSearchText(string previous)
    {
        if (!IsLayoutOpen && !HasQueryText && !HasAnyInputBlock && !string.IsNullOrWhiteSpace(previous))
            QueryText = previous;
    }

    private void ApplyInput(LauncherInput input)
    {
        _inputItems.Clear();
        var imageAccepted = false;
        foreach (var item in input.Items)
        {
            if (item is ImageItem)
            {
                // 图片输入只接受一张：后续图片直接忽略，非图片文件仍保留。
                // Accept only one image input: extra images are ignored while non-image files are kept.
                if (imageAccepted)
                {
                    continue;
                }

                imageAccepted = true;
                _inputItems.Add(item);
            }
            else if (item is FileItem { IsDirectory: false })
            {
                _inputItems.Add(item);
            }
        }

        _inspectFiles = _inputItems.Any(item => item is FileItem);

        // 文本不塞进单行搜索框，而是保存为独立输入块；单行文本仍走搜索框。
        // Multi-line text becomes its own chip instead of being squeezed into the single-line box; single-line text stays in the box.
        _chipText = MultilineText.IsMultiline(input.Text) ? input.Text : null;

        _suppressTextChange = true;
        QueryText = _chipText is null ? input.Text : string.Empty;
        _suppressTextChange = false;

        RebuildChips();
    }

    internal void CollapseQueryToChip()
    {
        if (IsLayoutOpen || string.IsNullOrEmpty(QueryText))
        {
            return;
        }

        _chipText = CombinedText();
        QueryText = string.Empty;
        RebuildChips();
    }

    private void RebuildChips()
    {
        InputChips.Clear();
        if (_chipText is not null)
        {
            InputChips.Add(new InputChipViewModel(_chipText));
        }

        foreach (var item in _inputItems)
        {
            InputChips.Add(new InputChipViewModel(item, _icons));
        }

        HasInputItems = InputChips.Count > 0;
        RebuildSearchChips();
        UpdateHomeVisibility();
    }

    private void RebuildSearchChips()
    {
        SearchChips.Clear();
        if (_activeLayoutChip is not null)
        {
            SearchChips.Add(_activeLayoutChip);
        }

        foreach (var chip in InputChips)
        {
            SearchChips.Add(chip);
        }
    }

    private string CombinedText()
    {
        if (_chipText is null || string.IsNullOrEmpty(QueryText))
        {
            return _chipText ?? QueryText;
        }

        return MultilineText.IsMultiline(_chipText)
            ? _chipText + "\n" + QueryText
            : _chipText + QueryText;
    }

    private LauncherInput BuildInput()
    {
        var text = CombinedText();
        if (MultilineText.IsMultiline(_chipText))
            return LauncherInput.FromPastedText(text, _inputItems);

        if (_inputItems.Count == 0)
        {
            return LauncherInput.FromText(text);
        }

        return LauncherInput.FromItems(text, _inputItems);
    }
}

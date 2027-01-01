using CommunityToolkit.Mvvm.ComponentModel;

namespace XTools.ViewModels;

public sealed partial class MainViewModel
{
    private int _topIndex = -1;
    private bool _userSelection;

    [ObservableProperty]
    private ResultRowViewModel? _selectedRow;

    /// <summary>
    /// 顶部行是否有选中项。
    /// Whether the top row has a selection.
    /// </summary>
    public bool HasTopSelection => _topIndex >= 0 && _topIndex < TopItems.Count;

    /// <summary>
    /// 当前选中的顶部项。
    /// Currently selected top item.
    /// </summary>
    public TopItemViewModel? SelectedTopItem =>
        HasTopSelection ? TopItems[_topIndex] : null;

    /// <summary>
    /// 清空顶部行选中状态。
    /// Clears the selection in the top row.
    /// </summary>
    public void ClearTopSelection()
    {
        if (SelectedTopItem is { } previous)
        {
            previous.IsSelected = false;
        }

        _topIndex = -1;
        OnPropertyChanged(nameof(SelectionCaption));
    }

    /// <summary>
    /// 选中顶部行的指定项，同时清除结果列表的选中状态。
    /// Selects a top item and clears the result list selection.
    /// </summary>
    public void SelectTopItem(int index)
    {
        ClearTopSelection();
        if (index < 0 || index >= TopItems.Count)
        {
            return;
        }

        SelectedRow = null;
        _userSelection = true;
        _topIndex = index;
        TopItems[index].IsSelected = true;
        OnPropertyChanged(nameof(SelectionCaption));
    }

    /// <summary>
    /// 在顶部命令条与应用行之间移动选中项。
    /// Moves the selection across the top command strip and app row.
    /// </summary>
    /// <param name="delta">
    /// 移动方向。
    /// Movement direction.
    /// </param>
    public void MoveTopSelection(int delta)
    {
        if (TopItems.Count == 0)
        {
            return;
        }

        var current = HasTopSelection ? _topIndex : -1;
        SelectTopItem(Math.Clamp(current < 0 ? 0 : current + delta, 0, TopItems.Count - 1));
    }

    partial void OnSelectedRowChanged(ResultRowViewModel? oldValue, ResultRowViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsSelected = false;
        }

        if (newValue is not null)
        {
            ClearTopSelection();
            _userSelection = true;
            newValue.IsSelected = true;
        }
    }

    /// <summary>
    /// 在结果列表中移动选中项。
    /// Moves the selection in the result list.
    /// </summary>
    /// <param name="delta">
    /// 移动步长。
    /// Movement step.
    /// </param>
    public void MoveSelection(int delta)
    {
        if (ResultRows.Count == 0)
        {
            return;
        }

        var index = SelectedRow is null ? -1 : ResultRows.IndexOf(SelectedRow);
        index = Math.Clamp(index + delta, 0, ResultRows.Count - 1);
        _userSelection = true;
        SelectedRow = ResultRows[index];
    }

    /// <summary>
    /// 选中第一个结果。
    /// Selects the first result.
    /// </summary>
    public void SelectFirstResult()
    {
        if (ResultRows.Count > 0)
        {
            ClearTopSelection();
            _userSelection = true;
            SelectedRow = ResultRows[0];
        }
    }
}

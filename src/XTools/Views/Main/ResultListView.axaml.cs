using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using XTools.ViewModels;

namespace XTools.Views.Main;

/// <summary>
/// 结果列表：按命令分组的结果行与“显示更多”。
/// The result list: result rows grouped by command, plus "show more".
/// </summary>
public partial class ResultListView : UserControl
{
    /// <summary>
    /// 创建结果列表。
    /// Creates the result list.
    /// </summary>
    public ResultListView() => InitializeComponent();

    /// <summary>
    /// 把选中项滚动到可见区域。
    /// Brings the selected item into view.
    /// </summary>
    public void ScrollToSelected()
    {
        if (DataContext is MainViewModel { SelectedRow: { } row })
        {
            BringIntoView(row);
        }
    }

    private void BringIntoView(ResultRowViewModel row)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (List.ContainerFromItem(row) is Control container)
            {
                container.BringIntoView();
            }
        });
    }

    private async void OnRowTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Control { DataContext: ResultRowViewModel row } || DataContext is not MainViewModel viewModel)
        {
            return;
        }

        viewModel.SelectedRow = row;
        await viewModel.ActivateRowAsync(row);
    }

    private void OnRowPointerEntered(object? sender, PointerEventArgs e)
    {
        if (sender is Control { DataContext: ResultRowViewModel row })
        {
            row.IsHovered = true;
        }
    }

    private void OnRowPointerExited(object? sender, PointerEventArgs e)
    {
        if (sender is Control { DataContext: ResultRowViewModel row })
        {
            row.IsHovered = false;
        }
    }
}

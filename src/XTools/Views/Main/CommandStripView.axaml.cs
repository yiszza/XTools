using Avalonia.Controls;
using Avalonia.Input;
using XTools.ViewModels;

namespace XTools.Views.Main;

/// <summary>
/// 单行命令和应用快捷入口。
/// Single row of commands and app shortcuts.
/// </summary>
public partial class CommandStripView : UserControl
{
    /// <summary>
    /// 创建顶部命令/应用行。
    /// Creates the top command and app strip.
    /// </summary>
    public CommandStripView() => InitializeComponent();

    /// <summary>
    /// 把选中项滚动到可见区域。
    /// Brings the selected item into view.
    /// </summary>
    /// <param name="item">
    /// 选中项。
    /// The selected item.
    /// </param>
    public void BringSelectedIntoView(TopItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        if (List.ContainerFromItem(item) is Control container)
        {
            container.BringIntoView();
        }
    }

    private async void OnItemTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Control { DataContext: TopItemViewModel item } ||
            DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var index = viewModel.TopItems.IndexOf(item);
        if (index >= 0)
        {
            viewModel.SelectTopItem(index);
        }

        await viewModel.ActivateTopSelectionAsync();
    }

    private void OnItemPointerEntered(object? sender, PointerEventArgs e)
    {
        if (sender is Control { DataContext: TopItemViewModel item })
        {
            item.IsHovered = true;
        }
    }

    private void OnItemPointerExited(object? sender, PointerEventArgs e)
    {
        if (sender is Control { DataContext: TopItemViewModel item })
        {
            item.IsHovered = false;
        }
    }
}

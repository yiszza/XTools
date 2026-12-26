using Avalonia.Controls;
using Avalonia.Input;
using XTools.ViewModels;

namespace XTools.Views.Main;

/// <summary>
/// 首页：“最近使用”图标网格。
/// The home page: the "recently used" icon grid.
/// </summary>
public partial class HomePageView : UserControl
{
    /// <summary>
    /// 创建首页视图。
    /// Creates the home page view.
    /// </summary>
    public HomePageView() => InitializeComponent();

    private async void OnItemTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: HomeItemViewModel item } &&
            DataContext is MainViewModel viewModel)
        {
            viewModel.SelectHomeItem(item);
            await viewModel.ActivateHomeItemAsync(item);
        }
    }

    private void OnItemPointerEntered(object? sender, PointerEventArgs e)
    {
        if (sender is Control { DataContext: HomeItemViewModel item })
        {
            item.IsHovered = true;
        }
    }

    private void OnItemPointerExited(object? sender, PointerEventArgs e)
    {
        if (sender is Control { DataContext: HomeItemViewModel item })
        {
            item.IsHovered = false;
        }
    }
}

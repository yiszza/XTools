using Avalonia.Controls;
using Avalonia.Interactivity;
using XTools.Localization;
using XTools.ViewModels;

namespace XTools.Views.Settings;

/// <summary>
/// 扩展商店页。
/// The store page.
/// </summary>
public partial class StorePage : UserControl
{
    /// <summary>
    /// 创建商店页。
    /// Creates the store page.
    /// </summary>
    /// <param name="viewModel">
    /// 视图模型。
    /// The view model.
    /// </param>
    public StorePage(StorePageViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        DataContext = viewModel;
        AttachedToVisualTree += async (_, _) => await viewModel.InitializeAsync();
    }

    /// <summary>
    /// 视图模型。
    /// The view model.
    /// </summary>
    public StorePageViewModel ViewModel { get; }

    private async void OnRefreshClick(object? sender, RoutedEventArgs e) =>
        await ViewModel.RefreshCommand.ExecuteAsync(null);

    private async void OnCheckUpdatesClick(object? sender, RoutedEventArgs e) =>
        await ViewModel.CheckUpdatesCommand.ExecuteAsync(null);

    private async void OnInstallClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: StoreItemViewModel item })
        {
            return;
        }

        var tags = item.Info.Tags.Count == 0
            ? null
            : string.Format(Strings.store_tags.CurrentValue, string.Join(UiText.ListSeparator, item.Info.Tags));
        var newline = Environment.NewLine;
        var message = string.Format(
            Strings.store_confirm_body.CurrentValue,
            item.ButtonText,
            item.Name,
            item.VersionText,
            newline,
            tags is null ? newline : newline + tags + newline);
        if (await DialogHelper.ConfirmAsync(
                this,
                Strings.store_confirm_title.CurrentValue,
                message,
                item.ButtonText))
        {
            await ViewModel.InstallCommand.ExecuteAsync(item);
        }
    }

    private void OnReadmeClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: StoreItemViewModel item })
        {
            return;
        }

        var owner = TopLevel.GetTopLevel(this) as Window;
        var error = ReadmeWindow.Show(owner, item.Name, item.Info.FolderPath);
        if (error is not null)
        {
            ViewModel.StatusMessage = error;
        }
    }
}

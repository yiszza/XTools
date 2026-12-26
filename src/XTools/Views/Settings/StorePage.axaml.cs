using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using XTools.Core;
using XTools.Core.Store;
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

    private void OnCatalogSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        const double minimumCardWidth = 320;
        if (sender is UniformGrid grid && e.WidthChanged)
        {
            var spacing = grid.ColumnSpacing;
            grid.Columns = Math.Max(1, (int)((e.NewSize.Width + spacing) / (minimumCardWidth + spacing)));
        }
    }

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

        await ConfirmInstallAsync(item, null);
    }

    private async void OnVersionsClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: StoreItemViewModel item } ||
            TopLevel.GetTopLevel(this) is not Window owner)
            return;

        var versions = await ViewModel.LoadVersionsAsync(item);
        if (versions.Count == 0 || !owner.IsVisible)
            return;
        var dialog = CreateVersionsDialog(item, versions);
        if (await dialog.ShowDialog<StoreVersion?>(owner) is { } selected)
            await ConfirmInstallAsync(item, selected);
    }

    internal static Window CreateVersionsDialog(StoreItemViewModel item, IReadOnlyList<StoreVersion> versions) =>
        new PluginVersionsWindow(item, versions);

    private async Task ConfirmInstallAsync(StoreItemViewModel item, StoreVersion? version)
    {
        var action = version is null ? item.ButtonText : item.VersionAction(version);
        var downgradeFrom = version is not null && SemVer.TryParse(item.InstalledVersion, out var current) &&
            SemVer.TryParse(version.Version, out var target) && target < current ? item.InstalledVersion : null;
        var displayTags = item.Info.GetTags();
        var tags = displayTags.Count == 0
            ? null
            : string.Format(Strings.store_tags.CurrentValue, string.Join(UiText.ListSeparator, displayTags));
        var newline = Environment.NewLine;
        var message = string.Format(
            Strings.store_confirm_body.CurrentValue,
            action,
            item.Name,
            version is null ? item.VersionText : "v" + version.Version,
            newline,
            tags is null ? newline : newline + tags + newline);
        if (await DialogHelper.ConfirmAsync(
                this,
                Strings.store_confirm_title.CurrentValue,
                message,
                action))
        {
            await ViewModel.InstallVersionAsync(item, version, downgradeFrom);
        }
    }

    private async void OnReadmeClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: StoreItemViewModel item })
        {
            return;
        }

        try
        {
            await ViewModel.PrepareReadmeAsync(item);
        }
        catch (Exception ex)
        {
            ViewModel.StatusMessage = string.Format(Strings.store_sync_failed.CurrentValue, ex.Message);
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

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using XTools.Localization;
using XTools.Core.Plugins;
using XTools.ViewModels;

namespace XTools.Views.Settings;

/// <summary>
/// 扩展管理页。
/// The plugin management page.
/// </summary>
public partial class ExtensionsPage : UserControl
{
    private bool _toggleBusy;
    private PluginSettingsSession? _session;

    /// <summary>
    /// 创建扩展管理页。
    /// Creates the plugin management page.
    /// </summary>
    /// <param name="viewModel">
    /// 视图模型。
    /// The view model.
    /// </param>
    public ExtensionsPage(ExtensionsPageViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        DataContext = viewModel;
        AttachedToVisualTree += async (_, _) =>
        {
            if (Overview.IsVisible) await viewModel.RefreshAsync();
        };
        DetachedFromVisualTree += (_, _) => ReleaseSettings();
    }

    internal event Action<string>? PluginRequested;
    internal event Action? StoreRequested;

    private void OnBrowseStoreClick(object? sender, RoutedEventArgs e) => StoreRequested?.Invoke();

    private void ReleaseSettings()
    {
        if (_session is not null)
        {
            _ = _session.ReleaseSettingsAsync();
            _session = null;
        }
    }

    internal bool ShowsReadme => Detail.IsVisible && Readme.IsVisible;

    internal void ShowPlugin(PluginRowViewModel? row)
    {
        ReleaseSettings();
        var refresh = Detail.IsVisible && row is null;
        Overview.IsVisible = row is null;
        Detail.IsVisible = row is not null;
        if (row is null)
        {
            if (refresh) _ = ViewModel.RefreshAsync();
            return;
        }

        var info = row.Info;
        Summary.DataContext = row;
        Readme.IsVisible = PluginReadme.TryRead(info.InstallDirectory, out var markdown, out var readmePath, out _);
        Summary.IsVisible = !Readme.IsVisible;
        Readme.Load(markdown ?? string.Empty, info.InstallDirectory, readmePath);
        DetailTabs.IsVisible = info.HasSettings;
        DetailTabs.SelectedIndex = 0;
        Unavailable.IsVisible = false;
        if (info.HasSettings)
        {
            _session = new(ViewModel.PluginsManager, info.Id, InlineSettings, () => Unavailable.IsVisible = true);
            _session.Open();
        }
    }

    /// <summary>
    /// 视图模型。
    /// The view model.
    /// </summary>
    public ExtensionsPageViewModel ViewModel { get; }

    private async void OnRefreshClick(object? sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private async void OnInstallLocalClick(object? sender, RoutedEventArgs e)
    {
        var top = TopLevel.GetTopLevel(this);
        if (top is null)
        {
            return;
        }

        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Strings.extensions_pick_folder.CurrentValue,
            AllowMultiple = false,
        });

        if (folders.Count == 0)
        {
            return;
        }

        var path = folders[0].TryGetLocalPath() ?? folders[0].Path.LocalPath;
        var preview = ViewModel.InspectInstall(path);
        if (!preview.IsValid)
        {
            await DialogHelper.ShowAsync(
                this,
                Strings.extensions_install_title.CurrentValue,
                string.Join(Environment.NewLine, preview.Errors));
            return;
        }

        var tags = preview.Tags.Count == 0
            ? null
            : string.Format(Strings.extensions_tags.CurrentValue, string.Join(UiText.ListSeparator, preview.Tags));
        var newline = Environment.NewLine;
        var message = string.Format(
            Strings.extensions_confirm_body.CurrentValue,
            preview.Name,
            preview.Version,
            tags is null ? newline : newline + tags + newline,
            newline);
        if (await DialogHelper.ConfirmAsync(
                this,
                Strings.extensions_confirm_title.CurrentValue,
                message,
                Strings.common_install.CurrentValue))
        {
            await ViewModel.InstallFromFolderAsync(path);
        }
    }

    private async void OnToggleToggled(object? sender, RoutedEventArgs e)
    {
        // 绑定初始值也会触发一次 Toggled；只有开关状态与当前快照不同时才执行操作。
        // The initial binding also raises Toggled once; only act when the switch differs from the snapshot.
        if (_toggleBusy || sender is not ToggleButton { DataContext: PluginRowViewModel row } toggle)
        {
            return;
        }

        if (toggle.IsChecked == row.Info.Enabled)
        {
            return;
        }

        _toggleBusy = true;
        try
        {
            await ViewModel.ToggleCommand.ExecuteAsync(row);
        }
        finally
        {
            _toggleBusy = false;
        }
    }

    private void OnMoreClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: PluginRowViewModel row } button)
        {
            return;
        }

        var flyout = new MenuFlyout();
        flyout.Items.Add(CreateMenuItem(Strings.extensions_menu_reload.CurrentValue, () => ViewModel.ReloadCommand.ExecuteAsync(row)));
        if (row.CanRollback)
        {
            flyout.Items.Add(CreateMenuItem(row.RollbackText, async () =>
            {
                if (await DialogHelper.ConfirmAsync(
                        this,
                        Strings.extensions_rollback_title.CurrentValue,
                        string.Format(
                            Strings.extensions_rollback_body.CurrentValue,
                            row.Name,
                            row.Info.PreviousVersion),
                        Strings.extensions_menu_rollback.CurrentValue))
                {
                    await ViewModel.RollbackAsync(row);
                }
            }));
        }

        if (row.HasReadme)
        {
            flyout.Items.Add(CreateMenuItem(Strings.extensions_menu_readme.CurrentValue, () => OpenReadme(row)));
        }

        flyout.Items.Add(CreateMenuItem(Strings.extensions_menu_details.CurrentValue, () => ShowDetails(row)));
        flyout.Items.Add(CreateMenuItem(Strings.extensions_menu_folder.CurrentValue, () =>
        {
            ViewModel.OpenFolderCommand.Execute(row);
            return Task.CompletedTask;
        }));
        flyout.Items.Add(CreateMenuItem(Strings.extensions_menu_uninstall.CurrentValue, async () =>
        {
            if (await DialogHelper.ConfirmAsync(
                    this,
                    Strings.extensions_uninstall_title.CurrentValue,
                    string.Format(Strings.extensions_uninstall_body.CurrentValue, row.Name),
                    Strings.common_uninstall.CurrentValue))
            {
                await ViewModel.UninstallAsync(row);
            }
        }));

        flyout.ShowAt(button);
    }

    private async void OnDetailsClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: PluginRowViewModel row })
            await ShowDetails(row);
    }

    private void OnSettingsClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: PluginRowViewModel row } && row.Info.HasSettings)
        {
            PluginRequested?.Invoke(row.Info.Id);
            DetailTabs.SelectedIndex = 1;
        }
    }

    private void OnReadmeClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: PluginRowViewModel row })
        {
            OpenReadme(row);
        }
    }

    private Task OpenReadme(PluginRowViewModel row)
    {
        var owner = TopLevel.GetTopLevel(this) as Window;
        var error = ReadmeWindow.Show(owner, row.Name, row.Info.InstallDirectory);
        if (error is not null)
        {
            ViewModel.StatusMessage = error;
        }

        return Task.CompletedTask;
    }

    private Task ShowDetails(PluginRowViewModel row)
    {
        ShowOwned(new PluginDetailsWindow(row));
        return Task.CompletedTask;
    }

    private void ShowOwned(Window window)
    {
        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            window.Show(owner);
        }
        else
        {
            window.Show();
        }
    }

    private static MenuItem CreateMenuItem(string header, Func<Task> action)
    {
        var item = new MenuItem { Header = header };
        item.Click += async (_, _) => await action();
        return item;
    }
}

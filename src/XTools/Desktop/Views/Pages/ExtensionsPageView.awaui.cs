using XTools.Platform;
using AwAUI.Platform;
using AwAUI.UI;
using Microsoft.Extensions.Logging;
using XTools.Core.Plugins;
using XTools.Localization;
using XTools.ViewModels;

namespace XTools.Desktop.Views.Pages;

public partial class ExtensionsPageView
{
    private ComponentRefresh? _refresh;
    private LauncherApplication AppCore => (LauncherApplication)App;
    private ExtensionsPageViewModel? _vm;
    private IDisposable? _observer;
    private string? _menuPluginId;
    private bool _initialLoad = true;

    private ExtensionsPageViewModel Vm => _vm ??= new(
        AppCore.Plugins, AppCore.Icons, AppCore.Loggers.CreateLogger<ExtensionsPageViewModel>());
    private string[] FilterOptions => [Strings.plugins_all.CurrentValue, Strings.plugin_enabled.CurrentValue, Strings.plugin_disabled.CurrentValue];

    protected override void OnMount()
    {
        base.OnMount();
        _refresh = new ComponentRefresh(Invalidate);
        _observer = Vm.Observe(_refresh.Request);
        AppCore.Plugins.CommandsChanged += OnCommandsChanged;
        LocalizationHost.CultureChanged += OnCultureChanged;
        _ = LoadAsync();
    }

    protected override void OnUnmount()
    {
        _refresh?.Dispose();
        _refresh = null;
        AppCore.Plugins.CommandsChanged -= OnCommandsChanged;
        LocalizationHost.CultureChanged -= OnCultureChanged;
        _observer?.Dispose();
        _observer = null;
        base.OnUnmount();
    }

    private void OnCultureChanged(object? sender, EventArgs e) { _vm?.RefreshLocalization(); if (IsMounted) Invalidate(); }
    private void OnCommandsChanged(object? sender, EventArgs e) => _refresh?.Dispatch(() => _ = LoadAsync());

    private async Task LoadAsync()
    {
        if (Vm.IsBusy) return;
        try { await Vm.RefreshAsync(); }
        catch (Exception ex)
        {
            AppCore.Loggers.CreateLogger<ExtensionsPageView>().LogError(ex, "Failed to load installed extensions");
            Vm.Status = new(string.Format(Strings.extensions_failed.CurrentValue, ex.Message), ToastSeverity.Error);
        }
        _initialLoad = false;
        if (IsMounted) Invalidate();
    }

    private void RefreshNow() => _ = LoadAsync();
    private void BrowseStore() => Navigate?.Invoke("store");
    private void ClearFilters() => Vm.ClearFiltersCommand.Execute(null);
    private void OnFilterSelected(int index) => Vm.FilterIndex = index;
    private void ToggleMenu(string id) { _menuPluginId = _menuPluginId == id ? null : id; Invalidate(); }
    private void OpenPluginPage(PluginRowViewModel row) => Navigate?.Invoke("plugin/" + row.Info.Id);

    private async void ToggleRow(PluginRowViewModel row, bool enabled)
    {
        if (row.IsEnabled == enabled) return;
        await Vm.ToggleCommand.ExecuteAsync(row);
        if (IsMounted) Invalidate();
    }

    private async void InstallLocalAsync()
    {
        try
        {
            if (HostWindow?.Platform.Files is not { } files) return;
            var folder = await files.OpenFolderAsync(new FilePickerOptions { Title = Strings.extensions_pick_folder.CurrentValue });
            if (folder is null || string.IsNullOrWhiteSpace(folder.Path)) return;
            var preview = Vm.InspectInstall(folder.Path);
            var ok = await AppCore.Dialogs.ShowInstallLocalDialogAsync(preview, folder.Path, HostWindow);
            if (ok && preview.IsValid)
                await Vm.InstallFromFolderAsync(folder.Path);
        }
        catch (Exception ex) { Vm.Status = new(ex.Message, ToastSeverity.Error); }
        if (IsMounted) Invalidate();
    }

    private async void ReloadRow(PluginRowViewModel row)
    {
        _menuPluginId = null;
        await Vm.ReloadCommand.ExecuteAsync(row);
        if (IsMounted) Invalidate();
    }

    private async void RollbackRow(PluginRowViewModel row)
    {
        _menuPluginId = null;
        var ok = await AppCore.Dialogs.ConfirmAsync(Strings.extensions_rollback_title.CurrentValue,
            string.Format(Strings.extensions_rollback_body.CurrentValue, row.Name, row.Info.PreviousVersion),
            Strings.extensions_menu_rollback.CurrentValue, HostWindow);
        if (ok) await Vm.RollbackAsync(row);
        if (IsMounted) Invalidate();
    }

    private async void UninstallRow(PluginRowViewModel row)
    {
        _menuPluginId = null;
        var ok = await AppCore.Dialogs.ConfirmAsync(Strings.extensions_uninstall_title.CurrentValue,
            string.Format(Strings.extensions_uninstall_body.CurrentValue, row.Name),
            Strings.common_uninstall.CurrentValue, HostWindow, destructive: true);
        if (ok) await Vm.UninstallAsync(row);
        if (IsMounted) Invalidate();
    }

    private void OpenReadme(PluginRowViewModel row)
    {
        _menuPluginId = null;
        var error = AppCore.Dialogs.OpenReadmeWindow(row.Name, row.Info.InstallDirectory);
        if (error is not null) Vm.Status = new(error, ToastSeverity.Error);
        Invalidate();
    }

    private void OpenFolder(PluginRowViewModel row)
    {
        _menuPluginId = null;
        Vm.OpenFolderCommand.Execute(row);
        Invalidate();
    }
}

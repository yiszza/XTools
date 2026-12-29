using XTools.Platform;
using XTools.Core;
using Microsoft.Extensions.Logging;
using XTools.Core.Store;
using XTools.Localization;
using XTools.ViewModels;

namespace XTools.Desktop.Views.Pages;

public partial class StorePageView
{
    private ComponentRefresh? _refresh;
    private LauncherApplication AppCore => (LauncherApplication)App;
    private StorePageViewModel? _vm;
    private IDisposable? _observer;

    private StorePageViewModel Vm => _vm ??= new(
        AppCore.Store, AppCore.Plugins, AppCore.Settings, AppCore.Icons, AppCore.Loggers.CreateLogger<StorePageViewModel>());
    private string[] FilterOptions => [Strings.plugins_all.CurrentValue, Strings.store_not_installed.CurrentValue, Strings.common_installed.CurrentValue, Strings.plugins_updates.CurrentValue];

    protected override void OnMount()
    {
        base.OnMount();
        _refresh = new ComponentRefresh(Invalidate);
        _observer = Vm.Observe(_refresh.Request);
        LocalizationHost.CultureChanged += OnCultureChanged;
        _ = Vm.InitializeAsync();
    }

    protected override void OnUnmount()
    {
        _refresh?.Dispose();
        _refresh = null;
        LocalizationHost.CultureChanged -= OnCultureChanged;
        _observer?.Dispose();
        _observer = null;
        base.OnUnmount();
    }

    private void OnCultureChanged(object? sender, EventArgs e) { _vm?.RefreshLocalization(); if (IsMounted) Invalidate(); }

    private void OnFilterSelected(int index) => Vm.FilterIndex = index;
    private void ClearFilters() => Vm.ClearFiltersCommand.Execute(null);
    private void ToggleSource() => Vm.SourceExpanded = !Vm.SourceExpanded;

    private void SyncNow() => Vm.RefreshCommand.Execute(null);
    private void CheckUpdates() => Vm.CheckUpdatesCommand.Execute(null);

    private async void OpenReadme(StoreItemViewModel item)
    {
        try
        {
            await Vm.PrepareReadmeAsync(item);
            if (!IsMounted) return;
            var error = AppCore.Dialogs.OpenReadmeWindow(item.Name, item.Info.FolderPath);
            if (error is not null) Vm.StatusMessage = error;
        }
        catch (Exception ex) { Vm.StatusMessage = string.Format(Strings.store_sync_failed.CurrentValue, ex.Message); }
        if (IsMounted) Invalidate();
    }

    private async void OpenVersions(StoreItemViewModel item)
    {
        var versions = await Vm.LoadVersionsAsync(item);
        if (!IsMounted || versions.Count == 0) return;
        var selected = await AppCore.Dialogs.ShowVersionsDialogAsync(item, versions, HostWindow);
        if (IsMounted && selected is not null) InstallFlow(item, selected);
    }

    private async void InstallFlow(StoreItemViewModel item, StoreVersion? release)
    {
        string? downgradeFrom = null;
        if (item.InstalledVersion is { } installed && release is not null &&
            SemVer.TryParse(installed, out var current) && SemVer.TryParse(release.Version, out var target) && target < current)
            downgradeFrom = installed;
        var source = string.IsNullOrWhiteSpace(Vm.CatalogLocation) ? Vm.RepositoryUrl : Vm.CatalogLocation;
        if (await AppCore.Dialogs.ShowInstallStoreDialogAsync(item, release, source, downgradeFrom, HostWindow))
        {
            await Vm.InstallVersionAsync(item, release, downgradeFrom);
        }
        if (IsMounted) Invalidate();
    }
}

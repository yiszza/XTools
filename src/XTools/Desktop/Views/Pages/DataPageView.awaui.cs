using System.Diagnostics;
using XTools.Localization;
using XTools.Platform;
using XTools.ViewModels;

namespace XTools.Desktop.Views.Pages;

public partial class DataPageView
{
    private sealed record FolderRow(string Title, string Desc, string Path);

    private LauncherApplication AppCore => (LauncherApplication)App;
    private DataPageViewModel? _vm;
    private DataPageViewModel Vm => _vm ??= new DataPageViewModel(AppCore.Paths, AppCore.Plugins);

    private IReadOnlyList<FolderRow> Folders =>
    [
        new(Strings.data_config.CurrentValue, Strings.data_config_desc.CurrentValue, Vm.ConfigDirectory),
        new(Strings.data_logs.CurrentValue, Strings.data_logs_desc.CurrentValue, Vm.LogsDirectory),
        new(Strings.data_extensions.CurrentValue, Strings.data_extensions_desc.CurrentValue, Vm.PluginsDirectory),
        new(Strings.data_plugin_data.CurrentValue, Strings.data_plugin_data_desc.CurrentValue, Vm.PluginDataDirectory),
        new(Strings.data_temp.CurrentValue, Strings.data_temp_desc.CurrentValue, Vm.TempDirectory),
    ];

    protected override void OnMount()
    {
        base.OnMount();
        LocalizationHost.CultureChanged += OnCultureChanged;
    }

    protected override void OnUnmount()
    {
        LocalizationHost.CultureChanged -= OnCultureChanged;
        base.OnUnmount();
    }

    private void OnCultureChanged(object? sender, EventArgs e) { _vm?.RefreshLocalization(); if (IsMounted) Invalidate(); }

    private void OpenDirectory(string directory)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{directory}\"") { UseShellExecute = true }); }
        catch { }
    }
}

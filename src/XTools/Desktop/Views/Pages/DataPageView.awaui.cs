using System.Diagnostics;
using XTools.Localization;
using XTools.Platform;
using XTools.ViewModels;

namespace XTools.Desktop.Views.Pages;

public partial class DataPageView
{
    private sealed record FolderRow(string Glyph, string Title, string Desc, string Path)
    {
        public string Name => System.IO.Path.GetFileName(Path);
    }

    private LauncherApplication AppCore => (LauncherApplication)App;
    private DataPageViewModel? _vm;
    private DataPageViewModel Vm => _vm ??= new DataPageViewModel(AppCore.Paths, AppCore.Plugins);

    private IReadOnlyList<FolderRow>? _folders;
    private IReadOnlyList<FolderRow> Folders => _folders ??=
    [
        new("\uE713", Strings.data_config.CurrentValue, Strings.data_config_desc.CurrentValue, Vm.ConfigDirectory),
        new("\uE9D5", Strings.data_logs.CurrentValue, Strings.data_logs_desc.CurrentValue, Vm.LogsDirectory),
        new("\uE74C", Strings.data_extensions.CurrentValue, Strings.data_extensions_desc.CurrentValue, Vm.PluginsDirectory),
        new("\uE8A5", Strings.data_plugin_data.CurrentValue, Strings.data_plugin_data_desc.CurrentValue, Vm.PluginDataDirectory),
        new("\uE74D", Strings.data_temp.CurrentValue, Strings.data_temp_desc.CurrentValue, Vm.TempDirectory),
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

    private void OnCultureChanged(object? sender, EventArgs e)
    {
        _folders = null;
        _vm?.RefreshLocalization();
        if (IsMounted) Invalidate();
    }

    private void CopyPath(string directory)
    {
        Vm.Status = AppCore.Clipboard.SetText(directory)
            ? new(Strings.toast_copied.CurrentValue, ToastSeverity.Success)
            : new(Strings.toast_copy_failed.CurrentValue, ToastSeverity.Error);
    }

    private void OpenDirectory(string directory)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{directory}\"") { UseShellExecute = true }); }
        catch (Exception ex) { Vm.Status = new(string.Format(Strings.toast_open_failed.CurrentValue, ex.Message), ToastSeverity.Error); }
    }
}

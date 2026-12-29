using XTools.Platform;
using AwAUI.UI;
using XTools.Localization;

namespace XTools.Desktop.Views.Dialogs;

public partial class PluginDetailsView
{
    private ComponentRefresh? _refresh;
    private LauncherApplication AppCore => (LauncherApplication)App;

    protected override void OnMount()
    {
        base.OnMount();
        _refresh = new ComponentRefresh(Invalidate);
        _refresh.Observe(Row);
        LocalizationHost.CultureChanged += OnCulture;
    }

    protected override void OnUnmount()
    {
        _refresh?.Dispose();
        _refresh = null;
        LocalizationHost.CultureChanged -= OnCulture;
        base.OnUnmount();
    }

    private void OnCulture(object? sender, EventArgs e) { if (IsMounted) Invalidate(); }
    private void CloseWindow() => HostWindow?.Close();
    private void OpenReadme() => AppCore.Dialogs.OpenReadmeWindow(Row.Name, Row.Info.InstallDirectory);
    private void OpenSettings() => AppCore.Dialogs.OpenPluginSettingsWindow(Row);
    private void OnKeyDown(KeyEvent e) { if (e.Key == "Escape") { e.PreventDefault(); CloseWindow(); } }
}

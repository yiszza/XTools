using XTools.Platform;
using AwAUI.UI;
namespace XTools.Desktop.Views;

public partial class WelcomeView
{
    private LauncherApplication AppCore => (LauncherApplication)App;
    private IReadOnlyList<string> Keys => AppCore.Settings.Snapshot().Hotkey.Split('+');

    protected override void OnMount()
    {
        base.OnMount();
        if (HostWindow is not null)
        {
            HostWindow.ClosingRequested += OnClosingRequested;
        }
    }

    protected override void OnUnmount()
    {
        if (HostWindow is not null) HostWindow.ClosingRequested -= OnClosingRequested;
        base.OnUnmount();
    }

    private void OnClosingRequested(WindowClosingEventArgs e)
    {
        if (!e.IsProgrammatic) AppCore.Settings.Update(s => s.WelcomeShown = true);
    }

    private void CloseWindow()
    {
        AppCore.Settings.Update(s => s.WelcomeShown = true);
        HostWindow?.Close();
    }

    private void OpenSettings()
    {
        CloseWindow();
        AppCore.OpenSettings();
    }

    private void StartLaunch()
    {
        AppCore.Settings.Update(s => s.WelcomeShown = true);
        HostWindow?.Close();
        Start?.Invoke();
    }
}

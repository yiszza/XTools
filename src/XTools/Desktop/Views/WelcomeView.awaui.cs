using AwAUI.UI;

namespace XTools.Desktop.Views;

public partial class WelcomeView
{
    private LauncherApplication AppCore => (LauncherApplication)App;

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

    private void OpenStore()
    {
        CloseWindow();
        AppCore.OpenSettings("store");
    }

    private void TryCalculation() => Launch("12*8");
    private void ShowClipboard() => Launch("cb ");
    private void StartLaunch() => Launch(null);

    private void Launch(string? example)
    {
        CloseWindow();
        Start?.Invoke(example);
    }
}

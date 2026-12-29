using XTools.Platform;
using System.Diagnostics;
using XTools.Localization;
using XTools.ViewModels;

namespace XTools.Desktop.Views.Pages;

public partial class AboutPageView
{
    private ComponentRefresh? _refresh;
    private LauncherApplication AppCore => (LauncherApplication)App;
    private AboutPageViewModel? _vm;
    private AboutPageViewModel Vm => _vm ??= CreateViewModel();
    private bool _copied;

    protected override void OnMount()
    {
        base.OnMount();
        _refresh = new ComponentRefresh(Invalidate);
        _refresh.Observe(Vm);
        LocalizationHost.CultureChanged += OnCultureChanged;
    }

    protected override void OnUnmount()
    {
        _refresh?.Dispose();
        _refresh = null;
        _vm?.CancelDownload();
        LocalizationHost.CultureChanged -= OnCultureChanged;
        base.OnUnmount();
    }

    private AboutPageViewModel CreateViewModel()
    {
        return new AboutPageViewModel(AppCore.Paths);
    }

    private void OnCultureChanged(object? sender, EventArgs e) { _vm?.RefreshLocalization(); if (IsMounted) Invalidate(); }

    private async void RunUpdate()
    {
        if (Vm.UpdateCommand.CanExecute(null)) await Vm.UpdateCommand.ExecuteAsync(null);
    }

    private void OpenData()
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Vm.DataDirectory}\"") { UseShellExecute = true }); }
        catch { }
    }

    private async void CopyDiagnostics()
    {
        if (!AppCore.Clipboard.SetText(Vm.Diagnostics)) return;
        _copied = true;
        Invalidate();
        await Task.Delay(2000);
        if (IsMounted) { _copied = false; Invalidate(); }
    }
}

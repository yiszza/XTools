using Microsoft.Extensions.Logging;
using XTools.Contracts;
using XTools.Localization;

namespace XTools.Desktop.Views.Components;

public partial class PluginSettingsPanel
{
    private LauncherApplication AppCore => (LauncherApplication)App;

    private ILayout? _layout;
    private Task? _disposal;
    private Task _detached = Task.CompletedTask;
    private void TrackLayout(Task detached) => _detached = detached;
    private SynchronizationContext? _syncContext;

    protected override void OnMount()
    {
        base.OnMount();
        _syncContext = SynchronizationContext.Current;
        _disposal = null;
        _detached = Task.CompletedTask;
        AppCore.Plugins.ClosingSettings += OnClosingSettings;
        Open();
    }

    protected override void OnUnmount()
    {
        _ = ReleaseAsync();
        base.OnUnmount();
    }

    private void Open()
    {
        try
        {
            _layout = AppCore.Plugins.GetSettingsPage(PluginId);
            if (_layout?.Root is null or AwAUI.UI.Portal)
                _ = ReleaseAsync();
        }
        catch (Exception ex)
        {
            _ = ReleaseAsync();
            AppCore.Plugins.ReportFailure(PluginId, nameof(IPlugin.GetSettingsPage), ex);
        }
        Invalidate();
    }

    private Task OnClosingSettings(string id)
    {
        if (!string.Equals(id, PluginId, StringComparison.Ordinal)) return Task.CompletedTask;
        if (_syncContext is null || _syncContext == SynchronizationContext.Current) return ReleaseAsync();

        var completion = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
        _syncContext.Post(_ => completion.TrySetResult(ReleaseAsync()), null);
        return completion.Task.Unwrap();
    }

    private Task ReleaseAsync() => _disposal ??= DisposeCoreAsync();

    private async Task DisposeCoreAsync()
    {
        var layout = _layout;
        _layout = null;
        var plugins = AppCore.Plugins;
        try
        {
            if (layout is null) return;
            if (IsMounted) Invalidate();
            try { await PluginLayoutHost.WaitForDetachAsync(_detached, HostWindow); }
            catch (Exception ex)
            {
                AppCore.Loggers.CreateLogger<PluginSettingsPanel>()
                    .LogWarning(ex, "等待设置页卸载失败: {PluginId}", PluginId);
            }

            try { await layout.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)); }
            catch (Exception ex) { plugins.ReportFailure(PluginId, "Settings.DisposeAsync", ex); }
        }
        finally
        {
            plugins.ClosingSettings -= OnClosingSettings;
        }
    }
}

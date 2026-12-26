using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using XTools.Contracts;
using XTools.Core.Plugins;
using XTools.Localization;
using XTools.ViewModels;

namespace XTools.Views.Settings;

public partial class PluginSettingsWindow : Window
{
    private readonly PluginSettingsSession _session;

    public PluginSettingsWindow(PluginRowViewModel row, PluginManager plugins)
    {
        InitializeComponent();
        Title = string.Format(Strings.plugin_settings_title.CurrentValue, row.Name);
        _session = new(plugins, row.Info.Id, SettingsPanel, () => Unavailable.IsVisible = true, Close);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _session.Open();
    }

    protected override void OnClosed(EventArgs e)
    {
        _ = _session.ReleaseSettingsAsync();
        base.OnClosed(e);
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}

// 窗口与内嵌设置共用插件卸载前的释放逻辑。
// Both hosts must detach and dispose the layout before plugin unload.
internal sealed class PluginSettingsSession(PluginManager plugins, string pluginId,
    ContentControl panel, Action unavailable, Action? close = null)
{
    private ILayout? _settings;
    private Task? _disposal;

    internal void Open()
    {
        // 在调用插件前订阅，避免卸载错过正在创建的设置页。
        // Subscribe before calling the plugin so unload also covers a page under construction.
        plugins.ClosingSettings += CloseForUnloadAsync;
        try
        {
            _settings = plugins.GetSettingsPage(pluginId);
            if (_settings is null)
            {
                plugins.ClosingSettings -= CloseForUnloadAsync;
                unavailable();
                return;
            }

            var root = _settings.Root;
            if (root is null or TopLevel || root.Parent is not null)
            {
                throw new InvalidOperationException("设置页必须返回未挂载的普通控件。");
            }

            panel.Content = root;
            panel.IsVisible = true;
        }
        catch (Exception ex)
        {
            unavailable();
            plugins.ReportFailure(pluginId, nameof(IPlugin.GetSettingsPage), ex);
            _ = ReleaseSettingsAsync();
        }
    }

    private Task CloseForUnloadAsync(string id) => id == pluginId
        ? Dispatcher.UIThread.InvokeAsync(async () =>
        {
            close?.Invoke();
            await ReleaseSettingsAsync();
        })
        : Task.CompletedTask;

    internal Task ReleaseSettingsAsync() => _disposal ??= DisposeSettingsAsync();

    private async Task DisposeSettingsAsync()
    {
        panel.IsVisible = false;
        panel.Content = null;
        var layout = _settings;
        _settings = null;

        try
        {
            if (layout is not null)
            {
                await layout.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
            }
        }
        catch (Exception ex)
        {
            plugins.ReportFailure(pluginId, "Settings.DisposeAsync", ex);
        }
        finally
        {
            plugins.ClosingSettings -= CloseForUnloadAsync;
        }
    }

}

using XTools.Platform;
using XTools.Core.Plugins;
using XTools.Localization;
using XTools.ViewModels;

namespace XTools.Desktop.Views.Pages;

public partial class PluginDetailPageView
{
    private ComponentRefresh? _refresh;
    private LauncherApplication AppCore => (LauncherApplication)App;
    private PluginInfo? _info;
    private PluginRowViewModel? _row;
    private bool _tabSet;
    private int _tab;

    private int Tab { get => _tabSet ? _tab : InitialTab; set { _tab = value; _tabSet = true; } }
    private PluginInfo Info => _info ??= AppCore.Plugins.GetPluginInfo(PluginId) ?? throw new InvalidOperationException("Plugin not found");
    private PluginRowViewModel Row => _row ??= new PluginRowViewModel(Info, AppCore.Icons);
    private bool HasSettings => Info.HasSettings;
    private string? _readme;
    private bool _readmeLoaded;
    private bool HasReadme => !string.IsNullOrEmpty(ReadmeText);
    private string ReadmeText
    {
        get
        {
            if (!_readmeLoaded)
            {
                _readmeLoaded = true;
                _readme = PluginReadme.TryRead(Info.InstallDirectory, out var markdown, out _, out _) ? markdown : null;
            }
            return _readme ?? "";
        }
    }

    protected override void OnMount()
    {
        base.OnMount();
        _refresh = new ComponentRefresh(Invalidate);
        LocalizationHost.CultureChanged += OnCultureChanged;
        AppCore.Plugins.CommandsChanged += OnCommandsChanged;
        _refresh.Observe(Row);
    }

    protected override void OnUnmount()
    {
        _refresh?.Dispose();
        _refresh = null;
        LocalizationHost.CultureChanged -= OnCultureChanged;
        AppCore.Plugins.CommandsChanged -= OnCommandsChanged;
        base.OnUnmount();
    }

    private void OnCultureChanged(object? sender, EventArgs e) { _readmeLoaded = false; if (IsMounted) Invalidate(); }
    private void OnCommandsChanged(object? sender, EventArgs e) => _refresh?.Request();

    private string TabClass(int index) => Tab == index ? "xt-tab-item is-selected" : "xt-tab-item";
    private void OnTabKey(AwAUI.UI.KeyEvent e, int tab)
    {
        if (e.IsComposing || e.Key is not ("Enter" or " ")) return;
        e.PreventDefault();
        e.StopPropagation();
        SelectTab(tab);
    }
    private void SelectTab(int tab) { Tab = tab; Invalidate(); }
    private void Back() => Navigate?.Invoke("extensions");
    private void OpenDetails() => AppCore.Dialogs.OpenPluginDetailsWindow(Row);
}

using XTools.Platform;
using XTools.Desktop.Views.Pages;
using AwAUI.Platform;
using AwAUI.UI;
using XTools.Core.Plugins;
using XTools.Localization;
using XTools.ViewModels;

namespace XTools.Desktop.Views;

public partial class SettingsView
{
    private sealed record NavItem(string Id, string Name, string Glyph, bool IsChild = false, bool Expandable = false);
    private sealed record SearchItem(string PageId, string Glyph, string Title, string Desc, string PageName);

    private LauncherApplication AppCore => (LauncherApplication)App;

    private readonly Ref<Element> _searchRef = new();
    private ComponentRefresh? _refresh;
    private string _section = "general";
    private string _query = "";
    private int _detailTab;
    private bool _extensionsExpanded = true;

    private bool IsSearching => !string.IsNullOrWhiteSpace(_query);

    protected override void OnMount()
    {
        base.OnMount();
        _refresh = new ComponentRefresh(RefreshSearchIndex);
        // Window shortcuts must also work before a child control has keyboard focus.
        if (Root is { } root) root.Input.PreviewKeyDown += OnWindowKeyDown;
        LocalizationHost.CultureChanged += OnSearchIndexChanged;
        AppCore.Plugins.CommandsChanged += OnSearchIndexChanged;
    }

    protected override void OnUnmount()
    {
        if (Root is { } root) root.Input.PreviewKeyDown -= OnWindowKeyDown;
        LocalizationHost.CultureChanged -= OnSearchIndexChanged;
        AppCore.Plugins.CommandsChanged -= OnSearchIndexChanged;
        _refresh?.Dispose();
        _refresh = null;
        base.OnUnmount();
    }

    private void OnSearchIndexChanged(object? sender, EventArgs e) => _refresh?.Request();

    private void RefreshSearchIndex()
    {
        _pluginPages = null;
        _searchIndex = null;
        _searchResults = null;
        Invalidate();
    }

    internal void Navigate(string page) => NavigateCore(page, page.StartsWith("plugin/", StringComparison.Ordinal) ? 1 : 0);

    private void NavigateCore(string page, int tab)
    {
        UpdateSearch("");
        if (page.StartsWith("plugin/", StringComparison.Ordinal))
        {
            var id = page[7..];
            var info = AppCore.Plugins.GetPluginInfo(id);
            _section = info is not null && HasPluginPage(info) ? page : "extensions";
            _detailTab = info?.HasSettings == true ? tab : 0;
            _extensionsExpanded = true;
        }
        else
        {
            _section = StaticPages.Any(p => p.Id == page) ? page : "general";
        }
        Invalidate();
    }

    private static bool HasPluginPage(PluginInfo info) => info.HasSettings || PluginReadme.Find(info.InstallDirectory) is not null;

    private static IEnumerable<(string Id, string Name, string Glyph)> StaticPages =>
    [
        ("general", Strings.settings_nav_general.CurrentValue, "\uE713"),
        ("hotkey", Strings.settings_nav_hotkey.CurrentValue, "\uE765"),
        ("extensions", Strings.settings_nav_extensions.CurrentValue, "\uE74C"),
        ("store", Strings.settings_nav_store.CurrentValue, "\uE719"),
        ("data", Strings.settings_nav_data.CurrentValue, "\uE838"),
        ("about", Strings.settings_nav_about.CurrentValue, "\uE946")
    ];

    private IReadOnlyList<PluginInfo>? _pluginPages;
    private IReadOnlyList<PluginInfo> PluginPages =>
        _pluginPages ??= AppCore.Plugins.GetPluginInfos().Where(HasPluginPage).ToArray();

    private List<NavItem> NavItems
    {
        get
        {
            var items = new List<NavItem>();
            foreach (var page in StaticPages)
            {
                items.Add(new NavItem(page.Id, page.Name, page.Glyph, false, page.Id == "extensions"));
                if (page.Id == "extensions" && _extensionsExpanded)
                {
                    foreach (var info in PluginPages)
                        items.Add(new NavItem("plugin/" + info.Id, info.Name, "\uE74C", true));
                }
            }
            return items;
        }
    }

    private string NavItemClass(NavItem item) =>
        $"xt-nav-item {(item.IsChild ? "xt-nav-child " : "")}{(!IsSearching && _section == item.Id ? "is-active" : "")}";

    private void SelectNav(NavItem item) => NavigateCore(item.Id, 0);

    private void ToggleNavExpand(PointerEvent e)
    {
        e.StopPropagation();
        _extensionsExpanded = !_extensionsExpanded;
        Invalidate();
    }

    private string PageHeading
    {
        get
        {
            if (IsSearching) return Strings.settings_search_results.CurrentValue;
            if (_section.StartsWith("plugin/", StringComparison.Ordinal))
                return AppCore.Plugins.GetPluginInfo(_section[7..])?.Name ?? Strings.settings_nav_extensions.CurrentValue;
            return StaticPages.First(p => p.Id == _section).Name;
        }
    }

    private List<SearchItem> BuildSearchIndex()
    {
        var general = Strings.settings_nav_general.CurrentValue;
        var hotkey = Strings.settings_nav_hotkey.CurrentValue;
        var ext = Strings.settings_nav_extensions.CurrentValue;
        var store = Strings.settings_nav_store.CurrentValue;
        var data = Strings.settings_nav_data.CurrentValue;
        var about = Strings.settings_nav_about.CurrentValue;
        var list = new List<SearchItem>
        {
            new("general", "\uE790", Strings.general_theme_title.CurrentValue, Strings.general_theme_desc.CurrentValue, general),
            new("general", "\uE790", Strings.general_accent_title.CurrentValue, Strings.general_accent_desc.CurrentValue, general),
            new("general", "\uE765", Strings.general_hotkey_title.CurrentValue, Strings.general_hotkey_desc.CurrentValue, general),
            new("general", "\uE8C8", Strings.general_language_title.CurrentValue, Strings.general_language_desc.CurrentValue, general),
            new("general", "\uE771", Strings.general_opacity_title.CurrentValue, Strings.general_opacity_desc.CurrentValue, general),
            new("general", "\uE733", Strings.general_placeholder_title.CurrentValue, Strings.general_placeholder_desc.CurrentValue, general),
            new("general", "\uE8C8", Strings.general_auto_paste_title.CurrentValue, Strings.general_auto_paste_desc.CurrentValue, general),
            new("general", "\uE765", Strings.general_hide_title.CurrentValue, Strings.general_hide_desc.CurrentValue, general),
            new("general", "\uE768", Strings.general_startup_title.CurrentValue, Strings.general_startup_desc.CurrentValue, general),
            new("general", "\uE8F1", Strings.general_clipboard_title.CurrentValue, Strings.general_clipboard_desc.CurrentValue, general),
            new("hotkey", "\uE765", Strings.hotkey_change.CurrentValue, Strings.search_desc_change_hotkey.CurrentValue, hotkey),
            new("hotkey", "\uE765", Strings.hotkey_restore.CurrentValue, Strings.search_desc_restore_hotkey.CurrentValue, hotkey),
            new("hotkey", "\uE765", Strings.hotkey_commands.CurrentValue, Strings.hotkey_search.CurrentValue, hotkey),
            new("extensions", "\uE8B7", Strings.extensions_install_local.CurrentValue, Strings.search_desc_install_local.CurrentValue, ext),
            new("extensions", "\uE72C", Strings.extensions_refresh.CurrentValue, Strings.plugins_filter.CurrentValue, ext),
            new("extensions", "\uE713", Strings.plugins_settings.CurrentValue, Strings.extensions_menu.CurrentValue, ext),
            new("extensions", "\uE946", Strings.plugins_details.CurrentValue, Strings.search_desc_details.CurrentValue, ext),
            new("extensions", "\uE74C", Strings.common_uninstall.CurrentValue, Strings.search_desc_uninstall.CurrentValue, ext),
            new("store", "\uE72C", Strings.store_check_updates.CurrentValue, Strings.search_desc_store_updates.CurrentValue, store),
            new("store", "\uE774", Strings.plugins_source.CurrentValue, Strings.search_desc_store_repo.CurrentValue, store),
            new("store", "\uE8B7", Strings.store_refresh.CurrentValue, Strings.search_desc_store_refresh.CurrentValue, store),
            new("store", "\uE713", Strings.store_versions.CurrentValue, Strings.store_readme.CurrentValue, store),
            new("data", "\uE8B7", Strings.data_config.CurrentValue, Strings.data_config_desc.CurrentValue, data),
            new("data", "\uE8B7", Strings.data_logs.CurrentValue, Strings.data_logs_desc.CurrentValue, data),
            new("data", "\uE8B7", Strings.data_extensions.CurrentValue, Strings.data_extensions_desc.CurrentValue, data),
            new("data", "\uE8B7", Strings.data_plugin_data.CurrentValue, Strings.data_plugin_data_desc.CurrentValue, data),
            new("about", "\uE72C", Strings.update_title.CurrentValue, Strings.update_manual.CurrentValue, about),
            new("about", "\uE946", Strings.about_copy.CurrentValue, Strings.search_desc_copy.CurrentValue, about),
        };
        foreach (var info in PluginPages)
            list.Add(new("plugin/" + info.Id, "\uE74C", info.Name, info.Description ?? "", ext));
        return list;
    }

    private List<SearchItem>? _searchIndex;
    private List<SearchItem>? _searchResults;
    private List<SearchItem> SearchResults => _searchResults ??= FindSettings(_query.Trim());

    private void UpdateSearch(string query)
    {
        _query = query;
        _searchResults = null;
    }

    private List<SearchItem> FindSettings(string term) =>
        term.Length == 0 ? [] : (_searchIndex ??= BuildSearchIndex())
            .Where(item => $"{item.PageName} {item.Title} {item.Desc}".Contains(term, StringComparison.CurrentCultureIgnoreCase))
            .ToList();

    private string SearchSummary => SearchResults.Count > 0
        ? string.Format(Strings.settings_found.CurrentValue, SearchResults.Count)
        : Strings.settings_search_results.CurrentValue;

    private void OnSearchInput(InputEvent e) { UpdateSearch(e.Value); Invalidate(); }

    private void OnSearchKeyDown(KeyEvent e)
    {
        if (e.IsComposing || e.Key != "Enter" || SearchResults.Count == 0) return;
        e.PreventDefault();
        e.StopPropagation();
        Navigate(SearchResults[0].PageId);
    }

    private void CloseWindow() => HostWindow?.Close();

    internal void RefreshFromHost() { if (IsMounted) Invalidate(); }

    internal bool TryCaptureGesture(string gesture) =>
        _section == "hotkey" && HotkeyPageView.ActiveInstance?.TryCommitGesture(gesture) == true;

    private void OnWindowKeyDown(KeyEvent e)
    {
        if (e.IsComposing) return;
        if (e.Key == "Escape")
        {
            e.PreventDefault();
            e.StopPropagation();
            if (HotkeyPageView.ActiveInstance?.CancelRecordingIfActive() == true) { Invalidate(); return; }
            if (GeneralPageView.ActiveInstance?.ClosePickerIfOpen() == true) { Invalidate(); return; }
            if (_query.Length > 0) { UpdateSearch(""); Invalidate(); }
            else CloseWindow();
            return;
        }
        if (_section == "hotkey" && HotkeyPageView.ActiveInstance is { } active && active.HandleRecordingKey(e))
        {
            e.PreventDefault();
            e.StopPropagation();
            Invalidate();
            return;
        }
        if (e.HasPrimaryModifier && e.PhysicalKey == PhysicalKey.KeyF)
        {
            e.PreventDefault();
            e.StopPropagation();
            _searchRef.Current?.Focus();
        }
    }
}

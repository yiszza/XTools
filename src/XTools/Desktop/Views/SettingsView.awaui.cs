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
    // 导航与搜索共用一个图标，不需要加载插件的每条命令。
    // Share each icon between navigation and search without loading every command icon.
    private sealed class PluginPage : IconCarrierViewModel
    {
        public PluginInfo Info { get; }

        public PluginPage(PluginInfo info, IconService icons)
        {
            Info = info;
            Glyph = "\uE74C";
            if (!string.IsNullOrWhiteSpace(info.IconPath))
                _ = LoadIconAsync(icons, null, info.IconPath, 24);
        }
    }

    private sealed record NavItem(string Id, string Name, string Glyph, PluginPage? Plugin = null, bool Expandable = false);
    private sealed record SearchItem(string PageId, string Glyph, string Title, string Desc, string PageName,
        string? Target = null, params string[] Keywords)
    {
        public PluginPage? Plugin { get; init; }

        public int Score(string[] words)
        {
            var score = 0;
            foreach (var word in words)
            {
                const StringComparison comparison = StringComparison.CurrentCultureIgnoreCase;
                if (Title.Equals(word, comparison)) score += 8;
                else if (Title.Contains(word, comparison)) score += 4;
                else if (Keywords.Any(keyword => keyword.Contains(word, comparison))) score += 3;
                else if (Desc.Contains(word, comparison)) score += 2;
                else if (PageName.Contains(word, comparison)) score++;
                else return 0;
            }
            return score;
        }
    }

    private LauncherApplication AppCore => (LauncherApplication)App;

    private readonly Ref<Element> _searchRef = new();
    private readonly Ref<Element> _resultsCard = new();
    private readonly ScrollController _searchScroll = new();
    private readonly Ref<Element> _main = new();
    private readonly ScrollController _navScroll = new();
    private string? _target;
    private int _navigation;
    private int _selectedResult;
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
        if (Root is { } root)
        {
            root.Input.PreviewKeyDown += OnWindowKeyDown;
            root.Images.Loaded += OnImageLoaded;
        }
        LocalizationHost.CultureChanged += OnSearchIndexChanged;
        AppCore.Plugins.CommandsChanged += OnSearchIndexChanged;
    }

    protected override void OnUnmount()
    {
        if (Root is { } root)
        {
            root.Input.PreviewKeyDown -= OnWindowKeyDown;
            root.Images.Loaded -= OnImageLoaded;
        }
        LocalizationHost.CultureChanged -= OnSearchIndexChanged;
        AppCore.Plugins.CommandsChanged -= OnSearchIndexChanged;
        _refresh?.Dispose();
        _refresh = null;
        base.OnUnmount();
    }

    private void OnImageLoaded(ImageSource source, Exception? error)
    {
        // 文件可读并不保证图像可解码。失败时让图标控件显示备用字形。
        // A readable file may still fail to decode. Restore the fallback glyph in both views.
        if (error is null || _pluginPages is null) return;
        foreach (var plugin in _pluginPages)
            if (source.Equals(plugin.Image)) plugin.Image = null;
    }

    private void OnSearchIndexChanged(object? sender, EventArgs e) => _refresh?.Request();

    private void RefreshSearchIndex()
    {
        _pluginPages = null;
        _searchIndex = null;
        UpdateSearch(_query);
        Invalidate();
    }

    internal void Navigate(string page) => NavigateCore(page, page.StartsWith("plugin/", StringComparison.Ordinal) ? 1 : 0);

    private void NavigateCore(string page, int tab, string? target = null)
    {
        UpdateSearch("");
        _target = target;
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

    private void OpenResult(SearchItem item)
    {
        NavigateCore(item.PageId, 1, item.Target);
        if (_target is null || Root is not { } root) return;
        // The page replaces the search results on the next frame. Ignore late callbacks after navigation.
        var navigation = _navigation;
        root.RequestAfterLayout(() =>
        {
            if (!IsMounted || navigation != _navigation || _main.Current is not { } main) return;
            if (FindTarget(main) is { } row && row.GetScrollContainer() is { Element: { } page } scroll)
            {
                var bounds = row.GetBoundingClientRect();
                var viewport = page.GetBoundingClientRect();
                if (bounds.Top < viewport.Top || bounds.Bottom > viewport.Bottom)
                    _ = scroll.ScrollTo(0, scroll.OffsetY + bounds.Top - viewport.Top - (viewport.Height - bounds.Height) / 2, ScrollAnimation.Instant);
            }
            _ = ClearTargetAsync(navigation);
        });
    }

    private static Element? FindTarget(Element element)
    {
        if (element.HasClass("is-search-target")) return element;
        foreach (var child in element.Children)
            if (FindTarget(child) is { } target) return target;
        return null;
    }

    private async Task ClearTargetAsync(int navigation)
    {
        await Task.Delay(2400);
        if (!IsMounted || navigation != _navigation) return;
        _target = null;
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

    private IReadOnlyList<PluginPage>? _pluginPages;
    private IReadOnlyList<PluginPage> PluginPages =>
        _pluginPages ??= AppCore.Plugins.GetPluginInfos().Where(HasPluginPage)
            .Select(info => new PluginPage(info, AppCore.Icons)).ToArray();

    private List<NavItem> NavItems
    {
        get
        {
            var items = new List<NavItem>();
            foreach (var page in StaticPages)
            {
                items.Add(new NavItem(page.Id, page.Name, page.Glyph, Expandable: page.Id == "extensions" && PluginPages.Count > 0));
                if (page.Id == "extensions" && _extensionsExpanded)
                {
                    foreach (var plugin in PluginPages)
                        items.Add(new NavItem("plugin/" + plugin.Info.Id, plugin.Info.Name, plugin.Glyph, plugin));
                }
            }
            return items;
        }
    }

    private static string? NavGroup(string id) => id switch
    {
        "general" => Strings.settings_group_preferences.CurrentValue,
        "extensions" => Strings.settings_group_extensions.CurrentValue,
        "data" => Strings.settings_group_system.CurrentValue,
        _ => null,
    };

    private string NavItemClass(NavItem item) =>
        $"xt-nav-item {(item.Plugin is not null ? "xt-nav-child " : "")}{(!IsSearching && _section == item.Id ? "is-active" : "")}";

    private void SelectNav(NavItem item) => NavigateCore(item.Id, 0);

    private void OnNavKey(KeyEvent e, NavItem item)
    {
        if (e.IsComposing) return;
        if (e.Key is "Enter" or " ") SelectNav(item);
        else if (e.Key is "ArrowUp" or "ArrowDown" or "Home" or "End" && _navScroll.Element is { } nav)
        {
            var rows = nav.Children.Where(child => child.HasClass("xt-nav-item")).ToArray();
            var index = Array.IndexOf(rows, e.CurrentTarget);
            if (index < 0) return;
            var next = e.Key switch
            {
                "Home" => 0,
                "End" => rows.Length - 1,
                "ArrowDown" => Math.Min(rows.Length - 1, index + 1),
                _ => Math.Max(0, index - 1),
            };
            rows[next].Focus();
            _ = _navScroll.ScrollIntoView(rows[next], ScrollAlignment.Nearest);
        }
        else if (item.Expandable && e.Key is "ArrowLeft" or "ArrowRight")
        {
            _extensionsExpanded = e.Key == "ArrowRight";
            Invalidate();
        }
        else return;
        e.PreventDefault();
        e.StopPropagation();
    }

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
            new("general", "\uE771", Strings.general_theme_title.CurrentValue, Strings.general_theme_desc.CurrentValue, general, "theme",
                Strings.general_theme_system.CurrentValue, Strings.general_theme_light.CurrentValue, Strings.general_theme_dark.CurrentValue),
            new("general", "\uE790", Strings.general_accent_title.CurrentValue, Strings.general_accent_desc.CurrentValue, general, "accent", Strings.general_accent_custom.CurrentValue, Strings.accent_follow_windows.CurrentValue),
            new("general", "\uE765", Strings.general_hotkey_title.CurrentValue, Strings.general_hotkey_desc.CurrentValue, general, "shortcut"),
            new("general", "\uE774", Strings.general_language_title.CurrentValue, Strings.general_language_desc.CurrentValue, general, "language",
                Strings.general_language_zh.CurrentValue, Strings.general_language_en.CurrentValue, Strings.general_language_system.CurrentValue),
            new("general", "\uE721", Strings.general_placeholder_title.CurrentValue, Strings.general_placeholder_desc.CurrentValue, general, "placeholder", Strings.search_placeholder.CurrentValue),
            new("general", "\uE77F", Strings.general_auto_paste_title.CurrentValue, Strings.general_auto_paste_desc.CurrentValue, general, "paste",
                Strings.general_auto_paste_media.CurrentValue, Strings.general_auto_paste_off.CurrentValue, Strings.general_auto_paste_all.CurrentValue),
            new("general", "\uE890", Strings.general_hide_title.CurrentValue, Strings.general_hide_desc.CurrentValue, general, "hide"),
            new("general", "\uE768", Strings.general_startup_title.CurrentValue, Strings.general_startup_desc.CurrentValue, general, "startup"),
            new("general", "\uE81C", Strings.general_clipboard_title.CurrentValue, Strings.general_clipboard_desc.CurrentValue, general, "clipboard", Strings.general_clipboard_clear.CurrentValue),
            new("hotkey", "\uE765", Strings.hotkey_change.CurrentValue, Strings.search_desc_change_hotkey.CurrentValue, hotkey, "main",
                Strings.hotkey_toggle_title.CurrentValue, Strings.hotkey_toggle_desc.CurrentValue),
            new("hotkey", "\uE765", Strings.hotkey_restore.CurrentValue, Strings.search_desc_restore_hotkey.CurrentValue, hotkey, "main"),
            new("hotkey", "\uE765", Strings.hotkey_commands.CurrentValue, Strings.hotkey_search.CurrentValue, hotkey, "commands", Strings.hotkey_assign.CurrentValue, Strings.hotkey_remove.CurrentValue),
            new("hotkey", "\uE765", Strings.hotkey_focus_title.CurrentValue, Strings.hotkey_focus_desc.CurrentValue, hotkey, "focus", "Tab"),
            new("hotkey", "\uE765", Strings.hotkey_move_title.CurrentValue, Strings.hotkey_move_desc.CurrentValue, hotkey, "move", "PageUp", "PageDown"),
            new("hotkey", "\uE765", Strings.hotkey_run_title.CurrentValue, Strings.hotkey_run_desc.CurrentValue, hotkey, "run", "Enter"),
            new("hotkey", "\uE765", Strings.hotkey_escape_title.CurrentValue, Strings.hotkey_escape_desc.CurrentValue, hotkey, "escape", "Esc"),
            new("extensions", "\uE8B7", Strings.extensions_install_local.CurrentValue, Strings.search_desc_install_local.CurrentValue, ext, "install"),
            new("extensions", "\uE72C", Strings.extensions_refresh.CurrentValue, Strings.plugins_filter.CurrentValue, ext, "reload"),
            new("extensions", "\uE713", Strings.plugins_settings.CurrentValue, Strings.extensions_menu.CurrentValue, ext),
            new("extensions", "\uE946", Strings.plugins_details.CurrentValue, Strings.search_desc_details.CurrentValue, ext),
            new("extensions", "\uE74C", Strings.common_uninstall.CurrentValue, Strings.search_desc_uninstall.CurrentValue, ext),
            new("store", "\uE72C", Strings.store_check_updates.CurrentValue, Strings.search_desc_store_updates.CurrentValue, store, "updates"),
            new("store", "\uE774", Strings.plugins_source.CurrentValue, Strings.search_desc_store_repo.CurrentValue, store, "source"),
            new("store", "\uE8B7", Strings.store_refresh.CurrentValue, Strings.search_desc_store_refresh.CurrentValue, store, "source"),
            new("store", "\uE713", Strings.store_versions.CurrentValue, Strings.store_readme.CurrentValue, store),
            new("data", "\uE8B7", Strings.data_config.CurrentValue, Strings.data_config_desc.CurrentValue, data, "config"),
            new("data", "\uE8B7", Strings.data_logs.CurrentValue, Strings.data_logs_desc.CurrentValue, data, "logs"),
            new("data", "\uE8B7", Strings.data_extensions.CurrentValue, Strings.data_extensions_desc.CurrentValue, data, "plugins"),
            new("data", "\uE8B7", Strings.data_plugin_data.CurrentValue, Strings.data_plugin_data_desc.CurrentValue, data, "plugins-data"),
            new("data", "\uE74D", Strings.data_temp.CurrentValue, Strings.data_temp_desc.CurrentValue, data, "temp"),
            new("data", "\uE8B7", Strings.data_heading.CurrentValue, Strings.data_open_data.CurrentValue, data, "root", Strings.data_copy_path.CurrentValue),
            new("about", "\uE756", Strings.about_runtime.CurrentValue, Strings.about_runtime_desc.CurrentValue, about, "runtime", ".NET"),
            new("about", "\uECAA", Strings.about_framework.CurrentValue, Strings.about_framework_desc.CurrentValue, about, "framework", "AwAUI"),
            new("about", "\uE74C", Strings.about_contract.CurrentValue, Strings.about_contract_desc.CurrentValue, about, "contract"),
            new("about", "\uE7F8", Strings.about_os.CurrentValue, Strings.about_os_desc.CurrentValue, about, "os"),
            new("about", "\uE72C", Strings.update_title.CurrentValue, Strings.update_manual.CurrentValue, about, "update"),
            new("about", "\uE946", Strings.about_copy.CurrentValue, Strings.search_desc_copy.CurrentValue, about, "copy"),
        };
        foreach (var plugin in PluginPages)
        {
            var info = plugin.Info;
            list.Add(new("plugin/" + info.Id, plugin.Glyph, info.Name, info.Description ?? "", ext) { Plugin = plugin });
        }
        return list;
    }

    private List<SearchItem>? _searchIndex;
    private List<SearchItem>? _searchResults;
    private List<SearchItem> SearchResults => _searchResults ??= FindSettings(_query.Trim());

    private void UpdateSearch(string query)
    {
        _navigation++;
        _target = null;
        _query = query;
        _searchResults = null;
        _selectedResult = 0;
        if (_searchScroll.Element is not null)
            _ = _searchScroll.ScrollTo(0, 0, ScrollAnimation.Instant);
    }

    private List<SearchItem> FindSettings(string term)
    {
        if (term.Length == 0) return [];
        var words = term.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return (_searchIndex ??= BuildSearchIndex())
            .Select(item => (Item: item, Score: item.Score(words)))
            .Where(pair => pair.Score > 0)
            .OrderByDescending(pair => pair.Score)
            .Select(pair => pair.Item)
            .ToList();
    }

    private string SearchSummary => SearchResults.Count > 0
        ? string.Format(Strings.settings_found.CurrentValue, SearchResults.Count)
        : Strings.settings_search_results.CurrentValue;

    private void OnSearchInput(string value) { UpdateSearch(value); Invalidate(); }

    private void ClearSearch()
    {
        OnSearchInput("");
        _searchRef.Current?.Focus();
    }

    private string SearchRowClass(int index) =>
        $"xt-search-result-row{(index == _selectedResult ? " is-selected" : "")}{(index == SearchResults.Count - 1 ? " last" : "")}";

    private void OnSearchKeyDown(KeyEvent e)
    {
        if (e.IsComposing || e.Key is not ("Enter" or "ArrowUp" or "ArrowDown") || SearchResults.Count == 0) return;
        e.PreventDefault();
        e.StopPropagation();
        if (e.Key == "Enter")
        {
            OpenResult(SearchResults[_selectedResult]);
            return;
        }

        _selectedResult = Math.Clamp(_selectedResult + (e.Key == "ArrowDown" ? 1 : -1), 0, SearchResults.Count - 1);
        Invalidate();
        Root?.RequestAfterLayout(() =>
        {
            if (IsMounted && IsSearching && _resultsCard.Current is { } rows && _selectedResult < rows.ChildCount)
                _ = _searchScroll.ScrollIntoView(rows.Children[_selectedResult], ScrollAlignment.Nearest);
        });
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
            if (Root?.FocusManager.FocusedElement is InputElement { Value.Length: > 0 } field &&
                field.HasClass("xt-search-input") && field != _searchRef.Current)
                return;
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
            if (_searchRef.Current is InputElement field)
            {
                field.Focus();
                field.SelectAll();
            }
        }
    }
}

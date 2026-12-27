using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAvalonia.UI.Controls;
using Microsoft.Extensions.Logging;
using XTools.Core;
using XTools.Core.Plugins;
using XTools.Core.Settings;
using XTools.Core.Store;
using XTools.Localization;
using XTools.Platform;
using XTools.ViewModels;

namespace XTools.Views.Settings;

/// <summary>
/// 设置窗口：玻璃窗壳、左侧导航与通用设置、快捷键、扩展、商店、数据、关于页面。
/// The settings window: a glass shell with sidebar navigation and pages for general settings, hotkeys,
/// extensions, the store, data, and about.
/// </summary>
public sealed partial class SettingsWindow : Window
{
    private SettingsSearchEntry[] _searchEntries = [];

    private static string NavTitle(string tag) => tag switch
    {
        "hotkey" => Strings.settings_nav_hotkey.CurrentValue,
        "extensions" => Strings.settings_nav_extensions.CurrentValue,
        "store" => Strings.settings_nav_store.CurrentValue,
        "data" => Strings.settings_nav_data.CurrentValue,
        "about" => Strings.settings_nav_about.CurrentValue,
        _ => Strings.settings_nav_general.CurrentValue,
    };

    private readonly Dictionary<string, Control> _pages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Func<Control>> _pageFactories = new(StringComparer.Ordinal);
    private readonly List<SettingsSearchEntry> _searchResults = [];
    private readonly PluginManager _plugins;
    private readonly IconService _icons;
    private bool _selectingPage;
    private const string PluginPrefix = "plugin/";
    private GeneralPage? _generalPage;

    /// <summary>
    /// 创建设置窗口。
    /// Creates the settings window.
    /// </summary>
    /// <param name="settings">
    /// 设置服务。
    /// The settings service.
    /// </param>
    /// <param name="plugins">
    /// 扩展管理器。
    /// The plugin manager.
    /// </param>
    /// <param name="store">
    /// 扩展商店服务。
    /// The store service.
    /// </param>
    /// <param name="icons">
    /// 图标服务。
    /// The icon service.
    /// </param>
    /// <param name="paths">
    /// 数据目录。
    /// The application data paths.
    /// </param>
    /// <param name="applyHotkey">
    /// 应用热键的回调。
    /// The callback that applies a hotkey.
    /// </param>
    /// <param name="applyTheme">
    /// 应用主题的回调。
    /// The callback that applies a theme.
    /// </param>
    /// <param name="applyAccent">
    /// 应用强调色的回调。
    /// The callback that applies an accent color.
    /// </param>
    /// <param name="applyOpacity">
    /// 应用启动器透明度的回调。
    /// The callback that applies the launcher opacity.
    /// </param>
    /// <param name="clearClipboardHistory">
    /// 清空剪贴板历史的回调。
    /// Callback that clears clipboard history.
    /// </param>
    /// <param name="loggerFactory">
    /// 日志工厂。
    /// The logger factory.
    /// </param>
    /// <param name="executablePath">
    /// 当前可执行文件路径。
    /// The path of the current executable.
    /// </param>
    public SettingsWindow(
        SettingsService settings,
        PluginManager plugins,
        StoreService store,
        IconService icons,
        AppPaths paths,
        Func<string, string?> applyHotkey,
        Action<AppThemeMode> applyTheme,
        Action<string> applyAccent,
        Action<double> applyOpacity,
        Func<Task> clearClipboardHistory,
        ILoggerFactory loggerFactory,
        string executablePath,
        HotkeyService? hotkeys = null,
        Action? syncHotkeys = null)
    {
        _plugins = plugins;
        _icons = icons;
        InitializeComponent();
        NavigationRepeaterPeer.Attach(Nav);
        SvgIconRenderer.ApplyHostIcon(BrandIcon, 96);

        _searchEntries = BuildSearchEntries();

        // 页面按需创建：设置窗口每次打开都重建所有页面会重复构造视图模型、图标与列表，实际只看其中一页。
        // Pages are created on demand: rebuilding all pages on every open duplicated view models, icons, and
        // lists while only one page is actually viewed.
        _pageFactories["general"] = () =>
        {
            var page = new GeneralPage(
                new GeneralPageViewModel(
                    settings,
                    applyTheme,
                    applyAccent,
                    applyOpacity,
                    executablePath,
                    clearClipboardHistory));
            page.HotkeyRequested += (_, _) => SelectPage("hotkey");
            _generalPage = page;
            return page;
        };
        _pageFactories["hotkey"] = () => new HotkeyPage(new HotkeyPageViewModel(
            settings, applyHotkey, () => plugins.Commands, hotkeys is null ? null : hotkeys.Bind,
            hotkeys is null ? null : hotkeys.IsActive, syncHotkeys, hotkeys?.CurrentGesture));
        _pageFactories["extensions"] = () =>
        {
            var page = new ExtensionsPage(
                new ExtensionsPageViewModel(plugins, icons, loggerFactory.CreateLogger<ExtensionsPageViewModel>()));
            page.PluginRequested += id => SelectPage(PluginPrefix + id);
            page.StoreRequested += () => SelectPage("store");
            return page;
        };
        _pageFactories["store"] = () => new StorePage(
            new StorePageViewModel(store, plugins, settings, icons, loggerFactory.CreateLogger<StorePageViewModel>()));
        _pageFactories["data"] = () => new DataPage(new DataPageViewModel(paths, plugins));
        _pageFactories["about"] = () => new AboutPage(new AboutPageViewModel(paths));

        // 导航由 FluentAvalonia NavigationView 提供；页面标记写在每个 item 的 Tag 上。
        // Navigation is a FluentAvalonia NavigationView; each item carries its page tag.
        plugins.CommandsChanged += OnPluginsChanged;
        SyncPluginItems();
        SelectPage("general");

        KeyDown += OnWindowKeyDown;
        Opened += OnWindowOpened;

        // 占位文字在失焦时写入；关闭窗口时补一次，避免只修改后直接关闭而丢失。
        // The placeholder is persisted on focus loss; flush on close so editing and closing immediately still saves.
        Closing += (_, _) => _generalPage?.ViewModel.ApplyPlaceholder();
        Closed += (_, _) =>
        {
            plugins.CommandsChanged -= OnPluginsChanged;
            _generalPage?.ViewModel.Dispose();
            if (_pages.GetValueOrDefault("about") is AboutPage about)
            {
                about.ViewModel.CancelDownload();
            }
            LocalizationHost.CultureChanged -= OnCultureChanged;
        };

        Title = Strings.settings_title.CurrentValue;
        LocalizationHost.CultureChanged += OnCultureChanged;
    }

    /// <summary>
    /// 设置窗口内容根元素，供开发期截图使用。
    /// The root content element of the settings window, used for development-time screenshots.
    /// </summary>
    public Control RootElement => (Control)Content!;

    /// <summary>
    /// 开发期切换到指定页面。
    /// Switches to a page during development.
    /// </summary>
    /// <param name="tag">
    /// 页面标记：general、hotkey、extensions、store、data 或 about。
    /// The page tag: general, hotkey, extensions, store, data, or about.
    /// </param>
    public void SelectPage(string tag)
    {
        var item = FindNavItem(tag) ?? FindNavItem("general");
        if (item is null)
        {
            return;
        }

        ClearSearch();
        if (tag.StartsWith(PluginPrefix, StringComparison.Ordinal))
            FindNavItem("extensions")!.IsExpanded = true;
        _selectingPage = true;
        try
        {
            Nav.SelectedItem = item;
        }
        finally
        {
            _selectingPage = false;
        }
        ShowPage(TagOf(item) ?? "general");
    }

    private void OnPluginsChanged(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (IsVisible) SyncPluginItems();
        });

    private void SyncPluginItems()
    {
        var parent = FindNavItem("extensions")!;
        var items = parent.MenuItems;
        var selected = ShowCurrentPageTag();
        var infos = _plugins.GetPluginInfos()
            .Where(info => info.HasSettings || PluginReadme.Find(info.InstallDirectory) is not null)
            .ToArray();
        var tags = infos.Select(p => PluginPrefix + p.Id).ToHashSet();
        if (selected?.StartsWith(PluginPrefix, StringComparison.Ordinal) == true && !tags.Contains(selected))
            SelectPage("extensions");
        foreach (var old in items.OfType<FANavigationViewItem>().Where(i => !tags.Contains(TagOf(i)!)).ToArray())
            items.Remove(old);

        foreach (var info in infos)
        {
            var tag = PluginPrefix + info.Id;
            var item = FindNavItem(tag);
            if (item is null)
            {
                item = new FANavigationViewItem { Tag = tag };
                items.Add(item);
            }
            item.Content = info.Name;
            item.IconSource = new FAFontIconSource { Glyph = "\uE74C", FontFamily = new("Segoe MDL2 Assets") };
            _ = SetIconAsync(item, info.IconPath);
            if (tag == selected) ShowPage(tag);
        }
    }

    private async Task SetIconAsync(FANavigationViewItem item, string? path)
    {
        if (path is not null && await _icons.GetAsync(path, 32) is { } image)
            item.IconSource = new FAImageIconSource { Source = image };
    }

    private FANavigationViewItem? FindNavItem(string tag) =>
        tag.StartsWith(PluginPrefix, StringComparison.Ordinal)
            ? FindNavItem("extensions")!.MenuItems.OfType<FANavigationViewItem>().FirstOrDefault(i => TagOf(i) == tag)
            : Nav.MenuItems.OfType<FANavigationViewItem>()
            .FirstOrDefault(item => string.Equals(TagOf(item), tag, StringComparison.Ordinal));

    private static string? TagOf(FANavigationViewItem item) => item.Tag as string;

    private string? ShowCurrentPageTag() => Nav.SelectedItem is FANavigationViewItem item ? TagOf(item) : null;

    /// <summary>
    /// 开发期设置搜索文本。
    /// Sets the settings search text during development.
    /// </summary>
    /// <param name="text">
    /// 搜索文本。
    /// The search text.
    /// </param>
    public void SetSearchText(string text) => SearchInput.Text = text;

    private void OnWindowOpened(object? sender, EventArgs e) => SearchInput.Focus();

    private void OnTopBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.Handled && !SearchInput.IsPointerOver &&
            e.Source is not Button && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            e.Handled = true;
            if (e.ClickCount == 2)
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            else
                BeginMoveDrag(e);
        }
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    internal void RefreshHotkeys()
    {
        if (_pages.TryGetValue("hotkey", out var page) && page is HotkeyPage hotkeys)
            hotkeys.ViewModel.RefreshCommands();
    }

    internal bool CaptureHotkey(string gesture)
    {
        if (!IsActive || !PageHost.IsVisible || PageHost.Content is not HotkeyPage { ViewModel.IsRecording: true } page)
            return false;

        page.ViewModel.CommitRecording(gesture);
        return true;
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
        {
            return;
        }

        if (!string.IsNullOrEmpty(SearchInput.Text))
        {
            ClearSearch();
            e.Handled = true;
            return;
        }

        if (_pages.TryGetValue("hotkey", out var page) && page is HotkeyPage { ViewModel.IsRecording: true })
        {
            return;
        }

        Close();
        e.Handled = true;
    }

    private void OnNavSelectionChanged(object? sender, FANavigationViewSelectionChangedEventArgs e)
    {
        if (!_selectingPage && e.SelectedItem is FANavigationViewItem item && TagOf(item) is { } tag)
        {
            ClearSearch();
            ShowPage(tag);
        }
    }

    private void ShowPage(string tag)
    {
        var plugin = tag.StartsWith(PluginPrefix, StringComparison.Ordinal)
            ? _plugins.GetPluginInfo(tag[PluginPrefix.Length..]) : null;
        if (GetPage(plugin is null ? tag : "extensions") is { } page)
        {
            // 标题按页面标记取本地化文案：NavigationViewItem.Content 在由代码选中时可能尚未求值。
            // The title comes from the page tag: a NavigationViewItem's Content binding may not be resolved yet
            // when it is selected from code, so the title is written here instead of bound.
            PageTitle.Text = plugin?.Name ?? NavTitle(tag);
            if (page is ExtensionsPage extensions)
                extensions.ShowPlugin(plugin is null ? null : new PluginRowViewModel(plugin, _icons));
            PageTitle.IsVisible = page is not ExtensionsPage { ShowsReadme: true };
            if (PageHost.Content is HotkeyPage previous)
                previous.ViewModel.CancelRecording();
            PageHost.Content = page;
            PageHost.IsVisible = true;
            SearchResultsHost.IsVisible = false;

            // 每次切页从顶部开始显示，避免复用页面时保留上一次的滚动位置。
            // Every page starts at the top so cached pages do not keep an old scroll offset.
            ResetPageScroll(page);
            Dispatcher.UIThread.Post(() => ResetPageScroll(page), DispatcherPriority.Background);
        }
    }

    private static void ResetPageScroll(Control page)
    {
        if (page is ScrollViewer root)
        {
            root.Offset = default;
        }

        foreach (var scroller in page.GetVisualDescendants().OfType<ScrollViewer>())
        {
            scroller.Offset = default;
        }
    }

    /// <summary>
    /// 取得页面，首次访问时创建并缓存。
    /// Gets a page, creating and caching it on first access.
    /// </summary>
    private Control? GetPage(string tag)
    {
        if (_pages.TryGetValue(tag, out var page))
        {
            return page;
        }

        if (!_pageFactories.TryGetValue(tag, out var factory))
        {
            return null;
        }

        page = factory();
        _pages[tag] = page;
        return page;
    }

    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e) =>
        RunSearch(SearchInput.Text?.Trim() ?? string.Empty);

    /// <summary>
    /// 执行设置搜索；语言切换后重新执行一次以刷新结果文案。
    /// Runs the settings search; re-run after a language switch to refresh the result text.
    /// </summary>
    /// <param name="query">
    /// 搜索文本。
    /// The search text.
    /// </param>
    private void RunSearch(string query)
    {
        if (query.Length == 0)
        {
            SearchResultsHost.IsVisible = false;
            PageHost.IsVisible = true;
            return;
        }

        _searchResults.Clear();
        foreach (var entry in _searchEntries)
        {
            if (entry.Matches(query))
            {
                _searchResults.Add(entry);
            }
        }

        SearchResultsList.ItemsSource = null;
        SearchResultsList.ItemsSource = _searchResults;
        SearchResultsList.SelectedIndex = -1;
        SearchSummary.Text = _searchResults.Count == 0
            ? Strings.settings_search_results.CurrentValue
            : string.Format(Strings.settings_found.CurrentValue, _searchResults.Count);
        SearchEmpty.IsVisible = _searchResults.Count == 0;
        SearchEmpty.Text = Strings.settings_no_results.CurrentValue;
        PageHost.IsVisible = false;
        SearchResultsHost.IsVisible = true;
    }

    /// <summary>
    /// 语言切换后重建导航与搜索索引，并刷新当前页面的代码文案。
    /// Rebuilds navigation and the search index after a language switch, and refreshes code-generated
    /// text on the current page.
    /// </summary>
    private void OnCultureChanged(object? sender, EventArgs e)
    {
        _searchEntries = BuildSearchEntries();
        Title = Strings.settings_title.CurrentValue;
        if (ShowCurrentPageTag() is { } currentTag)
        {
            PageTitle.Text = NavTitle(currentTag);
        }
        SyncPluginItems();
        foreach (var page in _pages.Values)
        {
            switch (page)
            {
                case GeneralPage general:
                    general.ViewModel.RefreshLocalization();
                    break;
                case HotkeyPage hotkey:
                    hotkey.ViewModel.RefreshLocalization();
                    break;
                case ExtensionsPage extensions:
                    extensions.ViewModel.RefreshLocalization();
                    break;
                case StorePage store:
                    store.ViewModel.RefreshLocalization();
                    break;
                case DataPage data:
                    data.ViewModel.RefreshLocalization();
                    break;
                case AboutPage about:
                    about.ViewModel.RefreshLocalization();
                    break;
            }
        }

        RunSearch(SearchInput.Text?.Trim() ?? string.Empty);
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _searchResults.Count > 0)
        {
            var entry = _searchResults[0];
            SelectPage(entry.Tag);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && !string.IsNullOrEmpty(SearchInput.Text))
        {
            ClearSearch();
            e.Handled = true;
        }
    }

    private void OnSearchResultSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (SearchResultsList.SelectedItem is SettingsSearchEntry entry)
        {
            SelectPage(entry.Tag);
        }
    }

    private void ClearSearch()
    {
        if (!string.IsNullOrEmpty(SearchInput.Text))
        {
            SearchInput.Text = string.Empty;
        }

        SearchResultsList.ItemsSource = null;
        SearchResultsList.ItemsSource = _searchResults;
        SearchResultsList.SelectedIndex = -1;
        SearchResultsHost.IsVisible = false;
        PageHost.IsVisible = true;
    }

    private SettingsSearchEntry[] BuildSearchEntries() =>
    [
        e(Strings.general_hotkey_title, Strings.general_hotkey_desc, "general", "\uE765", "热键 快捷键 hotkey keyboard"),
        e(Strings.general_opacity_title, Strings.general_opacity_desc, "general", "\uE7A3", "透明 背景 opacity"),
        e(Strings.general_theme_title, Strings.general_theme_desc, "general", "\uE790", "浅色 深色 主题 theme dark light"),
        e(Strings.general_accent_title, Strings.general_accent_desc, "general", "\uE790", "颜色 强调色 accent color"),
        e(Strings.general_language_title, Strings.general_language_desc, "general", "\uE774", "语言 中文 英文 language chinese english"),
        e(Strings.general_placeholder_title, Strings.general_placeholder_desc, "general", "\uE8FD", "占位 placeholder"),
        e(Strings.general_auto_paste_title, Strings.general_auto_paste_desc, "general", "\uE77F", "剪贴板 粘贴 clipboard paste"),
        e(Strings.general_clipboard_title, Strings.general_clipboard_desc, "general", "\uE77F", "剪贴板 历史 clipboard history"),
        e(Strings.general_hide_title, Strings.general_hide_desc, "general", "\uE8A7", "失焦 隐藏 focus hide"),
        e(Strings.general_startup_title, Strings.general_startup_desc, "general", "\uE7E8", "启动 开机 startup"),
        e(Strings.hotkey_commands, Strings.hotkey_search, "hotkey", "\uE765", "插件命令 热键 快捷键 plugin command hotkey"),
        e(Strings.hotkey_change, Strings.search_desc_change_hotkey, "hotkey", "\uE765", "热键 录制 hotkey record"),
        e(Strings.hotkey_restore, Strings.search_desc_restore_hotkey, "hotkey", "\uE777", "热键 默认 default"),
        e(Strings.extensions_install_local, Strings.search_desc_install_local, "extensions", "\uE74C", "插件 安装 本地 plugin install"),
        e(Strings.extensions_toggle, Strings.search_desc_toggle, "extensions", "\uE74C", "插件 启用 禁用 enable disable"),
        e(Strings.extensions_menu_reload, Strings.search_desc_reload, "extensions", "\uE72C", "插件 重载 reload"),
        e(Strings.extensions_menu_rollback, Strings.search_desc_rollback, "extensions", "\uE7A7", "插件 版本 回滚 rollback version"),
        e(Strings.extensions_menu_uninstall, Strings.search_desc_uninstall, "extensions", "\uE74D", "插件 卸载 删除 uninstall"),
        e(Strings.extensions_readme, Strings.search_desc_readme, "extensions", "\uE8A5", "插件 文档 readme"),
        e(Strings.extensions_menu_details, Strings.search_desc_details, "extensions", "\uE9D9", "插件 诊断 命令 diagnostics commands"),
        e(Strings.store_repo_name, Strings.search_desc_store_repo, "store", "\uE719", "商店 仓库 地址 store repository"),
        e(Strings.store_refresh, Strings.search_desc_store_refresh, "store", "\uE72C", "商店 刷新 同步 store refresh sync"),
        e(Strings.store_check_updates, Strings.search_desc_store_updates, "store", "\uE896", "商店 更新 update"),
        e(Strings.common_install, Strings.search_desc_install, "store", "\uE896", "商店 安装 install"),
        e(Strings.data_open_data, Strings.search_desc_data, "data", "\uE838", "文件 路径 数据 data folder"),
        e(Strings.data_config, Strings.search_desc_config, "data", "\uE838", "设置 配置 config"),
        e(Strings.data_logs, Strings.search_desc_logs, "data", "\uE838", "日志 排错 logs"),
        e(Strings.update_title, Strings.update_manual, "about", "\uE895", "更新 升级 update upgrade"),
        e(Strings.about_runtime, Strings.search_desc_version, "about", "\uE946", "版本 关于 version about"),
        e(Strings.about_copy, Strings.search_desc_copy, "about", "\uE8C8", "诊断 复制 diagnostics copy"),
    ];

    private static SettingsSearchEntry e(
        Echoes.TranslationUnit title,
        Echoes.TranslationUnit detail,
        string tag,
        string glyph,
        string keywords) => new()
        {
            Title = title.CurrentValue,
            Detail = detail.CurrentValue,
            PageTitle = NavTitle(tag),
            Tag = tag,
            Glyph = glyph,
            Keywords = keywords,
        };
}

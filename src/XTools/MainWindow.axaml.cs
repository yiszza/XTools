using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using XTools.Contracts;
using XTools.Core;
using XTools.Core.Plugins;
using XTools.Core.Settings;
using XTools.Core.Store;
using XTools.Localization;
using XTools.Platform;
using XTools.ViewModels;
using XTools.Views.Settings;
using TrayIcon = XTools.Platform.TrayIcon;

namespace XTools;

/// <summary>
/// 主窗口：搜索、命令条、结果列表、布局挂载与窗口生命周期。
/// Main window: search, command strip, result list, layout mounting, and window lifecycle.
/// </summary>
public partial class MainWindow : Window, IWindowActions
{
    private readonly MainViewModel _viewModel;
    private readonly PluginManager _plugins;
    private readonly SettingsService _settings;
    private readonly StoreService _store;
    private readonly AppPaths _paths;
    private readonly ClipboardService _clipboard;
    private readonly ClipboardHistoryService _clipboardHistory;
    private readonly IconService _icons;
    private readonly ILogger<MainWindow> _logger;
    private readonly ILoggerFactory _loggerFactory;
    private readonly WindowService _windowService;
    private readonly MemoryOptimizer _memory;
    private readonly HotkeyService _hotkeys;
    private readonly HotkeyPreferenceSync _hotkeySync;
    private readonly TrayIcon _tray;
    private readonly DispatcherTimer _toastTimer;
    private readonly DispatcherTimer _idleReleaseTimer;

    /// <summary>
    /// 隐藏多久后释放可重建的界面集合与图标缓存。隐藏 30 秒内重新呼出仍走热路径，
    /// 长时间驻留托盘才把集合交还 GC——按次释放会让每次呼出都多花约 100 毫秒重建首页。
    /// How long the window stays hidden before rebuildable UI collections and the icon cache are released. Re-showing
    /// within 30 seconds stays on the hot path; only a longer tray stay hands the collections back to the GC, because
    /// releasing on every hide added about 100 ms of home-page rebuild to each show.
    /// </summary>
    public const int IdleReleaseDelayMilliseconds = 30_000;

    private volatile SettingsWindow? _settingsWindow;
    private volatile bool _welcomeOpen;
    private bool _commandHotkeysEnabled;
    private int _launcherPreservingHotkeys;
    private bool _exiting;
    private bool _preparedForExit;
    private int _clipboardCheckRunning;
    private string _lastSearchText = string.Empty;
    private uint _lastClipboardSequence;
    private bool _hasClipboardBaseline;

    /// <summary>
    /// 创建主窗口。
    /// Creates the main window.
    /// </summary>
    /// <param name="viewModel">
    /// 主视图模型。
    /// The main view model.
    /// </param>
    /// <param name="plugins">
    /// 扩展管理器。
    /// The plugin manager.
    /// </param>
    /// <param name="settings">
    /// 设置服务。
    /// The settings service.
    /// </param>
    /// <param name="store">
    /// 扩展商店服务。
    /// The store service.
    /// </param>
    /// <param name="clipboard">
    /// 剪贴板服务。
    /// The clipboard service.
    /// </param>
    /// <param name="icons">
    /// 图标服务。
    /// The icon service.
    /// </param>
    /// <param name="paths">
    /// 应用数据目录。
    /// The application data paths.
    /// </param>
    /// <param name="logger">
    /// 日志记录器。
    /// The logger.
    /// </param>
    /// <param name="loggerFactory">
    /// 日志工厂。
    /// The logger factory.
    /// </param>
    /// <param name="memory">
    /// 空载内存优化器。
    /// The idle memory optimizer.
    /// </param>
    public MainWindow(
        MainViewModel viewModel,
        PluginManager plugins,
        SettingsService settings,
        StoreService store,
        ClipboardService clipboard,
        ClipboardHistoryService clipboardHistory,
        IconService icons,
        AppPaths paths,
        ILogger<MainWindow> logger,
        ILoggerFactory loggerFactory,
        MemoryOptimizer memory
    )
    {
        InitializeComponent();

        _viewModel = viewModel;
        _plugins = plugins;
        _settings = settings;
        _store = store;
        _clipboard = clipboard;
        _clipboardHistory = clipboardHistory;
        _icons = icons;
        _paths = paths;
        // 静态事件 + 主窗口单例：两者同生共死，故不退订；若将来支持重建主窗口，必须先退订这两个订阅。
        // A static event with a singleton window: both live for the process lifetime, so no unsubscribe is needed.
        // If the main window ever becomes recreatable, these two subscriptions must be removed first.
        ThemeService.AccentChanged += OnAccentChanged;
        _logger = logger;
        _loggerFactory = loggerFactory;

        DataContext = viewModel;
        SearchBar.OpenSettingsRequested = OpenSettings;
        ActualThemeVariantChanged += (_, _) => ApplyThemeAppearance();

        _windowService = new WindowService(
            this,
            loggerFactory.CreateLogger<WindowService>(),
            memory
        );
        _memory = memory;
        memory.ShouldTrim = () => _settingsWindow is null && !_welcomeOpen;
        _hotkeys = new HotkeyService(this, loggerFactory.CreateLogger<HotkeyService>());
        _tray = new TrayIcon(
            Path.Combine(AppContext.BaseDirectory, "Assets", "XTools.ico"),
            loggerFactory.CreateLogger<TrayIcon>()
        );

        // 注册成功才写回设置：设置页随后从快照读到的就是真正生效的新快捷键。
        // Persist only after a successful registration, so the settings page reads the effective hotkey back from the snapshot.
        _hotkeySync = new HotkeyPreferenceSync(_hotkeys, _settings, _tray.UpdateTooltip);

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            Toast.IsVisible = false;
        };

        viewModel.Actions = this;
        viewModel.UiCommandRequested += OnUiCommandRequested;
        LayoutHost.ContentHeightChanged += FitLayoutHeight;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;

        _plugins.CommandsChanged += OnPluginCommandsChanged;
        _plugins.PluginAutoDisabled += OnPluginAutoDisabled;
        _plugins.CloseLayoutsAsync = CloseLayoutsForPluginAsync;

        _hotkeys.Pressed += OnHotkeyPressed;
        _hotkeys.CommandPressed += OnCommandHotkey;
        _hotkeys.Capture = gesture => _settingsWindow?.CaptureHotkey(gesture) == true;
        _tray.Clicked += OnTrayClicked;
        _tray.ShowRequested += OnTrayShowRequested;
        _tray.SettingsRequested += OnTraySettingsRequested;
        _tray.ExitRequested += OnTrayExitRequested;
        _windowService.ToastRequested += (_, message) => ShowToast(message);

        // 隐藏到托盘 30 秒后释放可重建的界面集合与图标缓存；显示时由 ShowWindow 里的 RestoreIdleResources 重建。
        // Releases rebuildable UI collections and the icon cache 30 seconds after hiding to the tray; ShowWindow
        // restores them through RestoreIdleResources.
        _idleReleaseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(IdleReleaseDelayMilliseconds) };
        _idleReleaseTimer.Tick += (_, _) =>
        {
            _idleReleaseTimer.Stop();
            if (!_windowService.IsVisible && _settingsWindow is null && !_welcomeOpen)
            {
                _viewModel.ReleaseIdleResources();
            }
        };
        _windowService.Hidden += (_, _) =>
        {
            if (_preparedForExit || _exiting)
                return;

            _idleReleaseTimer.Stop();
            _idleReleaseTimer.Start();
        };
        _windowService.Shown += (_, _) => _idleReleaseTimer.Stop();

        // 语言跟随设置变化；切换后重建首页与命令条文字，托盘菜单同步刷新。
        // The language follows settings changes; after a switch the home page, command strip text,
        // and tray menu are refreshed.
        _settings.Changed += OnSettingsChangedForLocalization;
        LocalizationHost.CultureChanged += OnCultureChanged;

        Deactivated += OnWindowDeactivated;
        Closing += OnWindowClosing;
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnWindowPointerPressed, RoutingStrategies.Bubble);
        // 右键菜单粘贴与 Shift+Insert 不经过窗口的 Ctrl+V 隧道处理，单独拦截非单行文本内容。
        // Context-menu paste and Shift+Insert bypass the window's Ctrl+V tunnel handling, so intercept
        // non-single-line content here as well.
        SearchBar.SearchInput.PastingFromClipboard += OnSearchPastingFromClipboard;
    }

    /// <summary>
    /// 由第二个实例或托盘菜单请求显示窗口。
    /// Shows the window when requested by a second instance or the tray menu.
    /// </summary>
    public void ShowFromExternal() => ShowWindow();

    /// <summary>
    /// 由内置扩展请求打开设置窗口。
    /// Opens the settings window when requested by a built-in plugin.
    /// </summary>
    public void OpenSettingsFromHost() => OpenSettings();

    /// <summary>
    /// 首次启动时显示欢迎页。
    /// Shows the welcome page on the first run.
    /// </summary>
    public void ShowWelcomeIfNeeded()
    {
        if (_settings.Snapshot().WelcomeShown)
        {
            return;
        }

        var welcome = new WelcomeWindow(_settings, _hotkeys.CurrentGesture, OpenSettings, () => ShowWindow(checkClipboard: false));
        _welcomeOpen = true;
        welcome.Closed += (_, _) =>
        {
            _welcomeOpen = false;
            ScheduleTrayIdle();
        };
        welcome.Show();
        welcome.Activate();
    }

    // 预热和关闭辅助窗口都不会触发启动器的 Hidden 事件。
    // Warm-up and closing auxiliary windows do not raise the launcher's Hidden event.
    private void ScheduleTrayIdle()
    {
        if (_preparedForExit || _exiting || _windowService.IsVisible || _settingsWindow is not null || _welcomeOpen)
        {
            return;
        }

        _idleReleaseTimer.Stop();
        _idleReleaseTimer.Start();
        _memory.OnWindowHidden();
    }

    /// <summary>
    /// 初始化窗口、热键与托盘。
    /// Initializes the window, hotkeys, and tray.
    /// </summary>
    /// <returns>
    /// 表示初始化完成的任务。
    /// A task that represents initialization completion.
    /// </returns>
    public async Task InitializeAsync()
    {
        // 图标按当前 DPI 取物理像素；跨屏缩放变化时缓存键随像素尺寸重新计算。
        // Icons are fetched at the current DPI; when the scale changes the cache key follows the new pixel size.
        _icons.ScalingProvider = () => RenderScaling > 0 ? RenderScaling : 1.0;
        await _viewModel.InitializeAsync().ConfigureAwait(true);
        _windowService.Initialize();
        Screens.Changed += OnLayoutWorkAreaChanged;
        ScalingChanged += OnLayoutWorkAreaChanged;

        // 先创建窗口句柄但不激活窗口：避免启动时闪烁，也避免登录自启时抢走用户正在输入的焦点。
        // Create the window handle without activating it: avoids a flash at startup and keeps logon autostart from
        // stealing focus from whatever the user is typing.
        Opacity = 0;
        _windowService.WarmUp();
        ScheduleTrayIdle();
        Opacity = 1;

        ApplyThemeAppearance();
        ApplyLauncherOpacity(_settings.Snapshot().LauncherOpacity);

        var launchArguments = Environment.GetCommandLineArgs();
        var skipHotkey = launchArguments.Contains("--no-hotkey", StringComparer.Ordinal);
        var skipTray = launchArguments.Contains("--no-tray", StringComparer.Ordinal);

        if (!skipHotkey)
        {
            var configured = _settings.Snapshot().Hotkey;
            if (!_hotkeys.TryApply(configured, out var error))
            {
                var fallbackApplied = false;
                foreach (var fallback in new[] { "Alt+Space", "Ctrl+Alt+Space" })
                {
                    if (string.Equals(fallback, configured, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (_hotkeys.TryApply(fallback, out _))
                    {
                        // 只为本次会话回退，不改写用户设置；下次启动仍优先尝试用户配置的热键。
                        // Fall back for this session only without overwriting user settings; the next startup still tries the configured hotkey first.
                        fallbackApplied = true;
                        ShowToast(string.Format(Strings.toast_hotkey_replaced.CurrentValue, error, _hotkeys.CurrentGesture));
                        break;
                    }
                }

                if (!fallbackApplied)
                {
                    ShowToast(error ?? Strings.toast_hotkey_failed.CurrentValue);
                }
            }
        }

        _commandHotkeysEnabled = !skipHotkey;
        RefreshCommandHotkeys();

        if (!skipTray)
        {
            _tray.UpdateTooltip(_hotkeys.CurrentGesture);
            _tray.Show();
        }

        UpdateWindowHeight();
    }

    /// <summary>
    /// 按当前主题应用窗口文字颜色与 Fluent 平面页底。
    /// Applies the window text color and the flat Fluent page backdrop for the current theme.
    /// </summary>
    private void ApplyThemeAppearance()
    {
        var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        Foreground = dark ? Brushes.White : Brushes.Black;
        SearchBar.SearchInput.Foreground = dark
            ? Brushes.White
            : new SolidColorBrush(Color.Parse("#1A1A1A"));

        // 输入框选中与光标跟随强调色，而不是系统蓝。
        // The search box selection and caret follow the accent instead of the system blue.
        var accent = ThemeService.CurrentAccent;
        SearchBar.SearchInput.SelectionBrush = new SolidColorBrush(
            Color.FromArgb(dark ? (byte)92 : (byte)64, accent.R, accent.G, accent.B)
        );
        SearchBar.SearchInput.SelectionForegroundBrush = dark ? Brushes.White : Brushes.Black;
        SearchBar.SearchInput.CaretBrush = new SolidColorBrush(accent);

        // 仅背景层着色，避免下方实色遮挡透明效果。
        // Keep the tint on a single layer so a solid backing cannot mask its opacity.
        GradientLayer.Background = new SolidColorBrush(
            dark ? Color.Parse("#202020") : Color.Parse("#F3F3F3")
        );
    }

    /// <summary>
    /// 应用启动器背景的不透明度；文字与图标保持完全清晰。
    /// Applies the launcher background opacity while keeping text and icons fully opaque.
    /// </summary>
    /// <param name="opacity">
    /// 不透明度，0.55–1.0。
    /// Opacity from 0.55 to 1.0.
    /// </param>
    private void ApplyLauncherOpacity(double opacity) =>
        GradientLayer.Opacity = Math.Clamp(opacity, 0.55, 1.0);

    /// <summary>
    /// 按首页或搜索结果状态调整窗口内容区高度。
    /// Adjusts the window content height for the home page or the search result state.
    /// </summary>
    private void UpdateWindowHeight()
    {
        // 布局打开时尺寸由布局测量决定，不被搜索结果状态覆盖。
        // While a layout is open, its size comes from layout measurement, not the search result state.
        if (_layoutSession is not null)
        {
            return;
        }

        if (_viewModel.IsHomeVisible)
        {
            _windowService.SetContentHeight(_viewModel.HomeContentHeight, animate: false);
        }
        else
        {
            // EstimatedListHeight 已经包含顶部动作/应用行；这里不再重复加命令条高度。
            // EstimatedListHeight already includes the top action/app row, so the command strip height is not added again here.
            _windowService.SetSearchContentHeight(
                _viewModel.EstimatedListHeight,
                showCommandStrip: false
            );
        }
    }

    /// <summary>
    /// 显示窗口并聚焦搜索框。
    /// Shows the window and focuses the search box.
    /// </summary>
    public void ShowWindow() => ShowWindow(checkClipboard: true);

    private void ShowWindow(bool checkClipboard)
    {
        var wasVisible = _windowService.IsVisible;
        _viewModel.RestoreIdleResources();
        UpdateWindowHeight();
        _windowService.Show();
        SearchBar.FocusSearchBox(selectAll: true);
        if (checkClipboard && !wasVisible)
        {
            _ = CheckClipboardOnShowAsync();
        }
    }

    /// <summary>
    /// 隐藏窗口。
    /// Hides the window.
    /// </summary>
    public void HideWindow()
    {
        SaveLastSearchState();
        _windowService.Hide();
    }

    /// <summary>
    /// 保存本次运行内的最后一次搜索与剪贴板基线；不写入设置。
    /// Saves the last search text and clipboard baseline for this run only; nothing is written to settings.
    /// </summary>
    private void SaveLastSearchState()
    {
        _lastClipboardSequence = Win32.GetClipboardSequenceNumber();
        _hasClipboardBaseline = true;

        // 只有图片/文件输入块时保留上一次文本搜索，避免自动粘贴把历史搜索清空。
        // When only image/file input items are present, keep the previous text search so auto-paste does not clear the search history.
        if (!_viewModel.IsLayoutOpen && (_viewModel.HasQueryText || !_viewModel.HasInputItems))
        {
            _lastSearchText = _viewModel.QueryText;
        }
    }

    /// <summary>
    /// 唤起时比较剪贴板序列号；变化时把最新剪贴板内容放进搜索框。
    /// On show, compares the clipboard sequence number and puts the latest clipboard content into the search box when it changed.
    /// </summary>
    private async Task CheckClipboardOnShowAsync()
    {
        if (Interlocked.Exchange(ref _clipboardCheckRunning, 1) == 1)
        {
            return;
        }

        try
        {
            var autoPaste = AutoPasteModes.Normalize(_settings.Snapshot().AutoPasteMode);
            var sequence = Win32.GetClipboardSequenceNumber();
            if (autoPaste != AutoPasteModes.Off && _hasClipboardBaseline && sequence != _lastClipboardSequence)
            {
                LauncherInput? input = null;
                try
                {
                    input = await _clipboard.TryCreateInputAsync(string.Empty).ConfigureAwait(true);
                    if (input is { IsTextOnly: true } && autoPaste == AutoPasteModes.Media)
                    {
                        // 多行文本输入在“仅图片和文件”模式下同样跳过。
                        // A multi-line text input is skipped in "images and files only" mode too.
                        input = null;
                    }

                    if (input is null && autoPaste != AutoPasteModes.Media)
                    {
                        var text = await _clipboard.GetTextAsync().ConfigureAwait(true);
                        if (!string.IsNullOrEmpty(text))
                        {
                            input = LauncherInput.FromText(text);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "唤起时读取剪贴板失败。");
                }

                if (!_windowService.IsVisible)
                    return;

                if (input is not null)
                {
                    await _viewModel.AddPastedInputAsync(input).ConfigureAwait(true);
                    _lastClipboardSequence = Win32.GetClipboardSequenceNumber();
                    _hasClipboardBaseline = true;
                    return;
                }
            }

            // 剪贴板没有变化（或内容不可用）时恢复本次运行的最后一次搜索。
            // When the clipboard did not change (or its content is unusable), restore the last search of this run.
            if (
                !_viewModel.IsLayoutOpen
                && !_viewModel.HasQueryText
                && !string.IsNullOrWhiteSpace(_lastSearchText)
            )
            {
                _viewModel.QueryText = _lastSearchText;
            }

            _lastClipboardSequence = Win32.GetClipboardSequenceNumber();
            _hasClipboardBaseline = true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "唤起剪贴板检查失败。");
        }
        finally
        {
            Interlocked.Exchange(ref _clipboardCheckRunning, 0);
        }
    }

    /// <summary>
    /// 显示轻提示。
    /// Shows a toast.
    /// </summary>
    /// <param name="message">
    /// 提示文字。
    /// The toast text.
    /// </param>
    public void ShowToast(string message)
    {
        ToastText.Text = message;
        Toast.IsVisible = true;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    /// <inheritdoc />
    public Task ApplyActionAsync(CommandAction? action) =>
        _windowService.ApplyActionAsync(action, ResetSearchAfterCommand);

    private void ResetSearchAfterCommand()
    {
        _viewModel.ClearAll();
        SaveLastSearchState();
    }

    private void OnViewModelPropertyChanged(
        object? sender,
        System.ComponentModel.PropertyChangedEventArgs e
    )
    {
        if (
            e.PropertyName
            is nameof(MainViewModel.EstimatedListHeight)
                or nameof(MainViewModel.HasCommandItems)
                or nameof(MainViewModel.HasQuickApps)
                or nameof(MainViewModel.IsHomeVisible)
                or nameof(MainViewModel.HomeContentHeight)
        )
        {
            UpdateWindowHeight();
        }
    }

    private void OnPluginCommandsChanged(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            RefreshCommandHotkeys();
            _ = _viewModel.RefreshAsync();
        });
    }

    private void RefreshCommandHotkeys()
    {
        if (!_commandHotkeysEnabled || _preparedForExit)
            return;

        var overrides = _settings.Snapshot().CommandHotkeys;
        var bindings = new Dictionary<string, string>(StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in _plugins.Commands
            .OrderByDescending(entry => overrides.ContainsKey(entry.Key))
            .ThenBy(entry => entry.Key, StringComparer.Ordinal))
        {
            var gesture = overrides.GetValueOrDefault(entry.Key, entry.Hotkey ?? "");
            if (string.IsNullOrWhiteSpace(gesture))
                continue;

            if (HotkeyGesture.TryParse(gesture, out var hotkey, out _) && hotkey is not null)
                gesture = hotkey.Normalized;
            if (!used.Add(gesture))
            {
                _logger.LogWarning("命令 {Key} 的快捷键 {Gesture} 与其他命令重复。", entry.Key, gesture);
                continue;
            }
            bindings.Add(entry.Key, gesture);
        }
        _hotkeys.Synchronize(bindings);
        _settingsWindow?.RefreshHotkeys();
    }

    private async void OnCommandHotkey(string key)
    {
        try
        {
            var entry = _plugins.Commands.FirstOrDefault(command => command.Key == key);
            if (entry is null || !_hotkeys.IsActive(key))
                return;

            if (entry.Handler is IActionCommandHandler { PreserveLauncherOnHotkey: true })
            {
                _launcherPreservingHotkeys++;
                try
                {
                    await _viewModel.ActivateHotkeyAsync(entry);
                }
                finally
                {
                    _launcherPreservingHotkeys--;
                }
                return;
            }

            if (_viewModel.IsLayoutOpen)
                await CloseLayoutAsync(restoreText: false, refresh: false);

            if (entry.ReturnType != CommandReturnType.Action)
                ShowWindow(checkClipboard: false);

            await _viewModel.ActivateHotkeyAsync(entry);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Command hotkey failed for {Key}", key);
        }
    }

    private void OnPluginAutoDisabled(object? sender, PluginAutoDisabledEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
            ShowToast(string.Format(Strings.toast_plugin_auto_disabled.CurrentValue, e.PluginName, e.FailureCount))
        );
    }

    private void OnHotkeyPressed(object? sender, EventArgs e)
    {
        if (_windowService.IsVisible)
        {
            HideWindow();
        }
        else
        {
            ShowWindow();
        }
    }

    private void OnTrayClicked(object? sender, EventArgs e) => OnHotkeyPressed(sender, e);

    private void OnTrayShowRequested(object? sender, EventArgs e) => ShowWindow();

    private void OnTraySettingsRequested(object? sender, EventArgs e) => OpenSettings();

    private void OnTrayExitRequested(object? sender, EventArgs e)
    {
        if (_exiting)
        {
            return;
        }

        _exiting = true;
        _ = ExitAsync();
    }

    private async Task ExitAsync()
    {
        try
        {
            if (Application.Current is App app)
            {
                await app.ShutdownAsync().ConfigureAwait(true);
                return;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "退出时发生错误。");
        }

        // 兜底：关闭流程本身失败时也不要留在托盘里成为僵尸进程。
        // Last resort: if the shutdown flow itself fails, do not stay in the tray as a zombie process.
        Environment.Exit(1);
    }

    /// <summary>
    /// 退出前释放托盘、热键与窗口服务；可重复调用。
    /// Releases the tray, hotkeys, and window service before exit; safe to call repeatedly.
    /// </summary>
    public void PrepareForExit()
    {
        if (_preparedForExit)
        {
            return;
        }

        _preparedForExit = true;
        _settings.Changed -= OnSettingsChangedForLocalization;
        LocalizationHost.CultureChanged -= OnCultureChanged;
        ThemeService.AccentChanged -= OnAccentChanged;
        _plugins.CommandsChanged -= OnPluginCommandsChanged;
        _plugins.PluginAutoDisabled -= OnPluginAutoDisabled;
        _viewModel.UiCommandRequested -= OnUiCommandRequested;
        LayoutHost.ContentHeightChanged -= FitLayoutHeight;
        Screens.Changed -= OnLayoutWorkAreaChanged;
        ScalingChanged -= OnLayoutWorkAreaChanged;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _memory.ShouldTrim = static () => false;
        _toastTimer.Stop();
        _idleReleaseTimer.Stop();
        _settingsWindow?.Close();
        _tray.Dispose();
        _hotkeys.Dispose();
        _windowService.Dispose();

        if (_windowService.IsVisible)
        {
            HideWindow();
        }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (_launcherPreservingHotkeys == 0 && !_preparedForExit && !_exiting && _settings.Snapshot().HideOnDeactivate)
        {
            HideWindow();
        }
    }

    /// <summary>
    /// 设置变化后同步界面语言（只有语言真的变化时才重建界面文字）。
    /// Synchronizes the UI language after settings change (UI text is rebuilt only when the culture really changes).
    /// </summary>
    private void OnSettingsChangedForLocalization(object? sender, EventArgs e)
    {
        void ApplyLanguage()
        {
            if (!_preparedForExit)
                LocalizationHost.Apply(_settings.Snapshot().Language);
        }

        if (Dispatcher.UIThread.CheckAccess())
            ApplyLanguage();
        else
            Dispatcher.UIThread.Post(ApplyLanguage);
    }

    private void OnAccentChanged(object? sender, EventArgs e) => _viewModel.RefreshAccent();

    /// <summary>
    /// 语言切换后刷新由代码拼接的文字，XAML 中的翻译由 Echoes 自动更新。
    /// Refreshes text composed in code after a language switch; XAML translations update through Echoes.
    /// </summary>
    private void OnCultureChanged(object? sender, EventArgs e)
    {
        _plugins.RefreshLocalization();
        _viewModel.RefreshLocalization();
        _tray.RefreshLocalization();
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        // 关闭按钮与 Alt+F4 只隐藏到托盘；真正退出时（_preparedForExit）放行关闭。
        // The close button and Alt+F4 only hide to the tray; on a real exit (<c>_preparedForExit</c>) the close is allowed through.
        if (_preparedForExit || _exiting)
        {
            return;
        }

        e.Cancel = true;
        HideWindow();
    }

    private void OpenSettings()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(
            _settings,
            _plugins,
            _store,
            _icons,
            _paths,
            ApplyHotkey,
            ThemeService.Apply,
            ThemeService.ApplyAccent,
            ApplyLauncherOpacity,
            _clipboardHistory.ClearAsync,
            _loggerFactory,
            Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "XTools.exe"),
            _hotkeys,
            RefreshCommandHotkeys
        );
        _settingsWindow.Closed += (_, _) =>
        {
            _settingsWindow = null;
            ScheduleTrayIdle();
        };
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private string? ApplyHotkey(string gesture)
    {
        var error = _hotkeySync.Apply(gesture);
        if (error is null)
            RefreshCommandHotkeys();
        return error;
    }
}

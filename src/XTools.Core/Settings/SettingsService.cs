using Microsoft.Extensions.Logging;

namespace XTools.Core.Settings;

/// <summary>
/// 应用设置。属性名与 <c>config\settings.json</c> 中的字段一致。
/// Application settings. Property names match the fields in <c>config\settings.json</c>.
/// </summary>
public sealed class AppSettings
{
    internal const string DefaultStoreRepositoryUrl = "https://github.com/yiszza/XTools.Store";

    /// <summary>
    /// 全局热键，默认 <c>Alt+Space</c>。
    /// Global hotkey, default <c>Alt+Space</c>.
    /// </summary>
    public string Hotkey { get; set; } = "Alt+Space";

    /// <summary>空字符串表示已移除默认绑定。 An empty override disables the default binding.</summary>
    public Dictionary<string, string> CommandHotkeys { get; set; } = new();

    /// <summary>
    /// 失去焦点时是否自动隐藏主窗口，默认开启。
    /// Whether to hide the main window automatically when it loses focus; enabled by default.
    /// </summary>
    public bool HideOnDeactivate { get; set; } = true;

    /// <summary>
    /// 是否开机自动启动，默认关闭。
    /// Whether to start automatically at logon; disabled by default.
    /// </summary>
    public bool RunAtStartup { get; set; }

    /// <summary>
    /// 扩展商店仓库地址，可以是 <c>https://</c> 地址或本地目录。
    /// Store repository location, either an <c>https://</c> URL or a local directory.
    /// </summary>
    public string StoreRepositoryUrl { get; set; } = DefaultStoreRepositoryUrl;

    /// <summary>
    /// 外观主题：<c>system</c> 跟随系统、<c>light</c> 浅色、<c>dark</c> 深色。
    /// Appearance theme: <c>system</c> follows the OS, <c>light</c> forces the light theme, and <c>dark</c> forces the dark theme.
    /// </summary>
    public string Theme { get; set; } = "system";

    /// <summary>
    /// 界面语言：<c>system</c> 跟随系统、<c>zh</c> 简体中文、<c>en</c> 英文。
    /// UI language: <c>system</c> follows the OS, <c>zh</c> is Simplified Chinese, and <c>en</c> is English.
    /// </summary>
    public string Language { get; set; } = AppLanguages.System;

    /// <summary>
    /// 强调色键，取值见 <see cref="AccentColors"/>。
    /// Accent color key; see <see cref="AccentColors"/>.
    /// </summary>
    public string ThemeColor { get; set; } = AccentColors.DefaultKey;

    /// <summary>
    /// 启动器背景的不透明度，取值 0.55–1.0。
    /// Background opacity of the launcher, from 0.55 to 1.0.
    /// </summary>
    public double LauncherOpacity { get; set; } = 1.0;

    /// <summary>
    /// 主搜索框的自定义占位文字；为空时使用内置文字。
    /// Custom placeholder for the main search box; the built-in text is used when empty.
    /// </summary>
    public string SearchPlaceholder { get; set; } = string.Empty;

    /// <summary>
    /// 唤起时的自动粘贴策略，取值见 <see cref="AutoPasteModes"/>。
    /// Clipboard auto-paste policy used when the launcher is shown; see <see cref="AutoPasteModes"/>.
    /// </summary>
    public string AutoPasteMode { get; set; } = AutoPasteModes.All;

    /// <summary>
    /// 是否记录剪贴板历史，默认开启。
    /// Whether to record clipboard history; enabled by default.
    /// </summary>
    public bool ClipboardHistoryEnabled { get; set; } = true;

    /// <summary>
    /// 是否已经看过首次启动欢迎页。
    /// Whether the first-run welcome page has been shown.
    /// </summary>
    public bool WelcomeShown { get; set; }

    /// <summary>
    /// 创建副本。
    /// Creates a copy.
    /// </summary>
    /// <returns>
    /// 设置副本。
    /// A copy of the settings.
    /// </returns>
    public AppSettings Clone() => new()
    {
        Hotkey = Hotkey,
        CommandHotkeys = new(CommandHotkeys),
        HideOnDeactivate = HideOnDeactivate,
        RunAtStartup = RunAtStartup,
        StoreRepositoryUrl = StoreRepositoryUrl,
        Theme = Theme,
        Language = Language,
        ThemeColor = ThemeColor,
        LauncherOpacity = LauncherOpacity,
        SearchPlaceholder = SearchPlaceholder,
        AutoPasteMode = AutoPasteMode,
        ClipboardHistoryEnabled = ClipboardHistoryEnabled,
        WelcomeShown = WelcomeShown,
    };
}

/// <summary>
/// 外观主题偏好。
/// The appearance theme preference.
/// </summary>
public enum AppThemeMode
{
    /// <summary>
    /// 跟随系统深浅色。
    /// Follow the system light/dark setting.
    /// </summary>
    System = 0,

    /// <summary>
    /// 强制浅色。
    /// Force the light theme.
    /// </summary>
    Light = 1,

    /// <summary>
    /// 强制深色。
    /// Force the dark theme.
    /// </summary>
    Dark = 2,
}

/// <summary>
/// 主题设置值与 <see cref="AppThemeMode"/> 之间的转换，非法值统一按“跟随系统”处理。
/// Converts between the persisted theme value and <see cref="AppThemeMode"/>; unknown values fall back to "system".
/// </summary>
public static class AppThemeModes
{
    /// <summary>
    /// 解析设置值。
    /// Parses the persisted value.
    /// </summary>
    /// <param name="value">
    /// 设置值。
    /// The persisted value.
    /// </param>
    /// <returns>
    /// 主题偏好。
    /// The theme preference.
    /// </returns>
    public static AppThemeMode Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "light" => AppThemeMode.Light,
        "dark" => AppThemeMode.Dark,
        _ => AppThemeMode.System,
    };

    /// <summary>
    /// 把主题偏好转换为设置值。
    /// Converts a theme preference to the persisted value.
    /// </summary>
    /// <param name="mode">
    /// 主题偏好。
    /// The theme preference.
    /// </param>
    /// <returns>
    /// 设置值。
    /// The persisted value.
    /// </returns>
    public static string ToSettingValue(AppThemeMode mode) => mode switch
    {
        AppThemeMode.Light => "light",
        AppThemeMode.Dark => "dark",
        _ => "system",
    };
}

/// <summary>
/// 设置服务：加载、修改、延迟 1 秒写入。
/// Settings service: loads, updates, and writes with a 1-second delay.
/// </summary>
public sealed class SettingsService : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly ILogger<SettingsService>? _logger;
    private AppSettings _current = new();
    private Timer? _timer;
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private long _revision;
    private bool _dirty;
    private bool _disposed;

    /// <summary>
    /// 创建设置服务。
    /// Creates the settings service.
    /// </summary>
    /// <param name="path">
    /// 设置文件路径。
    /// Settings file path.
    /// </param>
    /// <param name="logger">
    /// 日志记录器。
    /// The logger.
    /// </param>
    public SettingsService(string path, ILogger<SettingsService>? logger = null)
    {
        _path = path;
        _logger = logger;
    }

    /// <summary>
    /// 设置发生变化时触发。
    /// Raised when the settings change.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>
    /// 从磁盘加载设置。
    /// Loads settings from disk.
    /// </summary>
    public void Load()
    {
        var loaded = JsonFiles.Read<AppSettings>(_path, _logger);
        lock (_gate)
        {
            _current = loaded ?? new AppSettings();
            Normalize(_current);
        }
    }

    private static void Normalize(AppSettings settings)
    {
        settings.CommandHotkeys ??= new();
        if (string.IsNullOrWhiteSpace(settings.StoreRepositoryUrl))
            settings.StoreRepositoryUrl = AppSettings.DefaultStoreRepositoryUrl;
        settings.Hotkey = string.IsNullOrWhiteSpace(settings.Hotkey) ? "Alt+Space" : settings.Hotkey.Trim();
        settings.Theme = AppThemeModes.ToSettingValue(AppThemeModes.Parse(settings.Theme));
        settings.Language = AppLanguages.Normalize(settings.Language);
        settings.ThemeColor = AccentColors.Normalize(settings.ThemeColor);
        settings.LauncherOpacity = double.IsFinite(settings.LauncherOpacity)
            ? Math.Clamp(settings.LauncherOpacity, 0.55, 1.0)
            : 1.0;
        settings.SearchPlaceholder ??= string.Empty;
        settings.SearchPlaceholder = settings.SearchPlaceholder.Trim();
        settings.AutoPasteMode = AutoPasteModes.Normalize(settings.AutoPasteMode);
    }

    /// <summary>
    /// 获取当前设置的副本。
    /// Gets a copy of the current settings.
    /// </summary>
    /// <returns>
    /// 设置副本。
    /// A copy of the settings.
    /// </returns>
    public AppSettings Snapshot()
    {
        lock (_gate)
        {
            return _current.Clone();
        }
    }

    /// <summary>
    /// 修改设置并延迟写入。
    /// Updates the settings and schedules a delayed write.
    /// </summary>
    /// <param name="mutate">
    /// 修改委托。
    /// The mutation delegate.
    /// </param>
    public void Update(Action<AppSettings> mutate)
    {
        ArgumentNullException.ThrowIfNull(mutate);

        lock (_gate)
        {
            var next = _current.Clone();
            mutate(next);
            Normalize(next);
            _current = next;
            _revision++;
            _dirty = true;
        }

        ScheduleSave();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 立即写入设置。
    /// Writes the settings immediately.
    /// </summary>
    /// <returns>
    /// 表示写入完成的任务。
    /// A task that completes when the write finishes.
    /// </returns>
    public async Task FlushAsync()
    {
        await _saveGate.WaitAsync().ConfigureAwait(false);
        try
        {
            AppSettings snapshot;
            long revision;
            lock (_gate)
            {
                _timer?.Dispose();
                _timer = null;
                if (!_dirty)
                {
                    return;
                }

                snapshot = _current.Clone();
                revision = _revision;
            }

            await JsonFiles.WriteAsync(_path, snapshot, logger: _logger).ConfigureAwait(false);
            lock (_gate)
            {
                if (revision == _revision)
                    _dirty = false;
            }
        }
        finally
        {
            _saveGate.Release();
        }
    }

    private void ScheduleSave()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            if (_timer is null)
            {
                _timer = new Timer(static state => ((SettingsService)state!).SaveFromTimer(), this, Timeout.Infinite, Timeout.Infinite);
            }

            _timer.Change(TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
        }
    }

    private async void SaveFromTimer()
    {
        try
        {
            await FlushAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "写入设置失败。");
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        await FlushAsync().ConfigureAwait(false);
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
using XTools.Core.Settings;
using XTools.Localization;
using XTools.Platform;

namespace XTools.ViewModels;

/// <summary>
/// 通用设置页：快捷键、透明度、主题与主题色、提示文字、自动粘贴与启动选项。
/// The general settings page: hotkey, opacity, theme and accent, placeholder, auto-paste, and startup options.
/// </summary>
public sealed partial class GeneralPageViewModel : ObservableObject, IDisposable
{
    private readonly SettingsService _settings;
    private readonly Func<Task>? _clearClipboardHistory;
    private readonly string _executablePath;
    private bool _syncing;
    private bool? _startupSetting;

    [ObservableProperty]
    private string _hotkeyDisplay = "Alt+Space";

    [ObservableProperty]
    private double _opacityPercent = 100;

    [ObservableProperty]
    private int _themeIndex;

    [ObservableProperty]
    private int _languageIndex;

    [ObservableProperty]
    private string _searchPlaceholder = string.Empty;

    [ObservableProperty]
    private int _autoPasteIndex = 2;

    [ObservableProperty]
    private bool _hideOnDeactivate = true;

    [ObservableProperty]
    private bool _runAtStartup;

    [ObservableProperty]
    private bool _clipboardHistoryEnabled = true;

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    private string _accentKey = AccentColors.DefaultKey;

    public bool IsCustomAccent => !AccentColors.IsFollowSystem(AccentKey) &&
                                  !AccentColors.All.Any(option => option.Key == AccentKey);

    /// <summary>
    /// 创建通用设置页视图模型。
    /// Creates the view model for the general settings page.
    /// </summary>
    /// <param name="settings">
    /// 设置服务。
    /// The settings service.
    /// </param>
    /// <param name="executablePath">
    /// 当前可执行文件路径。
    /// The path of the current executable.
    /// </param>
    /// <param name="clearClipboardHistory">
    /// 清空剪贴板历史的回调。
    /// Callback that clears clipboard history.
    /// </param>
    public GeneralPageViewModel(
        SettingsService settings,
        string executablePath,
        Func<Task>? clearClipboardHistory = null)
    {
        _settings = settings;
        _executablePath = executablePath;
        _clearClipboardHistory = clearClipboardHistory;

        Reload();
        _settings.Changed += OnSettingsChanged;
    }

    public string[] ThemeOptions => [Strings.general_theme_system.CurrentValue, Strings.general_theme_light.CurrentValue, Strings.general_theme_dark.CurrentValue];
    public string[] AutoPasteOptions => [Strings.general_auto_paste_off.CurrentValue, Strings.general_auto_paste_media.CurrentValue, Strings.general_auto_paste_all.CurrentValue];
    public string[] LanguageOptions => [Strings.general_language_system.CurrentValue, Strings.general_language_zh.CurrentValue, Strings.general_language_en.CurrentValue];

    /// <summary>
    /// 透明度显示文字。
    /// Opacity display text.
    /// </summary>
    public string OpacityText => $"{OpacityPercent:0}%";

    /// <summary>
    /// 写入搜索框占位文字。留空表示使用内置文字。
    /// Persists the search placeholder; an empty value restores the built-in text.
    /// </summary>
    public void ApplyPlaceholder()
    {
        var value = SearchPlaceholder.Trim();
        if (_settings.Snapshot().SearchPlaceholder != value)
            _settings.Update(settings => settings.SearchPlaceholder = value);
    }

    /// <summary>
    /// 取消对设置服务的订阅；设置窗口关闭时调用。
    /// Unsubscribes from the settings service; called when the settings window closes.
    /// </summary>
    public void Dispose() => _settings.Changed -= OnSettingsChanged;

    /// <summary>
    /// 清空剪贴板历史。
    /// Clears clipboard history.
    /// </summary>
    public async Task ClearClipboardHistoryAsync()
    {
        if (_clearClipboardHistory is null)
            return;
        try
        {
            await _clearClipboardHistory();
            StatusMessage = Strings.general_clipboard_cleared.CurrentValue;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = Strings.clipboard_clear_failed.CurrentValue;
        }
    }

    /// <summary>
    /// 选择强调色。
    /// Selects an accent color.
    /// </summary>
    /// <param name="key">
    /// 调色板键。
    /// The palette key.
    /// </param>
    public void SelectAccent(string key)
    {
        var normalized = AccentColors.Normalize(key);
        if (normalized != AccentKey)
            _settings.Update(settings => settings.ThemeColor = normalized);
    }

    partial void OnThemeIndexChanged(int value)
    {
        if (_syncing)
        {
            return;
        }

        var mode = value switch
        {
            1 => AppThemeMode.Light,
            2 => AppThemeMode.Dark,
            _ => AppThemeMode.System,
        };

        _settings.Update(settings => settings.Theme = AppThemeModes.ToSettingValue(mode));
    }

    partial void OnLanguageIndexChanged(int value)
    {
        if (_syncing)
        {
            return;
        }

        var language = value switch
        {
            1 => AppLanguages.Chinese,
            2 => AppLanguages.English,
            _ => AppLanguages.System,
        };

        _settings.Update(settings => settings.Language = language);
    }

    partial void OnOpacityPercentChanged(double value)
    {
        OnPropertyChanged(nameof(OpacityText));
        if (_syncing)
        {
            return;
        }

        var opacity = Math.Clamp(value / 100, 0.55, 1.0);
        _settings.Update(settings => settings.LauncherOpacity = opacity);
    }

    partial void OnAutoPasteIndexChanged(int value)
    {
        if (_syncing)
        {
            return;
        }

        var mode = value switch
        {
            0 => AutoPasteModes.Off,
            1 => AutoPasteModes.Media,
            _ => AutoPasteModes.All,
        };

        _settings.Update(settings => settings.AutoPasteMode = mode);
    }

    partial void OnHideOnDeactivateChanged(bool value)
    {
        if (_syncing)
        {
            return;
        }

        _settings.Update(settings => settings.HideOnDeactivate = value);
    }

    partial void OnClipboardHistoryEnabledChanged(bool value)
    {
        if (_syncing)
        {
            return;
        }

        _settings.Update(settings => settings.ClipboardHistoryEnabled = value);
    }

    partial void OnRunAtStartupChanged(bool value)
    {
        if (_syncing)
        {
            return;
        }

        if (!StartupRegistration.SetEnabled(value, _executablePath, out var error))
        {
            StatusMessage = string.Format(Strings.general_startup_failed.CurrentValue, error);
            _syncing = true;
            RunAtStartup = !value;
            _syncing = false;
            return;
        }

        StatusMessage = value ? Strings.general_startup_on.CurrentValue : Strings.general_startup_off.CurrentValue;
        _settings.Update(settings => settings.RunAtStartup = value);
    }

    private void OnSettingsChanged(object? sender, EventArgs e) => Reload();

    private void Reload()
    {
        var snapshot = _settings.Snapshot();
        _syncing = true;
        try
        {
            HotkeyDisplay = snapshot.Hotkey;
            OpacityPercent = Math.Clamp(snapshot.LauncherOpacity * 100, 55, 100);
            ThemeIndex = AppThemeModes.Parse(snapshot.Theme) switch
            {
                AppThemeMode.Light => 1,
                AppThemeMode.Dark => 2,
                _ => 0,
            };
            LanguageIndex = AppLanguages.Normalize(snapshot.Language) switch
            {
                AppLanguages.Chinese => 1,
                AppLanguages.English => 2,
                _ => 0,
            };
            SearchPlaceholder = snapshot.SearchPlaceholder;
            AutoPasteIndex = AutoPasteModes.Normalize(snapshot.AutoPasteMode) switch
            {
                AutoPasteModes.Off => 0,
                AutoPasteModes.Media => 1,
                _ => 2,
            };
            HideOnDeactivate = snapshot.HideOnDeactivate;
            if (_startupSetting != snapshot.RunAtStartup)
            {
                _startupSetting = snapshot.RunAtStartup;
                RunAtStartup = StartupRegistration.IsEnabled(_executablePath);
            }
            ClipboardHistoryEnabled = snapshot.ClipboardHistoryEnabled;
            AccentKey = snapshot.ThemeColor;
        }
        finally
        {
            _syncing = false;
        }
    }
}

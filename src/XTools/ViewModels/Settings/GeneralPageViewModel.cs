using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using XTools.Core.Settings;
using XTools.Localization;
using XTools.Platform;

namespace XTools.ViewModels;

/// <summary>
/// 通用设置页：快捷键、透明度、主题与主题色、提示文字、自动粘贴与启动选项。
/// The general settings page: hotkey, opacity, theme and accent, placeholder, auto-paste, and startup options.
/// </summary>
public sealed partial class GeneralPageViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly Action<AppThemeMode> _applyTheme;
    private readonly Action<string> _applyAccent;
    private readonly Action<double> _applyOpacity;
    private readonly Func<Task>? _clearClipboardHistory;
    private readonly string _executablePath;
    private bool _syncing;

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
    private string _selectedAccentKey = AccentColors.DefaultKey;

    [ObservableProperty]
    private bool _isCustomAccent;

    /// <summary>
    /// 色轮中心白点：跟随 Windows。
    /// The white center dot of the wheel: follow Windows.
    /// </summary>
    [ObservableProperty]
    private AccentOptionViewModel? _systemAccentOption;

    /// <summary>
    /// 是否有状态提示。
    /// Whether a status message is present.
    /// </summary>
    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);

    /// <summary>
    /// 创建通用设置页视图模型。
    /// Creates the view model for the general settings page.
    /// </summary>
    /// <param name="settings">
    /// 设置服务。
    /// The settings service.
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
        Action<AppThemeMode> applyTheme,
        Action<string> applyAccent,
        Action<double> applyOpacity,
        string executablePath,
        Func<Task>? clearClipboardHistory = null)
    {
        _settings = settings;
        _applyTheme = applyTheme;
        _applyAccent = applyAccent;
        _applyOpacity = applyOpacity;
        _executablePath = executablePath;
        _clearClipboardHistory = clearClipboardHistory;

        BuildAccentOptions(AccentColors.DefaultKey);
        BuildOptions();
        Reload();
        _settings.Changed += OnSettingsChanged;
    }

    /// <summary>
    /// 可选强调色。
    /// Selectable accent colors.
    /// </summary>
    public ObservableCollection<AccentOptionViewModel> AccentOptions { get; } = [];

    /// <summary>
    /// 主题下拉选项（随语言重建）。
    /// Theme options, rebuilt on language change.
    /// </summary>
    public ObservableCollection<string> ThemeOptions { get; } = [];

    /// <summary>
    /// 自动粘贴下拉选项（随语言重建）。
    /// Auto-paste options, rebuilt on language change.
    /// </summary>
    public ObservableCollection<string> AutoPasteOptions { get; } = [];

    /// <summary>
    /// 语言下拉选项（随语言重建）。
    /// Language options, rebuilt on language change.
    /// </summary>
    public ObservableCollection<string> LanguageOptions { get; } = [];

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
        _settings.Update(settings => settings.ThemeColor = normalized);
        _applyAccent(normalized);
        UpdateAccentSelection(normalized);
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
        _applyTheme(mode);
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
        _applyOpacity(opacity);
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

    partial void OnStatusMessageChanged(string? value) => OnPropertyChanged(nameof(HasStatus));

    private void OnSettingsChanged(object? sender, EventArgs e) => Reload();

    /// <summary>
    /// 按当前语言重建状态文字、色轮名称与选中状态。
    /// Rebuilds the status text and the wheel labels and selection for the current language.
    /// </summary>
    public void RefreshLocalization()
    {
        BuildOptions();
        BuildAccentOptions(_settings.Snapshot().ThemeColor);
        OnPropertyChanged(nameof(OpacityText));
        OnPropertyChanged(nameof(HasStatus));
    }

    private void Reload()
    {
        // 只同步显示值；运行时主题/强调色/透明度已经在用户操作时立即应用。
        // Only reload displayed values; the theme, accent, and opacity are applied immediately when the user acts.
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
            RunAtStartup = StartupRegistration.IsEnabled(_executablePath);
            ClipboardHistoryEnabled = snapshot.ClipboardHistoryEnabled;
            UpdateAccentSelection(snapshot.ThemeColor);
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>
    /// 按当前语言重建下拉选项，并保留已选下标。
    /// Rebuilds the drop-down options for the current language while keeping the selected indexes.
    /// </summary>
    private void BuildOptions()
    {
        var theme = Math.Clamp(ThemeIndex, 0, 2);
        var autoPaste = Math.Clamp(AutoPasteIndex, 0, 2);
        var language = Math.Clamp(LanguageIndex, 0, 2);
        _syncing = true;
        try
        {
            ReplaceOptions(
                ThemeOptions,
                Strings.general_theme_system.CurrentValue,
                Strings.general_theme_light.CurrentValue,
                Strings.general_theme_dark.CurrentValue);
            ReplaceOptions(
                AutoPasteOptions,
                Strings.general_auto_paste_off.CurrentValue,
                Strings.general_auto_paste_media.CurrentValue,
                Strings.general_auto_paste_all.CurrentValue);
            ReplaceOptions(
                LanguageOptions,
                Strings.general_language_system.CurrentValue,
                Strings.general_language_zh.CurrentValue,
                Strings.general_language_en.CurrentValue);
            ThemeIndex = theme;
            AutoPasteIndex = autoPaste;
            LanguageIndex = language;
        }
        finally
        {
            _syncing = false;
        }

        // 选项集合被替换后下拉框会丢失选中项，逐个补一次通知。
        // Replacing the option collection clears the selection, so notify each index once more.
        OnPropertyChanged(nameof(ThemeIndex));
        OnPropertyChanged(nameof(AutoPasteIndex));
        OnPropertyChanged(nameof(LanguageIndex));
    }

    private static void ReplaceOptions(ObservableCollection<string> target, params string[] values)
    {
        target.Clear();
        foreach (var value in values)
        {
            target.Add(value);
        }
    }

    private void BuildAccentOptions(string selectedKey)
    {
        var normalized = AccentColors.Normalize(selectedKey);
        AccentOptions.Clear();
        foreach (var option in AccentColors.All)
        {
            AccentOptions.Add(new AccentOptionViewModel(
                option.Key,
                AccentName(option.Key),
                Color.Parse(option.Key),
                string.Equals(option.Key, normalized, StringComparison.OrdinalIgnoreCase)));
        }

        SystemAccentOption = new AccentOptionViewModel(
            AccentColors.FollowSystemKey,
            Strings.accent_follow_windows.CurrentValue,
            Colors.White,
            AccentColors.IsFollowSystem(normalized));
        SelectedAccentKey = normalized;
        IsCustomAccent = !AccentColors.IsFollowSystem(normalized) &&
                         !AccentColors.All.Any(option => string.Equals(option.Key, normalized, StringComparison.OrdinalIgnoreCase));
    }

    // 色点名称随界面语言变化，色值本身与语言无关。
    // Swatch names follow the UI language; the colors themselves are language-independent.
    private static string AccentName(string hex) => hex switch
    {
        "#4263A5" => Strings.accent_steel_blue.CurrentValue,
        "#6474C7" => Strings.accent_periwinkle.CurrentValue,
        "#8065AE" => Strings.accent_violet.CurrentValue,
        "#A46594" => Strings.accent_wisteria.CurrentValue,
        "#B56570" => Strings.accent_rose.CurrentValue,
        "#B67653" => Strings.accent_terracotta.CurrentValue,
        "#9B833F" => Strings.accent_ochre.CurrentValue,
        "#738750" => Strings.accent_olive.CurrentValue,
        "#4D8B73" => Strings.accent_sea_green.CurrentValue,
        "#3D8C91" => Strings.accent_teal.CurrentValue,
        "#477FA8" => Strings.accent_lake_blue.CurrentValue,
        "#69788F" => Strings.accent_slate.CurrentValue,
        "#5867C8" => Strings.accent_indigo.CurrentValue,
        "#527D70" => Strings.accent_pine.CurrentValue,
        "#8861AA" => Strings.accent_amethyst.CurrentValue,
        "#387F8C" => Strings.accent_deep_teal.CurrentValue,
        "#AF7E39" => Strings.accent_amber.CurrentValue,
        "#AE6177" => Strings.accent_madder_rose.CurrentValue,
        _ => hex,
    };

    private void UpdateAccentSelection(string key)
    {
        var normalized = AccentColors.Normalize(key);
        if (AccentOptions.Count == 0)
        {
            BuildAccentOptions(normalized);
            return;
        }

        foreach (var option in AccentOptions)
        {
            option.IsSelected = string.Equals(option.Key, normalized, StringComparison.OrdinalIgnoreCase);
        }

        if (SystemAccentOption is { } system)
        {
            system.IsSelected = AccentColors.IsFollowSystem(normalized);
        }

        SelectedAccentKey = normalized;
        IsCustomAccent = !AccentColors.IsFollowSystem(normalized) &&
                         !AccentColors.All.Any(option => string.Equals(option.Key, normalized, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// 一个可选的强调色（色轮色点或中心“跟随 Windows”）。
/// One selectable accent color (a wheel swatch or the center "follow Windows" option).
/// </summary>
public sealed partial class AccentOptionViewModel : ObservableObject
{
    /// <summary>
    /// 创建一个强调色选项。
    /// Creates an accent color option.
    /// </summary>
    /// <param name="key">
    /// 持久化键。
    /// The persisted key.
    /// </param>
    /// <param name="name">
    /// 显示名称。
    /// Display name.
    /// </param>
    /// <param name="color">
    /// 色点颜色。
    /// The swatch color.
    /// </param>
    /// <param name="isSelected">
    /// 是否选中。
    /// Whether the option is selected.
    /// </param>
    public AccentOptionViewModel(string key, string name, Color color, bool isSelected)
    {
        Key = key;
        Name = name;
        Color = color;
        Brush = new SolidColorBrush(color);
        _isSelected = isSelected;
    }

    /// <summary>
    /// 持久化键。
    /// The persisted key.
    /// </summary>
    public string Key { get; }

    /// <summary>
    /// 显示名称。
    /// Display name.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// 色点颜色。
    /// The swatch color.
    /// </summary>
    public Color Color { get; }

    /// <summary>
    /// 色点画刷。
    /// The swatch brush.
    /// </summary>
    public IBrush Brush { get; }

    /// <summary>
    /// 是否为“跟随 Windows”。
    /// Whether this option follows Windows.
    /// </summary>
    public bool IsFollowSystem => string.Equals(Key, AccentColors.FollowSystemKey, StringComparison.Ordinal);

    [ObservableProperty]
    private bool _isSelected;
}

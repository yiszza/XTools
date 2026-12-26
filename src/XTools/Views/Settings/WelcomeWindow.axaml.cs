using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using XTools.Core.Settings;
using XTools.Localization;
using XTools.Platform;

namespace XTools.Views.Settings;

/// <summary>
/// 首次启动欢迎页：介绍呼出快捷键、剪贴板历史与设置入口。
/// The first-run welcome page: introduces the hotkey, clipboard history, and settings.
/// </summary>
public partial class WelcomeWindow : Window
{
    private readonly SettingsService _settings;
    private readonly Action? _openSettings;
    private readonly Action? _openLauncher;
    private Action? _afterClose;

    /// <summary>
    /// 创建欢迎页。
    /// Creates the welcome page.
    /// </summary>
    /// <param name="settings">
    /// 设置服务。
    /// The settings service.
    /// </param>
    /// <param name="hotkey">
    /// 当前生效的热键。
    /// The currently active hotkey.
    /// </param>
    /// <param name="openSettings">
    /// 打开设置窗口的回调。
    /// Callback that opens the settings window.
    /// </param>
    /// <param name="openLauncher">打开搜索框。Opens the launcher.</param>
    public WelcomeWindow(SettingsService settings, string hotkey, Action? openSettings, Action? openLauncher = null)
    {
        _settings = settings;
        _openSettings = openSettings;
        _openLauncher = openLauncher;
        InitializeComponent();
        SvgIconRenderer.ApplyHostIcon(BrandIcon, 144);
        ShowHotkey(hotkey);
        Closed += OnClosed;
    }

    private void ShowHotkey(string hotkey)
    {
        if (string.IsNullOrWhiteSpace(hotkey))
        {
            HotkeyHint.Text = Strings.welcome_hotkey_unavailable.CurrentValue;
            return;
        }

        // Only split modifiers. The last key may itself be "+" or "Num+".
        while (hotkey.IndexOf('+') is > 0 and var separator && separator < hotkey.Length - 1)
        {
            AddKey(hotkey[..separator]);
            Keys.Children.Add(new TextBlock { Text = "+", VerticalAlignment = VerticalAlignment.Center });
            hotkey = hotkey[(separator + 1)..];
        }
        AddKey(hotkey);
        // Four or more keycaps leave too little room beside the instructions.
        if (Keys.Children.Count >= 7)
        {
            Grid.SetColumnSpan(HotkeyLabel, 2);
            Grid.SetRow(Keys, 1);
            Grid.SetColumn(Keys, 1);
            Grid.SetColumnSpan(Keys, 2);
            Keys.Margin = new Thickness(0, 10, 0, 0);
        }
    }

    private void AddKey(string key) => Keys.Children.Add(new Border
    {
        Classes = { "keycap" },
        Child = new TextBlock { Text = key, FontSize = 15, FontWeight = FontWeight.SemiBold },
    });

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void OnStartClick(object? sender, RoutedEventArgs e)
    {
        _afterClose = _openLauncher;
        Close();
    }

    private void OnSettingsClick(object? sender, RoutedEventArgs e)
    {
        _afterClose = _openSettings;
        Close();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _settings.Update(settings => settings.WelcomeShown = true);
        if (_afterClose is { } action)
            Dispatcher.UIThread.Post(action);
    }
}

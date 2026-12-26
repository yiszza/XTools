using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using XTools.Core.Settings;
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
    private bool _openSettingsRequested;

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
    public WelcomeWindow(SettingsService settings, string hotkey, Action? openSettings)
    {
        _settings = settings;
        _openSettings = openSettings;
        InitializeComponent();
        SvgIconRenderer.ApplyHostIcon(BrandIcon, 96);
        HotkeyText.Text = hotkey;
        KeyDown += OnKeyDown;
        Closed += OnClosed;
    }

    private void OnHeaderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void OnStartClick(object? sender, RoutedEventArgs e) => Close();

    private void OnSettingsClick(object? sender, RoutedEventArgs e)
    {
        _openSettingsRequested = true;
        Close();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _settings.Update(settings => settings.WelcomeShown = true);
        if (_openSettingsRequested)
        {
            Dispatcher.UIThread.Post(() => _openSettings?.Invoke());
        }
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Microsoft.Extensions.Logging;
using XTools.Localization;
using AvaloniaTrayIcon = Avalonia.Controls.TrayIcon;

namespace XTools.Platform;

/// <summary>
/// 宿主托盘图标。图标、单击行为和右键菜单完全由宿主提供，与已安装扩展无关。
/// Host tray icon. The icon, click behavior, and context menu come entirely from the host and are independent of installed plugins.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly AvaloniaTrayIcon _tray;
    private readonly ILogger<TrayIcon> _logger;
    private readonly NativeMenu _menu = new();
    private readonly NativeMenuItem _showItem = new();
    private readonly NativeMenuItem _settingsItem = new();
    private readonly NativeMenuItem _exitItem = new();
    private string _hotkey = "Alt+Space";
    private bool _disposed;

    /// <summary>
    /// 创建托盘图标。
    /// Creates the tray icon.
    /// </summary>
    /// <param name="iconPath">
    /// 图标文件路径。
    /// The icon file path.
    /// </param>
    /// <param name="logger">
    /// 日志记录器。
    /// The logger.
    /// </param>
    public TrayIcon(string iconPath, ILogger<TrayIcon> logger)
    {
        _logger = logger;
        _tray = new AvaloniaTrayIcon
        {
            IsVisible = true,
        };

        try
        {
            _tray.Icon = new WindowIcon(new Bitmap(iconPath));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "加载托盘图标失败：{Path}", iconPath);
        }

        _tray.Clicked += (_, _) => Clicked?.Invoke(this, EventArgs.Empty);

        _showItem.Click += (_, _) => ShowRequested?.Invoke(this, EventArgs.Empty);
        _settingsItem.Click += (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty);
        _exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);
        _menu.Items.Add(_showItem);
        _menu.Items.Add(_settingsItem);
        _menu.Items.Add(new NativeMenuItemSeparator());
        _menu.Items.Add(_exitItem);
        _tray.Menu = _menu;
        ApplyTexts();
    }

    /// <summary>
    /// 左键单击托盘图标。
    /// Raised when the tray icon is left-clicked.
    /// </summary>
    public event EventHandler? Clicked;

    /// <summary>
    /// 选择“显示主窗口”。
    /// Raised when the "Show main window" menu item is selected.
    /// </summary>
    public event EventHandler? ShowRequested;

    /// <summary>
    /// 选择“设置”。
    /// Raised when the "Settings" menu item is selected.
    /// </summary>
    public event EventHandler? SettingsRequested;

    /// <summary>
    /// 选择“退出”。
    /// Raised when the "Exit" menu item is selected.
    /// </summary>
    public event EventHandler? ExitRequested;

    /// <summary>
    /// 把托盘图标注册到当前应用。
    /// Registers the tray icon with the current application.
    /// </summary>
    public void Show()
    {
        if (_disposed)
        {
            return;
        }

        var icons = new TrayIcons { _tray };
        AvaloniaTrayIcon.SetIcons(Application.Current!, icons);
    }

    /// <summary>
    /// 更新托盘提示文字（热键变更后调用）。
    /// Updates the tray tooltip text (called after a hotkey change).
    /// </summary>
    /// <param name="hotkey">
    /// 热键显示文本。
    /// The hotkey display text.
    /// </param>
    public void UpdateTooltip(string hotkey)
    {
        _hotkey = hotkey;
        ApplyTexts();
    }

    /// <summary>
    /// 语言切换后刷新托盘提示与菜单文字。
    /// Refreshes the tray tooltip and menu text after a language switch.
    /// </summary>
    public void RefreshLocalization() => ApplyTexts();

    private void ApplyTexts()
    {
        _tray.ToolTipText = _hotkey.Length == 0 ? "XTools" : string.Format(Strings.tray_tooltip.CurrentValue, _hotkey);
        _showItem.Header = Strings.tray_show.CurrentValue;
        _settingsItem.Header = Strings.tray_settings.CurrentValue;
        _exitItem.Header = Strings.tray_exit.CurrentValue;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _tray.Dispose();
    }
}

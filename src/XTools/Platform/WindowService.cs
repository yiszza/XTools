using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using XTools.Contracts;
using XTools.Core;
using XTools.Localization;

namespace XTools.Platform;

/// <summary>
/// 主窗口的显示、隐藏、尺寸、定位与收尾动作。窗口为无标题栏圆角窗口。
/// Shows, hides, sizes, positions, and finalizes the main window. The window is borderless with
/// rounded corners.
/// </summary>
public sealed class WindowService : IDisposable
{
    /// <summary>
    /// 窗口默认宽度（DIP）。
    /// The default window width (DIP).
    /// </summary>
    public const double WindowWidth = 760;

    /// <summary>
    /// UI 命令布局允许的最大内容宽度（DIP）；实际上限还会受屏幕工作区宽度约束。
    /// The maximum content width (DIP) allowed for a UI command layout; the actual limit also depends on the screen work area.
    /// </summary>
    public const double MaxLayoutWidth = 1100;

    /// <summary>
    /// 搜索栏高度（DIP）。
    /// The search bar height (DIP).
    /// </summary>
    public const double SearchBarHeight = 64;

    /// <summary>
    /// 命令条高度（DIP）。
    /// The command strip height (DIP).
    /// </summary>
    public const double CommandStripHeight = 52;

    /// <summary>
    /// 结果列表最小高度（DIP）。
    /// The minimum result list height (DIP).
    /// </summary>
    public const double MinListHeight = 120;

    /// <summary>
    /// 结果列表最大高度（DIP）。
    /// The maximum result list height (DIP).
    /// </summary>
    public const double MaxListHeight = 560;

    private readonly Window _window;
    private readonly ILogger<WindowService> _logger;
    private readonly MemoryOptimizer _memory;
    private readonly DispatcherTimer _animationTimer;
    private readonly Stopwatch _animationClock = new();

    private nint _previousForeground;
    private bool _visible;
    private bool _disposed;
    private double _animationStartHeight;
    private double _animationTargetHeight;

    /// <summary>
    /// 创建窗口服务。
    /// Creates the window service.
    /// </summary>
    /// <param name="window">
    /// 主窗口。
    /// The main window.
    /// </param>
    /// <param name="logger">
    /// 日志记录器。
    /// The logger.
    /// </param>
    /// <param name="memory">
    /// 空载内存优化器。
    /// The idle memory optimizer.
    /// </param>
    public WindowService(Window window, ILogger<WindowService> logger, MemoryOptimizer memory)
    {
        _window = window;
        _logger = logger;
        _memory = memory;
        _animationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _animationTimer.Tick += OnAnimationTick;
    }

    /// <summary>
    /// 窗口当前是否可见。
    /// Whether the window is currently visible.
    /// </summary>
    public bool IsVisible => _visible;

    /// <summary>
    /// 请求显示轻提示。
    /// Requests a toast notification.
    /// </summary>
    public event EventHandler<string>? ToastRequested;

    /// <summary>
    /// 窗口已隐藏到托盘；宿主可释放可重建的界面数据。
    /// The window has been hidden to the tray; the host may release rebuildable UI data.
    /// </summary>
    public event EventHandler? Hidden;

    /// <summary>
    /// 窗口已显示；宿主可重建界面数据。
    /// The window has been shown; the host may rebuild UI data.
    /// </summary>
    public event EventHandler? Shown;

    /// <summary>
    /// 初始化窗口外观与初始尺寸。
    /// Initializes the window appearance and initial size.
    /// </summary>
    public void Initialize()
    {
        // 换屏、改分辨率或改缩放后，窗口的像素尺寸与会话位置都会变化，需要重新夹紧。
        // After a monitor change, resolution change, or scale change the window's pixel size and placement are stale,
        // so it has to be clamped again.
        _window.Screens.Changed += OnScreensChanged;
        _window.ScalingChanged += OnScalingChanged;

        SetContentHeight(MinListHeight, animate: false);
    }

    /// <summary>
    /// 创建窗口句柄但不激活窗口，也不触发显示/隐藏事件。启动预热用它代替“先 Show 再 Hide”，
    /// 避免登录自启时抢走用户正在输入的焦点。
    /// Creates the window handle without activating the window or raising the show/hide events. Startup warm-up uses
    /// this instead of Show followed by Hide so logon autostart does not steal focus from what the user is typing.
    /// </summary>
    public void WarmUp()
    {
        var showActivated = _window.ShowActivated;
        _window.ShowActivated = false;
        try
        {
            SetContentHeight(MinListHeight, animate: false);
            _window.Show();
            _window.Hide();
        }
        finally
        {
            _window.ShowActivated = showActivated;
        }
    }

    /// <summary>
    /// 显示并激活窗口，位置跟随鼠标所在显示器。
    /// Shows and activates the window, positioned on the monitor under the cursor.
    /// </summary>
    public void Show()
    {
        // 以窗口的真实可见状态为准：Avalonia 在启动时可能自动显示 MainWindow，
        // 此时 _visible 仍为 false，直接 Activate 并同步状态即可。
        // Trust the window's real visibility: Avalonia may show MainWindow during startup while _visible is
        // still false, so activate it and synchronize the state.
        if (_visible || _window.IsVisible)
        {
            _visible = true;
            _window.Activate();
            return;
        }

        // 记录窗口显示前的状态；内存策略已改为性能优先，不再设置工作集配额。
        // Records the pre-show state; the memory policy now favors performance and no longer sets a working set quota.
        _memory.OnWindowShown();
        _previousForeground = Win32.GetForegroundWindow();
        PositionOnCursorMonitor();

        var stopwatch = Stopwatch.StartNew();
        _window.Show();
        _window.Topmost = true;
        _window.Activate();
        _visible = true;
        _logger.LogInformation("窗口显示调用耗时 {ElapsedMs:0.0} 毫秒。", stopwatch.Elapsed.TotalMilliseconds);
        Shown?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 隐藏窗口，并把焦点还给之前的前台窗口。
    /// Hides the window and returns focus to the previous foreground window.
    /// </summary>
    public void Hide()
    {
        _animationTimer.Stop();
        // 同样以真实可见状态为准：否则被 Avalonia 自动显示的窗口会因 _visible=false 而无法隐藏。
        // Use the real visibility here too; otherwise a window shown automatically by Avalonia cannot hide
        // because _visible is still false.
        if (!_visible && !_window.IsVisible)
        {
            return;
        }

        _visible = false;
        _window.Topmost = false;
        _window.Hide();
        if (!_disposed)
        {
            _memory.OnWindowHidden();
            Hidden?.Invoke(this, EventArgs.Empty);
        }

        if (_previousForeground != 0 && Win32.IsWindow(_previousForeground))
        {
            Win32.SetForegroundWindow(_previousForeground);
        }

        _previousForeground = 0;
    }

    /// <summary>
    /// 切换显示与隐藏。
    /// Toggles between shown and hidden.
    /// </summary>
    public void Toggle()
    {
        if (_visible)
        {
            Hide();
        }
        else
        {
            Show();
        }
    }

    /// <summary>
    /// 设置内容区高度（DIP），窗口高度为搜索栏高度加内容区高度。
    /// Sets the content height (DIP); the window height is the search bar height plus the content height.
    /// </summary>
    /// <param name="contentHeight">
    /// 内容区高度。
    /// The content height.
    /// </param>
    /// <param name="animate">
    /// 是否使用 150 毫秒过渡。
    /// Whether to use a 150 ms transition.
    /// </param>
    public void SetContentHeight(double contentHeight, bool animate)
    {
        // 普通界面始终回到默认宽度；布局打开时由 SetLayoutSize 单独设置宽度。
        // Normal UI always returns to the default width; the host sizes plugin layouts through SetLayoutSize.
        var maxContent = GetWorkAreaHeightInDip() - SearchBarHeight;
        var clamped = Math.Clamp(contentHeight, MinListHeight, Math.Max(MinListHeight, maxContent));
        ApplySize(Math.Min(WindowWidth, GetWorkAreaWidthInDip()), SearchBarHeight + clamped, animate);
    }

    /// <summary>
    /// 设置 UI 命令布局占用的窗口尺寸：宽度立即应用，内容区高度按需过渡。
    /// Sets the window size used by a UI command layout: width is applied immediately and content height animates when requested.
    /// </summary>
    /// <param name="width">
    /// 窗口宽度（DIP）。
    /// The window width (DIP).
    /// </param>
    /// <param name="contentHeight">
    /// 内容区高度（DIP）。
    /// The content height (DIP).
    /// </param>
    /// <param name="animate">
    /// 是否使用 150 毫秒高度过渡。
    /// Whether to animate the height over 150 ms.
    /// </param>
    public void SetLayoutSize(double width, double contentHeight, bool animate)
    {
        var maxContent = GetWorkAreaHeightInDip() - SearchBarHeight;
        var clamped = Math.Clamp(ClampLayoutHeight(contentHeight), MinListHeight, Math.Max(MinListHeight, maxContent));
        ApplySize(ClampLayoutWidth(width), SearchBarHeight + clamped, animate);
    }

    internal double MaxLayoutHeight => Math.Max(MinListHeight, GetWorkAreaHeightInDip() - 120);

    /// <summary>
    /// 把布局高度限制在 120 到“屏幕工作区高度减 120”之间。
    /// Clamps the layout height between 120 and (screen work area height minus 120).
    /// </summary>
    /// <param name="height">
    /// 请求的高度。
    /// The requested height.
    /// </param>
    /// <returns>
    /// 限制后的高度。
    /// The clamped height.
    /// </returns>
    public double ClampLayoutHeight(double height)
    {
        if (!double.IsFinite(height) || height <= 0)
        {
            return MinListHeight;
        }

        return Math.Clamp(height, MinListHeight, MaxLayoutHeight);
    }

    /// <summary>
    /// 把布局宽度限制在默认宽度到“最大宽度”之间；最大宽度同时受屏幕工作区约束。
    /// Clamps the layout width between the default width and the maximum width; the maximum is also limited by the screen work area.
    /// </summary>
    /// <param name="width">
    /// 请求的宽度（DIP）。
    /// The requested width (DIP).
    /// </param>
    /// <returns>
    /// 限制后的宽度。
    /// The clamped width.
    /// </returns>
    public double ClampLayoutWidth(double width)
    {
        if (!double.IsFinite(width) || width <= 0)
        {
            return WindowWidth;
        }

        var max = Math.Max(WindowWidth, Math.Min(MaxLayoutWidth, GetWorkAreaWidthInDip() - 80));
        return Math.Clamp(width, WindowWidth, max);
    }

    /// <summary>
    /// 按给定的结果列表高度调整窗口；命令条可见时额外加上其高度。
    /// Resizes the window from the given result list height, adding the command strip height when it is shown.
    /// </summary>
    /// <param name="listHeight">
    /// 结果列表高度。
    /// The result list height.
    /// </param>
    /// <param name="showCommandStrip">
    /// 是否显示命令条。
    /// Whether the command strip is shown.
    /// </param>
    public void SetSearchContentHeight(double listHeight, bool showCommandStrip)
    {
        var content = listHeight + (showCommandStrip ? CommandStripHeight : 0);
        SetContentHeight(Math.Clamp(content, MinListHeight, MaxListHeight), animate: false);
    }

    private void ApplySize(double widthDip, double heightDip, bool animate)
    {
        var widthChanged = Math.Abs(_window.Width - widthDip) > 0.5;
        _window.Width = widthDip;
        if (widthChanged)
        {
            // 宽度变化时保持水平居中；高度过渡继续由动画处理。
            // Keep the window horizontally centered when the width changes; height animation is handled below.
            CenterHorizontally();
        }

        if (!animate || Math.Abs(_window.Height - heightDip) < 2)
        {
            _animationTimer.Stop();
            _window.Height = heightDip;
            ClampIntoScreen();
            return;
        }

        _animationStartHeight = _window.Height;
        _animationTargetHeight = heightDip;
        _animationClock.Restart();
        _animationTimer.Start();
    }

    private void OnAnimationTick(object? sender, EventArgs e)
    {
        var progress = Math.Clamp(_animationClock.Elapsed.TotalMilliseconds / 150.0, 0, 1);
        var eased = 1 - Math.Pow(1 - progress, 3);
        _window.Height = Math.Max(64, _animationStartHeight + ((_animationTargetHeight - _animationStartHeight) * eased));
        ClampIntoScreen();

        if (progress >= 1)
        {
            _animationTimer.Stop();
        }
    }

    private void PositionOnCursorMonitor()
    {
        var (cursorX, cursorY) = Win32.GetCursorPosition();
        var screen = _window.Screens.ScreenFromPoint(new PixelPoint(cursorX, cursorY)) ?? _window.Screens.Primary;
        if (screen is null)
        {
            return;
        }

        var area = screen.WorkingArea;
        var width = _window.Width > 0 ? _window.Width : WindowWidth;
        var height = _window.Height > 0 ? _window.Height : SearchBarHeight + MinListHeight;
        var (x, y) = LauncherPlacement.Compute(
            area.X,
            area.Y,
            area.Width,
            area.Height,
            screen.Scaling,
            width,
            height);
        _window.Position = new PixelPoint(x, y);
    }

    /// <summary>
    /// 宽度变化时把窗口水平居中，垂直位置保持不变。
    /// Centers the window horizontally after a width change while keeping its vertical position.
    /// </summary>
    private void CenterHorizontally()
    {
        if (!_visible)
        {
            return;
        }

        var screen = _window.Screens.ScreenFromWindow(_window) ?? _window.Screens.Primary;
        if (screen is null)
        {
            return;
        }

        var area = screen.WorkingArea;
        var scale = screen.Scaling <= 0 ? 1.0 : screen.Scaling;
        var widthPixels = (int)Math.Round(_window.Width * scale);
        var x = area.X + ((area.Width - widthPixels) / 2);
        _window.Position = new PixelPoint(x, _window.Position.Y);
        ClampIntoScreen();
    }

    /// <summary>
    /// 窗口可见时把位置夹紧到所在屏幕工作区：内容变高不会让底部超出任务栏或屏幕边缘。
    /// While the window is visible, clamps its position into the screen's working area: growing content cannot push
    /// the bottom below the taskbar or the screen edge.
    /// </summary>
    private void ClampIntoScreen()
    {
        if (!_visible)
        {
            return;
        }

        var screen = _window.Screens.ScreenFromWindow(_window) ?? _window.Screens.Primary;
        if (screen is null)
        {
            return;
        }

        var area = screen.WorkingArea;
        var position = _window.Position;
        var (x, y) = LauncherPlacement.Clamp(
            area.X,
            area.Y,
            area.Width,
            area.Height,
            screen.Scaling,
            _window.Width,
            _window.Height,
            position.X,
            position.Y);
        if (x != position.X || y != position.Y)
        {
            _window.Position = new PixelPoint(x, y);
        }
    }

    private void OnScreensChanged(object? sender, EventArgs e) => RecenterOnCurrentScreen();

    private void OnScalingChanged(object? sender, EventArgs e) => RecenterOnCurrentScreen();

    /// <summary>
    /// 屏幕或缩放变化后按当前窗口尺寸重新定位：保持水平居中，垂直仍按三分之一锚点并夹紧到工作区。
    /// Repositions after a screen or scale change using the current window size: keeps it horizontally centered and
    /// still anchored one third down, clamped into the working area.
    /// </summary>
    private void RecenterOnCurrentScreen()
    {
        if (!_visible)
        {
            return;
        }

        var screen = _window.Screens.ScreenFromWindow(_window) ?? _window.Screens.Primary;
        if (screen is null)
        {
            return;
        }

        var area = screen.WorkingArea;
        var (x, y) = LauncherPlacement.Compute(
            area.X,
            area.Y,
            area.Width,
            area.Height,
            screen.Scaling,
            _window.Width,
            _window.Height);
        _window.Position = new PixelPoint(x, y);
    }

    private double GetWorkAreaWidthInDip()
    {
        Screen? screen;
        if (_visible)
        {
            screen = _window.Screens.ScreenFromWindow(_window);
        }
        else
        {
            var (cursorX, cursorY) = Win32.GetCursorPosition();
            screen = _window.Screens.ScreenFromPoint(new PixelPoint(cursorX, cursorY));
        }

        screen ??= _window.Screens.Primary;
        if (screen is null)
        {
            return 1920;
        }

        var scale = screen.Scaling <= 0 ? 1.0 : screen.Scaling;
        return Math.Max(200, screen.WorkingArea.Width / scale);
    }

    private double GetWorkAreaHeightInDip()
    {
        // 窗口可见时以窗口所在屏幕为准（用户可能把光标移到了另一块屏），否则按呼出时的鼠标屏幕估算。
        // While visible, use the screen the window is on (the cursor may sit on another monitor); otherwise estimate
        // from the monitor under the cursor, which is where the window will appear.
        Screen? screen;
        if (_visible)
        {
            screen = _window.Screens.ScreenFromWindow(_window);
        }
        else
        {
            var (cursorX, cursorY) = Win32.GetCursorPosition();
            screen = _window.Screens.ScreenFromPoint(new PixelPoint(cursorX, cursorY));
        }

        screen ??= _window.Screens.Primary;
        if (screen is null)
        {
            return 1080;
        }

        var scale = screen.Scaling <= 0 ? 1.0 : screen.Scaling;
        return Math.Max(200, screen.WorkingArea.Height / scale);
    }

    /// <summary>
    /// 执行命令返回的收尾动作。
    /// Applies the follow-up action returned by a command.
    /// </summary>
    /// <param name="action">
    /// 动作；为 <see langword="null"/> 时按隐藏处理。
    /// The action; <see langword="null"/> is treated as Hide.
    /// </param>
    /// <param name="onCommandHidden">
    /// 命令要求隐藏后同步清理搜索状态，即使窗口已因失焦而隐藏。
    /// Reset search state on a command hide, even if deactivation already hid the window.
    /// </param>
    /// <returns>
    /// 表示执行完成的任务。
    /// A task that completes when the action is applied.
    /// </returns>
    public async Task ApplyActionAsync(CommandAction? action, Action onCommandHidden)
    {
        void HideAfterCommand()
        {
            Hide();
            onCommandHidden();
        }

        switch (action)
        {
            case null:
            case CommandAction.Hide:
                HideAfterCommand();
                break;

            case CommandAction.KeepOpen keepOpen:
                if (!string.IsNullOrEmpty(keepOpen.Toast))
                {
                    ToastRequested?.Invoke(this, keepOpen.Toast);
                }

                break;

            case CommandAction.CopyText copy:
                if (Win32.SetClipboardText(copy.Text))
                {
                    ToastRequested?.Invoke(this, Strings.toast_copied.CurrentValue);
                }
                else
                {
                    ToastRequested?.Invoke(this, Strings.toast_copy_failed.CurrentValue);
                }

                break;

            case CommandAction.PasteText paste:
                var target = _visible || _window.IsVisible ? _previousForeground : Win32.GetForegroundWindow();
                if (target == 0 || !Win32.IsWindow(target) || !Win32.SetClipboardText(paste.Text))
                {
                    ToastRequested?.Invoke(this, Strings.toast_copy_failed.CurrentValue);
                    break;
                }

                var sequence = Win32.GetClipboardSequenceNumber();
                HideAfterCommand();
                await Task.Delay(120).ConfigureAwait(true);
                if (!_disposed && !_visible && !_window.IsVisible && Win32.GetClipboardText() == paste.Text &&
                    CanPaste(target, Win32.GetForegroundWindow(), sequence, Win32.GetClipboardSequenceNumber()))
                {
                    Win32.SendPasteShortcut();
                }
                break;

            case CommandAction.OpenUrl openUrl:
                if (!IsWebUrl(openUrl.Url))
                {
                    ToastRequested?.Invoke(this, Strings.toast_invalid_web_url.CurrentValue);
                    break;
                }
                OpenShell(openUrl.Url);
                HideAfterCommand();
                break;

            case CommandAction.OpenPath openPath:
                if (!TryResolveLocalPath(openPath.Path, out var localPath))
                {
                    ToastRequested?.Invoke(this, Strings.toast_invalid_path.CurrentValue);
                    break;
                }

                OpenShell(localPath);
                HideAfterCommand();
                break;

            case CommandAction.ShowInFolder showInFolder:
                if (!Win32.ShowInFolder(showInFolder.Path))
                {
                    _logger.LogWarning("定位文件失败：{Path}", showInFolder.Path);
                }

                HideAfterCommand();
                break;
        }
    }

    internal static bool CanPaste(nint target, nint foreground, uint sequence, uint currentSequence) =>
        target != 0 && target == foreground && sequence != 0 && sequence == currentSequence;

    internal static bool IsWebUrl(string? target) =>
        Uri.TryCreate(target, UriKind.Absolute, out var uri) &&
        uri.Scheme is "https" or "http" && uri.Host.Length > 0 &&
        uri.IsWellFormedOriginalString();

    internal static bool TryResolveLocalPath(string? target, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(target))
        {
            return false;
        }

        var trimmed = target.Trim();
        // 拒绝任何 URI 协议（包括 file://、ms-msdt: 等），只允许已存在的本地文件或目录路径。
        // Reject URI schemes (including file:// and ms-msdt:) and allow only existing local file or folder paths.
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
            (!uri.IsFile || trimmed.StartsWith("file:", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (!Path.IsPathFullyQualified(trimmed))
        {
            return false;
        }

        try
        {
            var resolved = Path.GetFullPath(trimmed);
            if (!File.Exists(resolved) && !Directory.Exists(resolved))
            {
                return false;
            }

            fullPath = resolved;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private void OpenShell(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "打开目标失败：{Target}", target);
            ToastRequested?.Invoke(this, string.Format(Strings.toast_open_failed.CurrentValue, ex.Message));
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _animationTimer.Stop();
        _window.Screens.Changed -= OnScreensChanged;
        _window.ScalingChanged -= OnScalingChanged;
    }
}

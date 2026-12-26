using Avalonia.Controls;
using Microsoft.Extensions.Logging;

using XTools.Core.Settings;
using XTools.Localization;

namespace XTools.Platform;

/// <summary>
/// 全局热键服务。必须在主窗口所在的 UI 线程注册与注销。
/// Global hotkey service. Registration and unregistration must happen on the UI thread that owns the main window.
/// </summary>
public sealed class HotkeyService : IHotkeyRegistration, IDisposable
{
    private const int HotkeyId = 0x5854;
    private const int AlternateHotkeyId = HotkeyId + 1;
    private int _activeId;

    private readonly Window _window;
    private readonly ILogger<HotkeyService> _logger;
    private nint _hwnd;
    private bool _registered;
    private bool _disposed;
    private int _nextId;
    private readonly Dictionary<string, (int Id, string Gesture)> _commands = new();
    private readonly Dictionary<int, string> _keys = new();

    public event Action<string>? CommandPressed;
    public Func<string, bool>? Capture { get; set; }

    public bool IsActive(string key) => _commands.ContainsKey(key);

    public string? Bind(string key, string gesture)
    {
        if (gesture.Length == 0)
        {
            Remove(key);
            return null;
        }

        if (!HotkeyGesture.TryParse(gesture, out var definition, out var error) || definition is null)
            return error;

        if (_commands.TryGetValue(key, out var old) && old.Gesture == definition.Normalized)
            return null;

        if ((_registered && definition.Normalized == CurrentGesture) ||
            _commands.Values.Any(binding => binding.Gesture == definition.Normalized))
            return Strings.hotkey_busy.CurrentValue;

        if (_disposed || !EnsureHandle())
            return Strings.hotkey_err_no_window.CurrentValue;

        // 先注册新键，冲突时保留旧绑定。 Keep the old binding until the new registration succeeds.
        if (_keys.Count >= 0xBFFD)
            return Strings.hotkey_busy.CurrentValue;
        do
        {
            _nextId = _nextId % 0xBFFF + 1;
        } while (_nextId is HotkeyId or AlternateHotkeyId || _keys.ContainsKey(_nextId));

        if (!Win32.RegisterHotKey(_hwnd, _nextId, definition.Modifiers | HotkeyGesture.ModNoRepeat, definition.VirtualKey))
            return string.Format(Strings.hotkey_err_conflict.CurrentValue, System.Runtime.InteropServices.Marshal.GetLastWin32Error());

        Remove(key);
        _commands.Add(key, (_nextId, definition.Normalized));
        _keys.Add(_nextId, key);
        return null;
    }

    private void Remove(string key)
    {
        if (!_commands.Remove(key, out var old))
            return;

        _keys.Remove(old.Id);
        Win32.UnregisterHotKey(_hwnd, old.Id);
    }

    public void Synchronize(IReadOnlyDictionary<string, string> bindings)
    {
        foreach (var (key, old) in _commands.ToArray())
            if (!bindings.TryGetValue(key, out var gesture) || gesture != old.Gesture)
                Remove(key);

        foreach (var (key, gesture) in bindings)
            if (Bind(key, gesture) is { } error)
                _logger.LogWarning("Hotkey {Gesture} for {Key}: {Error}", gesture, key, error);
    }

    /// <summary>
    /// 创建热键服务，并挂载窗口消息钩子以接收 <c>WM_HOTKEY</c>。
    /// Creates the hotkey service and hooks the window procedure to receive <c>WM_HOTKEY</c>.
    /// </summary>
    /// <param name="window">
    /// 主窗口。
    /// The main window.
    /// </param>
    /// <param name="logger">
    /// 日志记录器。
    /// The logger.
    /// </param>
    public HotkeyService(Window window, ILogger<HotkeyService> logger)
    {
        _window = window;
        _logger = logger;
        Win32Properties.AddWndProcHookCallback(window, OnWndProc);
    }

    /// <summary>
    /// 热键被按下。
    /// Raised when the hotkey is pressed.
    /// </summary>
    public event EventHandler? Pressed;

    /// <summary>
    /// 当前生效的热键文本。
    /// The text of the hotkey currently in effect.
    /// </summary>
    public string CurrentGesture { get; private set; } = string.Empty;

    /// <summary>
    /// 新热键注册成功后释放旧热键；注册失败时保留旧热键并返回原因。
    /// Keeps the previous hotkey active until its replacement is successfully registered.
    /// </summary>
    /// <param name="gesture">
    /// 新的热键文本。
    /// The new hotkey text.
    /// </param>
    /// <param name="error">
    /// 失败原因。
    /// The failure reason.
    /// </param>
    /// <returns>
    /// 成功时为 <see langword="true"/>。
    /// <see langword="true"/> on success.
    /// </returns>
    public bool TryApply(string gesture, out string? error)
    {
        if (!HotkeyGesture.TryParse(gesture, out var definition, out error) || definition is null)
        {
            return false;
        }

        if (_disposed || !EnsureHandle())
        {
            error = Strings.hotkey_err_no_window.CurrentValue;
            return false;
        }

        if (_commands.Values.Any(binding => binding.Gesture == definition.Normalized))
        {
            error = Strings.hotkey_busy.CurrentValue;
            return false;
        }

        if (_registered && definition.Normalized == CurrentGesture)
            return true;

        // 新组合注册成功后才释放旧组合，冲突时旧热键仍然有效。
        // Keep the old shortcut registered until the replacement succeeds.
        var previousId = _activeId;
        var hadPrevious = _registered;
        var nextId = _activeId == HotkeyId ? AlternateHotkeyId : HotkeyId;

        if (!Win32.RegisterHotKey(_hwnd, nextId, definition.Modifiers | HotkeyGesture.ModNoRepeat, definition.VirtualKey))
        {
            var code = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            error = string.Format(Strings.hotkey_err_conflict.CurrentValue, code);
            _logger.LogWarning("注册热键 {Gesture} 失败，Win32 错误码 {Code}。", definition.Normalized, code);
            return false;
        }

        _activeId = nextId;
        _registered = true;
        CurrentGesture = definition.Normalized;
        if (hadPrevious && previousId != nextId && _hwnd != 0)
        {
            Win32.UnregisterHotKey(_hwnd, previousId);
        }

        _logger.LogInformation("全局热键已注册：{Gesture}", CurrentGesture);
        return true;
    }

    private bool EnsureHandle()
    {
        if (_hwnd != 0)
        {
            return true;
        }

        _hwnd = _window.TryGetPlatformHandle()?.Handle ?? 0;
        return _hwnd != 0;
    }

    private void Unregister()
    {
        if (!_registered || _hwnd == 0)
        {
            return;
        }

        Win32.UnregisterHotKey(_hwnd, _activeId);
        CurrentGesture = string.Empty;
        _registered = false;
    }

    private nint OnWndProc(nint hWnd, uint message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != Win32.WmHotkey)
        {
            return 0;
        }

        if (_keys.TryGetValue((int)wParam, out var key))
        {
            if (Capture?.Invoke(_commands[key].Gesture) != true)
                CommandPressed?.Invoke(key);
        }
        else if ((int)wParam == _activeId && _registered)
        {
            if (Capture?.Invoke(CurrentGesture) != true)
                Pressed?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            return 0;
        }
        handled = true;
        return 0;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var key in _commands.Keys.ToArray())
            Remove(key);
        Unregister();
        Win32Properties.RemoveWndProcHookCallback(_window, OnWndProc);
    }
}

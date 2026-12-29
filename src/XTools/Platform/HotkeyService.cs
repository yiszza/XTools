using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using XTools.Core.Settings;
using XTools.Localization;

namespace XTools.Platform;

/// <summary>使用独立 Win32 消息窗口接收 WM_HOTKEY 的全局与命令热键服务。</summary>
public sealed class HotkeyService : IDisposable
{
    private static readonly nint HwndMessage = new(-3);
    private readonly ILogger<HotkeyService> _logger;
    private readonly WndProcDelegate _wndProc;
    private readonly string _className = "XTools.Hotkey." + Guid.NewGuid().ToString("N");
    private nint _hwnd, _instance;
    private bool _disposed;
    private readonly Dictionary<string, (int Id, string Gesture)> _bindings = new();
    private readonly Dictionary<int, string> _ids = new();
    private int _nextId = 0x5856;

    public HotkeyService(ILogger<HotkeyService> logger) { _logger = logger; _wndProc = WndProc; }
    public event Action<string>? CommandPressed;
    public Func<string, bool>? Capture { get; set; }
    public bool IsActive(string key) => _bindings.ContainsKey(key);

    public string? Bind(string key, string gesture)
    {
        if (gesture.Length == 0) { Remove(key); return null; }
        if (!HotkeyGesture.TryParse(gesture, out var definition, out var error) || definition is null) return error;
        if (_bindings.TryGetValue(key, out var old) && old.Gesture == definition.Normalized) return null;
        if (_bindings.Values.Any(b => b.Gesture == definition.Normalized)) return Strings.hotkey_busy.CurrentValue;
        if (!EnsureWindow()) return Strings.hotkey_err_no_window.CurrentValue;

        var id = AllocateId();
        if (!Win32.RegisterHotKey(_hwnd, id, definition.Modifiers | HotkeyGesture.ModNoRepeat, definition.VirtualKey))
            return string.Format(Strings.hotkey_err_conflict.CurrentValue, Marshal.GetLastWin32Error());
        Remove(key);
        _bindings[key] = (id, definition.Normalized);
        _ids[id] = key;
        return null;
    }

    public void Remove(string key)
    {
        if (!_bindings.Remove(key, out var binding)) return;
        _ids.Remove(binding.Id);
        if (_hwnd != 0) Win32.UnregisterHotKey(_hwnd, binding.Id);
    }

    public void Synchronize(IReadOnlyDictionary<string, string> bindings)
    {
        foreach (var key in _bindings.Keys.ToArray())
            if (!bindings.TryGetValue(key, out var gesture) || gesture != _bindings[key].Gesture) Remove(key);
        foreach (var (key, gesture) in bindings)
            if (Bind(key, gesture) is { } error) _logger.LogWarning("Hotkey {Gesture} for {Key}: {Error}", gesture, key, error);
    }

    private int AllocateId()
    {
        int candidate;
        do { _nextId = _nextId % 0xBFFF + 1; candidate = _nextId; } while (_ids.ContainsKey(candidate));
        return candidate;
    }

    private bool EnsureWindow()
    {
        if (_hwnd != 0) return true;
        if (_disposed) return false;
        _instance = GetModuleHandle(null);
        var wc = new WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = _instance,
            lpszClassName = _className,
        };
        if (RegisterClassEx(ref wc) == 0) { _logger.LogWarning("RegisterClassEx failed: {Error}", Marshal.GetLastWin32Error()); return false; }
        _hwnd = CreateWindowEx(0, _className, "XTools Hotkey", 0, 0, 0, 0, 0, HwndMessage, 0, _instance, 0);
        if (_hwnd != 0) return true;
        UnregisterClass(_className, _instance);
        _logger.LogWarning("CreateWindowEx failed: {Error}", Marshal.GetLastWin32Error());
        return false;
    }

    private nint WndProc(nint hWnd, uint message, nint wParam, nint lParam)
    {
        if (message == Win32.WmHotkey && _ids.TryGetValue((int)wParam, out var key) && _bindings.TryGetValue(key, out var binding))
        {
            if (Capture?.Invoke(binding.Gesture) != true) CommandPressed?.Invoke(key);
            return 0;
        }
        return DefWindowProc(hWnd, message, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var key in _bindings.Keys.ToArray()) Remove(key);
        if (_hwnd != 0) { DestroyWindow(_hwnd); _hwnd = 0; }
        UnregisterClass(_className, _instance);
        GC.SuppressFinalize(this);
    }

    private delegate nint WndProcDelegate(nint hWnd, uint message, nint wParam, nint lParam);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public uint cbSize, style;
        public nint lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public nint hInstance, hIcon, hCursor, hbrBackground;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpszMenuName;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpszClassName;
        public nint hIconSm;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandle(string? lpModuleName);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassEx(ref WNDCLASSEX lpwcx);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateWindowEx(uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle, int X, int Y, int nWidth, int nHeight, nint hWndParent, nint hMenu, nint hInstance, nint lpParam);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool UnregisterClass(string lpClassName, nint hInstance);
    [DllImport("user32.dll")] private static extern nint DefWindowProc(nint hWnd, uint msg, nint wParam, nint lParam);
}

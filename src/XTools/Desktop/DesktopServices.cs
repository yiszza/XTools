using AwAUI.Platform;
using AwAUI.Threading;
using XTools.Contracts;
using XTools.Core.Settings;
using XTools.Localization;

namespace XTools.Desktop;

internal sealed class DesktopDispatcher(IDispatcher dispatcher) : IUiDispatcher
{
    public bool CheckAccess() => dispatcher.CheckAccess();
    public void Post(Action action) => dispatcher.Post(action);
    public Task InvokeAsync(Action action)
    {
        if (CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            try { action(); completion.SetResult(); }
            catch (Exception e) { completion.SetException(e); }
        });
        return completion.Task;
    }
}

internal sealed class DesktopShortcut(GlobalHotKeyService service, Action toggle) : IHotkeyRegistration, IDisposable
{
    private GlobalHotKeyRegistration? _active;
    public string CurrentGesture { get; private set; } = "";

    internal static PhysicalKey Physical(uint key) => key switch
    {
        >= 65 and <= 90 => (PhysicalKey)((int)PhysicalKey.KeyA + key - 65),
        >= 48 and <= 57 => (PhysicalKey)((int)PhysicalKey.Digit0 + key - 48),
        >= 112 and <= 123 => (PhysicalKey)((int)PhysicalKey.F1 + key - 112),
        >= 124 and <= 135 => (PhysicalKey)((int)PhysicalKey.F13 + key - 124),
        >= 96 and <= 105 => (PhysicalKey)((int)PhysicalKey.Numpad0 + key - 96),
        106 => PhysicalKey.NumpadMultiply, 107 => PhysicalKey.NumpadAdd, 109 => PhysicalKey.NumpadSubtract,
        110 => PhysicalKey.NumpadDecimal, 111 => PhysicalKey.NumpadDivide,
        32 => PhysicalKey.Space, 13 => PhysicalKey.Enter, 9 => PhysicalKey.Tab,
        27 => PhysicalKey.Escape, 8 => PhysicalKey.Backspace, 46 => PhysicalKey.Delete,
        45 => PhysicalKey.Insert, 36 => PhysicalKey.Home, 35 => PhysicalKey.End,
        33 => PhysicalKey.PageUp, 34 => PhysicalKey.PageDown,
        37 => PhysicalKey.ArrowLeft, 38 => PhysicalKey.ArrowUp,
        39 => PhysicalKey.ArrowRight, 40 => PhysicalKey.ArrowDown,
        0xba => PhysicalKey.Semicolon, 0xbb => PhysicalKey.Equal, 0xbc => PhysicalKey.Comma,
        0xbd => PhysicalKey.Minus, 0xbe => PhysicalKey.Period, 0xbf => PhysicalKey.Slash,
        0xc0 => PhysicalKey.Backquote, 0xdb => PhysicalKey.BracketLeft, 0xdc => PhysicalKey.Backslash,
        0xdd => PhysicalKey.BracketRight, 0xde => PhysicalKey.Quote,
        _ => PhysicalKey.Unknown
    };

    internal static uint Virtual(PhysicalKey key)
    {
        if (key == PhysicalKey.Unknown) return 0;
        for (uint vk = 1; vk <= 255; vk++)
            if (Physical(vk) == key) return vk;
        return 0;
    }

    public bool TryApply(string gesture, out string? error)
    {
        if (!HotkeyGesture.TryParse(gesture, out var def, out error) || def is null) return false;
        if (def.Normalized == CurrentGesture) return true;
        var modifiers = KeyModifiers.None;
        if ((def.Modifiers & HotkeyGesture.ModControl) != 0) modifiers |= KeyModifiers.Control;
        if ((def.Modifiers & HotkeyGesture.ModAlt) != 0) modifiers |= KeyModifiers.Alt;
        if ((def.Modifiers & HotkeyGesture.ModShift) != 0) modifiers |= KeyModifiers.Shift;
        if ((def.Modifiers & HotkeyGesture.ModWin) != 0) modifiers |= KeyModifiers.Meta;
        var key = Physical(def.VirtualKey);
        var next = key == PhysicalKey.Unknown ? null : service.Register(new(key, modifiers), toggle);
        if (next is null)
        {
            error = Strings.hotkey_busy.CurrentValue;
            return false;
        }

        _active?.Dispose();
        _active = next;
        CurrentGesture = def.Normalized;
        return true;
    }

    public void Dispose() => _active?.Dispose();
}

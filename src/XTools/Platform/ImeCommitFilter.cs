using System.Runtime.CompilerServices;
using Avalonia.Controls;

namespace XTools.Platform;

/// <summary>
/// 避免按 Shift 提交拼音时，Windows 再次发送 Avalonia 已处理的文本。
/// Suppress the Windows fallback for IME results already committed by Avalonia on Shift.
/// https://github.com/AvaloniaUI/Avalonia/issues/20036
/// </summary>
internal sealed class ImeCommitFilter
{
    private const uint WmKillFocus = 0x0008;
    private const uint WmImeStartComposition = 0x010D;
    private const uint WmImeEndComposition = 0x010E;
    private const uint WmImeComposition = 0x010F;
    private const uint WmImeChar = 0x0286;
    private const int GcsResultStr = 0x0800;

    private static readonly ConditionalWeakTable<Window, ImeCommitFilter> Filters = new();
    private enum State { Idle, Composing, Committed }
    private State _state;

    public static void Attach(Window window)
    {
        // 隐藏后再显示会再次触发 WindowOpened。Reuse the hook when the launcher reopens.
        var filter = Filters.GetValue(window, static w =>
        {
            var filter = new ImeCommitFilter();
            Win32Properties.AddWndProcHookCallback(w, filter.OnWndProc);
            return filter;
        });
        filter._state = State.Idle;
    }

    internal nint OnWndProc(nint hwnd, uint message, nint wParam, nint lParam, ref bool handled)
    {
        switch (message)
        {
            case WmImeStartComposition:
                _state = State.Composing;
                break;
            case WmImeComposition when _state != State.Idle:
                _state = (lParam & GcsResultStr) != 0 ? State.Committed : State.Composing;
                break;
            case WmImeChar when _state == State.Committed:
                // 只拦截回退消息，保留普通按键。Leave ordinary WM_CHAR input alone.
                handled = true;
                break;
            case WmImeEndComposition:
            case WmKillFocus:
                _state = State.Idle;
                break;
        }

        return 0;
    }
}

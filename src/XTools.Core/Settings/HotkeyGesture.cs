using System.Globalization;

using XTools.Localization;

namespace XTools.Core.Settings;

/// <summary>
/// 解析后的热键：修饰键标志、虚拟键码与规范化文本。
/// A parsed hotkey: the modifier flags, the virtual-key code, and the normalized text.
/// </summary>
public sealed record HotkeyDefinition(uint Modifiers, uint VirtualKey, string Normalized);

/// <summary>
/// 热键文本解析与格式化。
/// Parses and formats hotkey text.
/// </summary>
public static class HotkeyGesture
{
    /// <summary>
    /// Ctrl 修饰符（<c>MOD_CONTROL</c>）。
    /// The Ctrl modifier (<c>MOD_CONTROL</c>).
    /// </summary>
    public const uint ModControl = 0x0002;

    /// <summary>
    /// Alt 修饰符（<c>MOD_ALT</c>）。
    /// The Alt modifier (<c>MOD_ALT</c>).
    /// </summary>
    public const uint ModAlt = 0x0001;

    /// <summary>
    /// Shift 修饰符（<c>MOD_SHIFT</c>）。
    /// The Shift modifier (<c>MOD_SHIFT</c>).
    /// </summary>
    public const uint ModShift = 0x0004;

    /// <summary>
    /// Win 修饰符（<c>MOD_WIN</c>）。
    /// The Win modifier (<c>MOD_WIN</c>).
    /// </summary>
    public const uint ModWin = 0x0008;

    /// <summary>
    /// 禁止自动重复（<c>MOD_NOREPEAT</c>）：按住热键时只触发一次。
    /// Suppresses auto-repeat (<c>MOD_NOREPEAT</c>): holding the hotkey fires it only once.
    /// </summary>
    public const uint ModNoRepeat = 0x4000;

    /// <summary>
    /// 解析热键文本；最后一段视为主键，前面各段视为修饰键，输出按 Ctrl、Alt、Shift、Win 顺序规范化。
    /// 除 F1-F24 外必须至少包含一个修饰键。
    /// Parses hotkey text: the last segment is the main key and the preceding segments are modifiers,
    /// and the output is normalized to the order Ctrl, Alt, Shift, Win.
    /// A modifier is required unless the main key is F1-F24.
    /// </summary>
    /// <param name="text">
    /// 例如 <c>Alt+Space</c>、<c>Ctrl+Shift+K</c>。
    /// For example <c>Alt+Space</c> or <c>Ctrl+Shift+K</c>.
    /// </param>
    /// <param name="definition">
    /// 解析结果。
    /// The parsed definition.
    /// </param>
    /// <param name="error">
    /// 错误原因。
    /// The failure reason.
    /// </param>
    /// <returns>
    /// 解析成功时为 <see langword="true"/>。
    /// <see langword="true"/> on success.
    /// </returns>
    public static bool TryParse(string? text, out HotkeyDefinition? definition, out string? error)
    {
        definition = null;
        error = null;

        if (string.IsNullOrWhiteSpace(text))
        {
            error = Strings.hotkey_err_empty.CurrentValue;
            return false;
        }

        // The last '+' may be the key itself, including the numeric keypad's Num+.
        text = text.Trim();
        var separator = text.EndsWith('+') ? text.AsSpan(0, text.Length - 1).LastIndexOf('+') : text.LastIndexOf('+');
        var keyText = text[(separator + 1)..].Trim();
        var parts = separator < 0 ? [] : text[..separator].Split('+', StringSplitOptions.TrimEntries);
        var modifiers = 0u;
        for (var i = 0; i < parts.Length; i++)
        {
            switch (parts[i].ToLowerInvariant())
            {
                case "ctrl":
                case "control":
                    modifiers |= ModControl;
                    break;
                case "alt":
                    modifiers |= ModAlt;
                    break;
                case "shift":
                    modifiers |= ModShift;
                    break;
                case "win":
                case "windows":
                    modifiers |= ModWin;
                    break;
                default:
                    error = string.Format(Strings.hotkey_err_modifier.CurrentValue, parts[i]);
                    return false;
            }
        }

        if (!TryGetVirtualKey(keyText, out var virtualKey, out var normalizedKey))
        {
            error = string.Format(Strings.hotkey_err_key.CurrentValue, keyText);
            return false;
        }

        var isFunctionKey = virtualKey is >= 0x70 and <= 0x87;
        if (modifiers == 0 && !isFunctionKey)
        {
            error = Strings.hotkey_err_require_modifier.CurrentValue;
            return false;
        }

        var normalizedModifiers = new List<string>(4);
        if ((modifiers & ModControl) != 0)
        {
            normalizedModifiers.Add("Ctrl");
        }

        if ((modifiers & ModAlt) != 0)
        {
            normalizedModifiers.Add("Alt");
        }

        if ((modifiers & ModShift) != 0)
        {
            normalizedModifiers.Add("Shift");
        }

        if ((modifiers & ModWin) != 0)
        {
            normalizedModifiers.Add("Win");
        }

        normalizedModifiers.Add(normalizedKey);
        definition = new HotkeyDefinition(modifiers, virtualKey, string.Join('+', normalizedModifiers));
        return true;
    }

    /// <summary>
    /// 把虚拟键转换为显示文本。
    /// Converts a virtual-key code to display text.
    /// </summary>
    /// <param name="virtualKey">
    /// 虚拟键码。
    /// The virtual-key code.
    /// </param>
    /// <returns>
    /// 显示文本。
    /// The display text.
    /// </returns>
    public static string FormatKey(uint virtualKey) => virtualKey switch
    {
        >= 0x41 and <= 0x5A => ((char)virtualKey).ToString(),
        >= 0x30 and <= 0x39 => ((char)virtualKey).ToString(),
        >= 0x60 and <= 0x69 => "Num" + (virtualKey - 0x60).ToString(CultureInfo.InvariantCulture),
        >= 0x70 and <= 0x87 => "F" + (virtualKey - 0x70 + 1).ToString(CultureInfo.InvariantCulture),
        0x20 => "Space",
        0x0D => "Enter",
        0x09 => "Tab",
        0x1B => "Esc",
        0x08 => "Backspace",
        0x2E => "Delete",
        0x2D => "Insert",
        0x24 => "Home",
        0x23 => "End",
        0x21 => "PageUp",
        0x22 => "PageDown",
        0x25 => "Left",
        0x26 => "Up",
        0x27 => "Right",
        0x28 => "Down",
        0x6A => "Num*",
        0x6B => "Num+",
        0x6D => "Num-",
        0x6E => "Num.",
        0x6F => "Num/",
        0xBA => ";",
        0xBB => "=",
        0xBC => ",",
        0xBD => "-",
        0xBE => ".",
        0xBF => "/",
        0xC0 => "`",
        0xDB => "[",
        0xDC => "\\",
        0xDD => "]",
        0xDE => "'",
        _ => "0x" + virtualKey.ToString("X2", CultureInfo.InvariantCulture),
    };

    private static bool TryGetVirtualKey(string text, out uint virtualKey, out string normalized)
    {
        virtualKey = 0;
        normalized = text;

        if (text.Length == 1)
        {
            var ch = char.ToUpperInvariant(text[0]);
            if (ch is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                virtualKey = ch;
                normalized = ch.ToString();
                return true;
            }

            var oemKey = text[0] switch
            {
                ';' => 0xBA,
                '=' or '+' => 0xBB,
                ',' => 0xBC,
                '-' => 0xBD,
                '.' => 0xBE,
                '/' => 0xBF,
                '`' => 0xC0,
                '[' => 0xDB,
                '\\' => 0xDC,
                ']' => 0xDD,
                '\'' => 0xDE,
                _ => 0,
            };

            if (oemKey != 0)
            {
                virtualKey = (uint)oemKey;
                normalized = FormatKey(virtualKey);
                return true;
            }
        }

        var lower = text.ToLowerInvariant();

        // 兼容旧版本写回的 "0xNN" 形式，避免用户已保存的热键无法加载。
        // Accepts the legacy "0xNN" form written by older versions so saved hotkeys still load.
        if (lower.Length is >= 3 and <= 4 && lower.StartsWith("0x", StringComparison.Ordinal) &&
            uint.TryParse(lower.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var legacyKey) &&
            legacyKey is > 0 and <= 0xFF)
        {
            virtualKey = legacyKey;
            normalized = FormatKey(legacyKey);
            return true;
        }
        switch (lower)
        {
            case "space":
                virtualKey = 0x20;
                normalized = "Space";
                return true;
            case "enter":
            case "return":
                virtualKey = 0x0D;
                normalized = "Enter";
                return true;
            case "tab":
                virtualKey = 0x09;
                normalized = "Tab";
                return true;
            case "esc":
            case "escape":
                virtualKey = 0x1B;
                normalized = "Esc";
                return true;
            case "backspace":
                virtualKey = 0x08;
                normalized = "Backspace";
                return true;
            case "delete":
            case "del":
                virtualKey = 0x2E;
                normalized = "Delete";
                return true;
            case "insert":
                virtualKey = 0x2D;
                normalized = "Insert";
                return true;
            case "home":
                virtualKey = 0x24;
                normalized = "Home";
                return true;
            case "end":
                virtualKey = 0x23;
                normalized = "End";
                return true;
            case "pageup":
                virtualKey = 0x21;
                normalized = "PageUp";
                return true;
            case "pagedown":
                virtualKey = 0x22;
                normalized = "PageDown";
                return true;
            case "left":
                virtualKey = 0x25;
                normalized = "Left";
                return true;
            case "up":
                virtualKey = 0x26;
                normalized = "Up";
                return true;
            case "right":
                virtualKey = 0x27;
                normalized = "Right";
                return true;
            case "down":
                virtualKey = 0x28;
                normalized = "Down";
                return true;
        }

        if (lower.Length is >= 2 and <= 3 && lower[0] == 'f' &&
            int.TryParse(lower.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var functionNumber) &&
            functionNumber is >= 1 and <= 24)
        {
            virtualKey = (uint)(0x70 + functionNumber - 1);
            normalized = "F" + functionNumber.ToString(CultureInfo.InvariantCulture);
            return true;
        }

        if (lower.StartsWith("num", StringComparison.Ordinal) && lower.Length == 4)
        {
            if (lower[3] is >= '0' and <= '9')
            {
                virtualKey = (uint)(0x60 + (lower[3] - '0'));
                normalized = "Num" + lower[3];
                return true;
            }

            normalized = "Num" + lower[3];
            virtualKey = lower[3] switch
            {
                '*' => 0x6A,
                '+' => 0x6B,
                '-' => 0x6D,
                '.' => 0x6E,
                '/' => 0x6F,
                _ => 0,
            };
            return virtualKey != 0;
        }

        return false;
    }
}

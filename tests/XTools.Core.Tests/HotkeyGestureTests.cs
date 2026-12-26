using XTools.Core.Settings;
using Xunit;

namespace XTools.Core.Tests;

public sealed class HotkeyGestureTests
{
    [Theory]
    [InlineData(" windows + SHIFT + Alt + control + k ", "Ctrl+Alt+Shift+Win+K", 15, 0x4B)]
    [InlineData("Control+Return", "Ctrl+Enter", 2, 0x0D)]
    [InlineData("alt+escape", "Alt+Esc", 1, 0x1B)]
    [InlineData("Win+Del", "Win+Delete", 8, 0x2E)]
    [InlineData("Shift+Num9", "Shift+Num9", 4, 0x69)]
    [InlineData("Ctrl+9", "Ctrl+9", 2, 0x39)]
    [InlineData("F1", "F1", 0, 0x70)]
    [InlineData("f24", "F24", 0, 0x87)]
    [InlineData("Ctrl+0x41", "Ctrl+A", 2, 0x41)]
    [InlineData("Alt+0xff", "Alt+0xFF", 1, 0xFF)]
    [InlineData("0x70", "F1", 0, 0x70)]
    public void AliasesAndLegacyCodesProduceCanonicalBindings(string text, string expected, uint modifiers, uint key)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var result, out var error), error);
        Assert.Null(error);
        Assert.Equal(new HotkeyDefinition(modifiers, key, expected), result);
    }

    [Fact]
    public void AllNonzeroVirtualKeyBytesRoundTripThroughSettingsFormat()
    {
        for (uint key = 1; key <= 255; key++)
        {
            var text = "Ctrl+" + HotkeyGesture.FormatKey(key);
            Assert.True(HotkeyGesture.TryParse(text, out var parsed, out var error), $"{text}: {error}");
            Assert.Equal(new HotkeyDefinition(HotkeyGesture.ModControl, key, text), parsed);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("A")]
    [InlineData("Space")]
    [InlineData("Num+")]
    [InlineData("F0")]
    [InlineData("Ctrl+F25")]
    [InlineData("Ctrl+Num10")]
    [InlineData("Ctrl+0x00")]
    [InlineData("Alt+0x100")]
    [InlineData("Alt+0xZZ")]
    [InlineData("Alt+")]
    [InlineData("Ctrl++A")]
    [InlineData("Ctrl+Shift")]
    [InlineData("Super+K")]
    [InlineData("A+Ctrl+B")]
    public void InvalidGestureProvidesReasonWithoutPartialBinding(string? text)
    {
        Assert.False(HotkeyGesture.TryParse(text, out var result, out var error));
        Assert.Null(result);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}

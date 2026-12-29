using AwAUI.Platform;
using XTools.Contracts;
using XTools.Core.Manifest;
using XTools.Core.Search;
using XTools.Core.Settings;
using XTools.Desktop;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class AwAUIShortcutTests
{
    [Theory]
    [InlineData("Alt+Space", PhysicalKey.Space, KeyModifiers.Alt)]
    [InlineData("CTRL+Shift+K", PhysicalKey.KeyK, KeyModifiers.Control | KeyModifiers.Shift)]
    [InlineData("Win+0", PhysicalKey.Digit0, KeyModifiers.Meta)]
    [InlineData("Ctrl+Num9", PhysicalKey.Numpad9, KeyModifiers.Control)]
    [InlineData("Ctrl+;", PhysicalKey.Semicolon, KeyModifiers.Control)]
    [InlineData("F12", PhysicalKey.F12, KeyModifiers.None)]
    [InlineData("F13", PhysicalKey.F13, KeyModifiers.None)]
    [InlineData("F24", PhysicalKey.F24, KeyModifiers.None)]
    public void HotkeyRoundTripsBetweenSettingsAndNativeRegistration(string value, PhysicalKey key, KeyModifiers mods)
    {
        using var service = new StubService();
        using var shortcut = new DesktopShortcut(service, () => { });
        Assert.True(shortcut.TryApply(value, out var error), error);
        Assert.Equal(new GlobalHotKeyGesture(key, mods), service.Last!.Gesture);
        Assert.True(HotkeyGesture.TryParse(shortcut.CurrentGesture, out var parsed, out _));
        Assert.Equal(parsed!.VirtualKey, DesktopShortcut.Virtual(key));
    }

    [Fact]
    public void ReplacingAHotkeyKeepsThePreviousHandleUntilTheNewOneSucceeds()
    {
        using var service = new StubService();
        using var shortcut = new DesktopShortcut(service, () => { });
        Assert.True(shortcut.TryApply("Alt+Space", out _));
        var first = service.Last!;
        service.Busy = true;
        Assert.True(shortcut.TryApply("alt+space", out _));
        Assert.False(shortcut.TryApply("Alt+K", out _));
        Assert.False(first.IsDisposed);
        Assert.Equal("Alt+Space", shortcut.CurrentGesture);
        service.Busy = false;
        Assert.True(shortcut.TryApply("Alt+K", out _));
        Assert.True(first.IsDisposed);
        Assert.Equal("Alt+K", shortcut.CurrentGesture);
    }

    [Fact]
    public void ExplicitGesturesBeatDefaultsAndEmptyOverridesRemoveBindings()
    {
        static CommandEntry Entry(string id, string key) => new()
        {
            CommandId = id, PluginId = "test", PluginName = "Test", Name = id,
            Hotkey = key, ReturnType = CommandReturnType.Action, Match = new MatchRule { InputTypes = [InputType.Text] },
        };
        var bindings = CommandHotkeyController.ResolveBindings(
            [Entry("z", "Alt+X"), Entry("c", "Alt+C"), Entry("a", "Ctrl+K"), Entry("b", "Alt+C")],
            new Dictionary<string, string> { ["test:z"] = "ctrl+k", ["test:c"] = "" });
        Assert.Equal(2, bindings.Count);
        Assert.Equal("Ctrl+K", bindings["test:z"]);
        Assert.Equal("Alt+C", bindings["test:b"]);
    }

    private sealed class StubService : GlobalHotKeyService
    {
        public bool Busy { get; set; }
        public GlobalHotKeyRegistration? Last { get; private set; }
        public override GlobalHotKeyRegistration? Register(GlobalHotKeyGesture gesture, Action callback) =>
            Busy ? null : Last = new Handle(gesture);
    }

    private sealed class Handle(GlobalHotKeyGesture gesture) : GlobalHotKeyRegistration(gesture)
    {
        private bool _disposed;
        public override bool IsDisposed => _disposed;
        public override void Dispose() => _disposed = true;
    }
}

using XTools.Core.Settings;
using Xunit;

namespace XTools.Core.Tests;

/// <summary>快捷键“注册成功才写回设置”的回归测试。</summary>
public sealed class HotkeyPreferenceSyncTests
{
    [Fact]
    public async Task 注册成功后写回规范化后的快捷键并通知界面()
    {
        var (settings, directory) = CreateSettings();
        await using var lifetime = settings;
        try
        {
            var registration = new FakeRegistration();
            var applied = new List<string>();
            var changed = 0;
            settings.Changed += (_, _) => changed++;
            var sync = new HotkeyPreferenceSync(registration, settings, applied.Add);

            var error = sync.Apply("Ctrl+Alt+K");

            Assert.Null(error);
            Assert.Equal("Ctrl+Alt+K", settings.Snapshot().Hotkey);
            Assert.Equal(["Ctrl+Alt+K"], applied);
            Assert.Equal(1, changed);
        }
        finally
        {
            Delete(directory);
        }
    }

    [Fact]
    public async Task 注册失败时不覆盖已保存的快捷键()
    {
        var (settings, directory) = CreateSettings();
        await using var lifetime = settings;
        try
        {
            settings.Update(value => value.Hotkey = "Alt+Space");
            var registration = new FakeRegistration { Succeeds = false, Error = "被其他程序占用" };
            var applied = new List<string>();
            var sync = new HotkeyPreferenceSync(registration, settings, applied.Add);

            var error = sync.Apply("Ctrl+Alt+K");

            Assert.Equal("被其他程序占用", error);
            Assert.Equal("Alt+Space", settings.Snapshot().Hotkey);
            Assert.Empty(applied);
        }
        finally
        {
            Delete(directory);
        }
    }

    private static (SettingsService Settings, string Directory) CreateSettings()
    {
        var directory = Path.Combine(Path.GetTempPath(), "XTools-tests", Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var settings = new SettingsService(Path.Combine(directory, "settings.json"));
        settings.Load();
        return (settings, directory);
    }

    private static void Delete(string directory)
    {
        try
        {
            System.IO.Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 临时目录清理失败不影响断言。
        }
    }

    private sealed class FakeRegistration : IHotkeyRegistration
    {
        public string CurrentGesture { get; private set; } = "Alt+Space";

        public bool Succeeds { get; init; } = true;

        public string? Error { get; init; }

        public bool TryApply(string gesture, out string? error)
        {
            error = Succeeds ? null : Error ?? "注册失败";
            if (Succeeds)
            {
                CurrentGesture = gesture.Trim();
            }

            return Succeeds;
        }
    }
}

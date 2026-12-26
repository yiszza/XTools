using XTools.Core.Settings;
using Xunit;

namespace XTools.Core.Tests;

public sealed class SettingsPersistenceTests
{
    [Fact]
    public async Task LoadingLegacySettingsNormalizesNullsAndKeepsExplicitHotkeyRemoval()
    {
        using var profile = new TestProfile();
        var path = profile.Paths.SettingsFile;
        File.WriteAllText(path, """
            {"hotkey":"  ", "theme":"unknown", "language":" ZH-Hans ", "searchPlaceholder":null,
             "commandHotkeys":null, "launcherOpacity":0.2, "welcomeShown":true, "unknownField":{}}
            """);
        await using (var service = new SettingsService(path))
        {
            service.Load();
            var settings = service.Snapshot();
            Assert.Equal("Alt+Space", settings.Hotkey);
            Assert.Equal("system", settings.Theme);
            Assert.Equal("zh", settings.Language);
            Assert.Equal("", settings.SearchPlaceholder);
            Assert.Equal(0.55, settings.LauncherOpacity);
            Assert.Empty(settings.CommandHotkeys);
            service.Update(next =>
            {
                next.CommandHotkeys["p:removed"] = "";
                next.CommandHotkeys["p:custom"] = "Ctrl+G";
                next.ClipboardHistoryEnabled = false;
                next.SearchPlaceholder = "  搜索  ";
            });
            service.Snapshot().CommandHotkeys.Clear();
        }

        await using var reopened = new SettingsService(path);
        reopened.Load();
        var saved = reopened.Snapshot();
        Assert.True(saved.WelcomeShown);
        Assert.False(saved.ClipboardHistoryEnabled);
        Assert.Equal("搜索", saved.SearchPlaceholder);
        Assert.Equal("", saved.CommandHotkeys["p:removed"]);
        Assert.Equal("Ctrl+G", saved.CommandHotkeys["p:custom"]);
        Assert.False(saved.CommandHotkeys.ContainsKey("p:default"));
    }

    [Fact]
    public async Task FailedMutationDoesNotPublishOrPersistPartialChanges()
    {
        using var profile = new TestProfile();
        var path = profile.Paths.SettingsFile;
        await using var service = new SettingsService(path);
        service.Update(s => s.CommandHotkeys["p:run"] = "F4");
        var notifications = 0;
        service.Changed += (_, _) => notifications++;

        Assert.Throws<InvalidOperationException>(() => service.Update(s =>
        {
            s.Theme = "dark";
            s.CommandHotkeys.Clear();
            throw new InvalidOperationException();
        }));
        Assert.Equal(0, notifications);
        Assert.Equal("F4", service.Snapshot().CommandHotkeys["p:run"]);
        await service.FlushAsync();

        await using var reader = new SettingsService(path);
        reader.Load();
        Assert.Equal("system", reader.Snapshot().Theme);
        Assert.Equal("F4", reader.Snapshot().CommandHotkeys["p:run"]);
    }

    [Theory]
    [InlineData(double.NaN, 1)]
    [InlineData(double.NegativeInfinity, 1)]
    [InlineData(double.PositiveInfinity, 1)]
    [InlineData(0.54, 0.55)]
    [InlineData(0.55, 0.55)]
    [InlineData(0.85, 0.85)]
    [InlineData(1.01, 1)]
    public async Task OpacityIsFiniteAndWithinDisplayRangeAfterRestart(double value, double expected)
    {
        using var profile = new TestProfile();
        var path = profile.Paths.SettingsFile;
        await using (var service = new SettingsService(path))
            service.Update(s => s.LauncherOpacity = value);

        await using var reader = new SettingsService(path);
        reader.Load();
        Assert.Equal(expected, reader.Snapshot().LauncherOpacity);
    }
}

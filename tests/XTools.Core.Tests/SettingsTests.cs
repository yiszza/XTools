using XTools.Core.Settings;
using Xunit;

namespace XTools.Core.Tests;

public sealed class SettingsTests
{
    [Theory]
    [InlineData("system", AppThemeMode.System)]
    [InlineData("Light", AppThemeMode.Light)]
    [InlineData(" dark ", AppThemeMode.Dark)]
    [InlineData("", AppThemeMode.System)]
    [InlineData(null, AppThemeMode.System)]
    [InlineData("sepia", AppThemeMode.System)]
    public void 主题设置值解析为已知模式(string? value, AppThemeMode expected)
    {
        Assert.Equal(expected, AppThemeModes.Parse(value));
    }

    [Theory]
    [InlineData(AppThemeMode.System, "system")]
    [InlineData(AppThemeMode.Light, "light")]
    [InlineData(AppThemeMode.Dark, "dark")]
    public void 主题模式写回规范设置值(AppThemeMode mode, string expected)
    {
        Assert.Equal(expected, AppThemeModes.ToSettingValue(mode));
    }

    [Fact]
    public void 默认设置使用跟随系统主题()
    {
        var settings = new AppSettings();

        Assert.Equal("system", settings.Theme);
        Assert.Equal("system", settings.Clone().Theme);
    }

    [Theory]
    [InlineData("system", "system")]
    [InlineData("WINDOWS", "system")]
    [InlineData("", "system")]
    [InlineData(null, "system")]
    [InlineData("sepia", "system")]
    [InlineData("#4263a5", "#4263A5")]
    [InlineData(" 4263A5 ", "#4263A5")]
    [InlineData("#ZZZZZZ", "system")]
    [InlineData("#12345", "system")]
    public void 强调色设置值解析为跟随系统或十六进制色(string? value, string expected)
    {
        Assert.Equal(expected, AccentColors.Normalize(value));
    }

    [Theory]
    [InlineData("blue", "#477FA8")]
    [InlineData("purple", "#8065AE")]
    [InlineData("MINT", "#4D8B73")]
    [InlineData("orange", "#AF7E39")]
    [InlineData("red", "#B56570")]
    [InlineData("pink", "#A46594")]
    public void 旧强调色键迁移到新色轮色点(string value, string expected)
    {
        Assert.Equal(expected, AccentColors.Normalize(value));
    }

    [Fact]
    public void 主题色轮包含十二个外圈与六个内圈色点()
    {
        Assert.Equal(AccentColors.OuterCount + AccentColors.InnerCount, AccentColors.All.Count);
        Assert.Equal(18, AccentColors.OuterCount + AccentColors.InnerCount);
        Assert.Equal(18, AccentColors.All.Select(option => option.Key).Distinct().Count());
        Assert.All(AccentColors.All, option => Assert.True(AccentColors.TryNormalizeHex(option.Key, out var hex) && hex == option.Key));
        Assert.True(AccentColors.IsFollowSystem(AccentColors.DefaultKey));
        Assert.Equal("system", AccentColors.DefaultKey);
    }

    [Fact]
    public void 默认主题色跟随系统强调色()
    {
        Assert.Equal("system", new AppSettings().ThemeColor);
    }

    [Theory]
    [InlineData("off", "off")]
    [InlineData("MEDIA", "media")]
    [InlineData(" all ", "all")]
    [InlineData("", "all")]
    [InlineData(null, "all")]
    public void 自动粘贴策略解析为已知模式(string? value, string expected)
    {
        Assert.Equal(expected, AutoPasteModes.Normalize(value));
    }

    [Fact]
    public void 新增外观设置随副本一起复制()
    {
        var settings = new AppSettings
        {
            ThemeColor = "#4263A5",
            LauncherOpacity = 0.8,
            SearchPlaceholder = "搜索点什么",
            AutoPasteMode = AutoPasteModes.Media,
        };

        var clone = settings.Clone();

        Assert.Equal("#4263A5", clone.ThemeColor);
        Assert.Equal(0.8, clone.LauncherOpacity);
        Assert.Equal("搜索点什么", clone.SearchPlaceholder);
        Assert.Equal(AutoPasteModes.Media, clone.AutoPasteMode);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"storeRepositoryUrl":""}""")]
    [InlineData("""{"storeRepositoryUrl":"  "}""")]
    [InlineData("""{"storeRepositoryUrl":null}""")]
    public async Task MissingOrBlankStoreSourceUsesDefault(string json)
    {
        using var profile = new TestProfile();
        File.WriteAllText(profile.Paths.SettingsFile, json);
        await using var settings = new SettingsService(profile.Paths.SettingsFile);
        settings.Load();
        Assert.Equal("https://github.com/yiszza/XTools.Store", settings.Snapshot().StoreRepositoryUrl);

        settings.Update(next => next.StoreRepositoryUrl = profile.Paths.Root);
        await settings.FlushAsync();
        settings.Load();
        Assert.Equal(profile.Paths.Root, settings.Snapshot().StoreRepositoryUrl);
    }

    [Fact]
    public async Task UpdateNormalizesBeforePublishing()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            await using var settings = new SettingsService(Path.Combine(directory.FullName, "settings.json"));
            AppSettings? snapshot = null;
            settings.Changed += (_, _) => snapshot = settings.Snapshot();
            settings.Update(next =>
            {
                next.LauncherOpacity = 0.1;
                next.Hotkey = "  ";
                next.Theme = " DARK ";
                next.ThemeColor = "4263a5";
            });

            Assert.NotNull(snapshot);
            Assert.Equal(0.55, snapshot.LauncherOpacity);
            Assert.Equal("Alt+Space", snapshot.Hotkey);
            Assert.Equal("dark", snapshot.Theme);
            Assert.Equal("#4263A5", snapshot.ThemeColor);
            settings.Update(next => next.LauncherOpacity = double.NaN);
            Assert.Equal(1.0, settings.Snapshot().LauncherOpacity);
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
